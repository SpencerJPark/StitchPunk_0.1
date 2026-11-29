"""Authored fill-priority mask for the rock margin on a plateau top (PaintedGround _MarginClusterTex).

512x512, tiles both ways, covers 12 x 12 m, value in R (G and B copy it). Value = fill priority 0..1:
the ground shader lets fill win where mask > lerp(1.05, -0.05, rimDistance / marginWidth), so
far from the rim everything is fill, then big patches with bare lanes, then a few small patches, then bare rock.

Every shape is original: drifts are hand-placed below; members are ellipse clusters with a seeded jitter.
Run:  python Tools/terrain_edge_mock/margin_cluster_mask.py
"""
import math
import os
import random

import numpy as np
from PIL import Image

SIZE = 512
WORLD_METRES = 12.0
REPO_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
OUTPUT_PATH = os.path.join(REPO_ROOT, "Assets", "PaintedGround", "Textures", "Cliffs", "MarginClusterMask.png")
PREVIEW_DIRECTORY = os.path.join(os.path.dirname(__file__), "previews")

# Hand-placed drifts: (centre x m, centre z m, spread m, member count, largest radius m, smallest radius m).
# Sizes are diameters in metres. Bare lanes are the gaps between drifts (centres sit 3-5 m apart on the 12 m tile).
DRIFTS = [
    (0.8, 1.0, 1.9, 8, 2.6, 0.5),
    (4.6, 0.4, 1.5, 7, 1.7, 0.4),
    (8.9, 1.6, 2.0, 9, 3.0, 0.45),
    (2.4, 4.3, 1.3, 6, 1.4, 0.4),
    (6.6, 4.9, 1.8, 8, 2.4, 0.5),
    (10.6, 5.2, 1.4, 6, 1.5, 0.4),
    (0.9, 7.6, 1.7, 8, 2.2, 0.45),
    (4.4, 8.4, 2.0, 9, 2.8, 0.4),
    (8.6, 9.0, 1.5, 7, 1.8, 0.5),
    (11.3, 10.6, 1.2, 5, 1.2, 0.4),
    (2.8, 11.2, 1.3, 6, 1.3, 0.4),
    (6.9, 11.7, 1.1, 5, 1.0, 0.4),
]
RANDOM_SEED = 20261129


def periodic_delta(coordinate_a, coordinate_b):
    delta = coordinate_a - coordinate_b
    return delta - WORLD_METRES * np.round(delta / WORLD_METRES)


def warp_field(world_x, world_z):
    """Periodic sine warp (integer frequencies over the tile) so patch edges are ragged and tiling stays seamless."""
    warp_x = np.zeros_like(world_x)
    warp_z = np.zeros_like(world_z)
    rng = random.Random(RANDOM_SEED + 7)
    for frequency_x, frequency_z, amplitude in [(3, 2, 0.28), (5, 7, 0.16), (11, 9, 0.08), (17, 13, 0.04)]:
        phase_a = rng.uniform(0, math.tau)
        phase_b = rng.uniform(0, math.tau)
        angle = math.tau * (frequency_x * world_x + frequency_z * world_z) / WORLD_METRES
        warp_x += amplitude * np.sin(angle + phase_a)
        warp_z += amplitude * np.cos(math.tau * (frequency_z * world_x - frequency_x * world_z) / WORLD_METRES + phase_b)
    return warp_x, warp_z


def build_blobs():
    rng = random.Random(RANDOM_SEED)
    blobs = []
    for centre_x, centre_z, spread, count, largest, smallest in DRIFTS:
        for member in range(count):
            # Log-uniform radius with a bias so each drift has one or two big patches and several small ones.
            fraction = rng.random() ** 1.6
            radius = 0.5 * smallest * (largest / smallest) ** (1.0 - fraction)
            angle = rng.uniform(0, math.tau)
            distance = spread * math.sqrt(rng.random())
            blob_x = centre_x + math.cos(angle) * distance
            blob_z = centre_z + math.sin(angle) * distance
            aspect = rng.uniform(1.0, 2.1)
            rotation = rng.uniform(0, math.pi)
            # Big patches reach the rim only at low priority; small ones keep a high peak so they survive near the rim.
            if radius > 0.75:
                peak = rng.uniform(0.5, 0.72)
            elif radius > 0.4:
                peak = rng.uniform(0.62, 0.9)
            else:
                peak = rng.uniform(0.78, 1.0)
            blobs.append((blob_x, blob_z, radius, aspect, rotation, peak))
            # A satellite ellipse overlaps the main one so the outline is not a single oval.
            if radius > 0.45 and rng.random() < 0.8:
                satellite_angle = rng.uniform(0, math.tau)
                satellite_radius = radius * rng.uniform(0.35, 0.6)
                blobs.append((blob_x + math.cos(satellite_angle) * radius * 0.8,
                              blob_z + math.sin(satellite_angle) * radius * 0.8,
                              satellite_radius, rng.uniform(1.0, 1.6), rng.uniform(0, math.pi),
                              min(1.0, peak + rng.uniform(0.05, 0.2))))
    return blobs


def render_mask():
    pixel_centres = (np.arange(SIZE) + 0.5) * (WORLD_METRES / SIZE)
    world_x, world_z = np.meshgrid(pixel_centres, pixel_centres)
    warp_x, warp_z = warp_field(world_x, world_z)
    warped_x = world_x + warp_x
    warped_z = world_z + warp_z
    mask = np.zeros((SIZE, SIZE), dtype=np.float32)
    for blob_x, blob_z, radius, aspect, rotation, peak in build_blobs():
        delta_x = periodic_delta(warped_x, blob_x)
        delta_z = periodic_delta(warped_z, blob_z)
        cosine = math.cos(rotation)
        sine = math.sin(rotation)
        along = (delta_x * cosine + delta_z * sine) / (radius * aspect)
        across = (-delta_x * sine + delta_z * cosine) / radius
        normalised = np.sqrt(along * along + across * across)
        profile = np.clip((1.25 - normalised) / 0.6, 0.0, 1.0)
        profile = profile * profile * (3.0 - 2.0 * profile)
        mask = np.maximum(mask, peak * profile)
    return mask


def save_png(path, grey):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    grey_bytes = np.clip(grey * 255.0 + 0.5, 0, 255).astype(np.uint8)
    Image.fromarray(np.stack([grey_bytes] * 3, axis=-1), "RGB").save(path)


def main():
    mask = render_mask()
    save_png(OUTPUT_PATH, mask)
    for threshold, name in [(0.30, "t30"), (0.55, "t55"), (0.80, "t80")]:
        binary = (mask > threshold).astype(np.float32)
        tiled = np.tile(binary, (2, 2))
        save_png(os.path.join(PREVIEW_DIRECTORY, "margin_mask_%s.png" % name), tiled)
        print(name, "fill coverage %.2f" % binary.mean())
    print("wrote", OUTPUT_PATH)


if __name__ == "__main__":
    main()
