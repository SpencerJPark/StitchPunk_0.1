"""Authored fill-priority mask for the rock margin on a plateau top (PaintedGround _MarginClusterTex).

512x512, tiles both ways, covers 12 x 12 m, value in R (G and B copy it). Value = fill priority 0..1:
the ground shader lets fill win where mask > lerp(1.05, -0.05, rimDistance / marginWidth), so
far from the rim everything is fill, then big patches with bare lanes, then a few small patches, then bare rock.

Every shape is original: drift centres, blob offsets and radii are hand-listed below, no random members, no warp.
Run:  python Tools/terrain_edge_mock/margin_cluster_mask.py
"""
import math
import os

import numpy as np
from PIL import Image

SIZE = 512
WORLD_METRES = 12.0
REPO_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
OUTPUT_PATH = os.path.join(REPO_ROOT, "Assets", "PaintedGround", "Textures", "Cliffs", "MarginClusterMask.png")
PREVIEW_DIRECTORY = os.path.join(os.path.dirname(__file__), "previews")

# Hand-listed drifts. Each drift: (centre x m, centre z m, [(offset x m, offset z m, radius m, aspect, rotation deg, peak), ...]).
# Every blob is a plain round or mildly oval disc (aspect <= 1.5), no warp, so thresholded outlines are rounded lobes.
# Radius 0.15-1.5 m (diameter 0.3-3 m). Big blobs get a low peak (they only survive far from the rim), small ones a high peak.
DRIFTS = [
    (0.8, 1.0, [(0.0, 0.0, 1.45, 1.2, 20, 0.55), (1.5, 0.5, 0.6, 1.0, 0, 0.78), (-0.9, 1.3, 0.35, 1.0, 0, 0.9), (0.9, -1.3, 0.22, 1.0, 0, 0.97), (-1.5, -0.6, 0.5, 1.3, 70, 0.82)]),
    (4.6, 0.4, [(0.0, 0.0, 0.95, 1.3, 100, 0.62), (1.2, -0.4, 0.4, 1.0, 0, 0.88), (-1.1, 0.7, 0.28, 1.0, 0, 0.94), (0.4, 1.2, 0.18, 1.0, 0, 1.0)]),
    (8.9, 1.6, [(0.0, 0.0, 1.5, 1.15, 160, 0.52), (-1.6, -0.5, 0.7, 1.2, 30, 0.74), (1.4, 1.0, 0.45, 1.0, 0, 0.86), (1.7, -0.9, 0.25, 1.0, 0, 0.95), (-0.4, -1.5, 0.3, 1.0, 0, 0.92), (-1.9, 1.1, 0.16, 1.0, 0, 1.0)]),
    (2.4, 4.3, [(0.0, 0.0, 0.8, 1.2, 45, 0.66), (0.9, 0.9, 0.35, 1.0, 0, 0.9), (-0.8, -0.9, 0.5, 1.3, 120, 0.8), (-0.3, 1.1, 0.17, 1.0, 0, 1.0)]),
    (6.6, 4.9, [(0.0, 0.0, 1.25, 1.25, 80, 0.58), (1.3, 0.8, 0.55, 1.0, 0, 0.8), (-1.3, -0.6, 0.38, 1.0, 0, 0.88), (0.6, -1.3, 0.22, 1.0, 0, 0.96), (-0.7, 1.3, 0.3, 1.0, 0, 0.92)]),
    (10.6, 5.2, [(0.0, 0.0, 0.7, 1.1, 10, 0.68), (-0.9, 0.8, 0.32, 1.0, 0, 0.9), (0.9, -0.7, 0.45, 1.2, 140, 0.82), (0.5, 1.0, 0.16, 1.0, 0, 1.0)]),
    (0.9, 7.6, [(0.0, 0.0, 1.1, 1.3, 150, 0.6), (1.2, -0.7, 0.5, 1.0, 0, 0.82), (-1.0, 0.9, 0.3, 1.0, 0, 0.92), (0.2, 1.4, 0.2, 1.0, 0, 0.98)]),
    (4.4, 8.4, [(0.0, 0.0, 1.4, 1.2, 60, 0.54), (1.6, 0.6, 0.65, 1.2, 110, 0.76), (-1.5, -0.8, 0.42, 1.0, 0, 0.86), (0.3, -1.5, 0.28, 1.0, 0, 0.94), (-0.7, 1.4, 0.19, 1.0, 0, 1.0)]),
    (8.6, 9.0, [(0.0, 0.0, 0.9, 1.15, 35, 0.64), (1.1, 0.5, 0.4, 1.0, 0, 0.88), (-1.0, -0.8, 0.5, 1.3, 90, 0.8), (-0.2, 1.1, 0.2, 1.0, 0, 0.98)]),
    (11.3, 10.6, [(0.0, 0.0, 0.6, 1.0, 0, 0.72), (-0.8, 0.7, 0.3, 1.0, 0, 0.92), (0.7, -0.6, 0.18, 1.0, 0, 1.0)]),
    (2.8, 11.2, [(0.0, 0.0, 0.75, 1.2, 130, 0.68), (0.9, -0.6, 0.35, 1.0, 0, 0.9), (-0.8, 0.5, 0.22, 1.0, 0, 0.96)]),
    (6.9, 11.7, [(0.0, 0.0, 0.55, 1.1, 20, 0.74), (0.8, 0.5, 0.28, 1.0, 0, 0.92), (-0.7, -0.5, 0.17, 1.0, 0, 1.0)]),
]
# Scattered single small blobs in the bare lanes between drifts: (x m, z m, radius m, peak).
SINGLES = [
    (2.7, 0.2, 0.2, 0.98), (6.8, 1.9, 0.26, 0.95), (11.0, 2.6, 0.17, 1.0), (4.2, 2.6, 0.3, 0.92),
    (0.4, 3.9, 0.22, 0.97), (8.9, 3.9, 0.18, 1.0), (5.0, 6.4, 0.24, 0.95), (9.3, 7.0, 0.32, 0.9),
    (2.6, 6.2, 0.17, 1.0), (11.2, 8.0, 0.22, 0.96), (6.6, 9.9, 0.2, 0.98), (0.2, 10.0, 0.28, 0.93),
    (4.6, 10.6, 0.16, 1.0), (10.0, 11.8, 0.2, 0.97), (1.2, 5.5, 0.3, 0.9), (7.6, 7.4, 0.17, 1.0),
    (3.6, 1.8, 0.15, 1.0), (10.2, 0.4, 0.24, 0.95), (5.6, 3.2, 0.19, 0.99), (0.3, 11.8, 0.18, 1.0),
]


def periodic_delta(coordinate_a, coordinate_b):
    delta = coordinate_a - coordinate_b
    return delta - WORLD_METRES * np.round(delta / WORLD_METRES)


def build_blobs():
    """Flatten the hand lists into (x, z, radius, aspect, rotation radians, peak)."""
    blobs = []
    for centre_x, centre_z, members in DRIFTS:
        for offset_x, offset_z, radius, aspect, rotation_degrees, peak in members:
            blobs.append((centre_x + offset_x, centre_z + offset_z, radius, aspect, math.radians(rotation_degrees), peak))
    for blob_x, blob_z, radius, peak in SINGLES:
        blobs.append((blob_x, blob_z, radius, 1.0, 0.0, peak))
    return blobs


def render_mask():
    pixel_centres = (np.arange(SIZE) + 0.5) * (WORLD_METRES / SIZE)
    world_x, world_z = np.meshgrid(pixel_centres, pixel_centres)
    mask = np.zeros((SIZE, SIZE), dtype=np.float32)
    for blob_x, blob_z, radius, aspect, rotation, peak in build_blobs():
        delta_x = periodic_delta(world_x, blob_x)
        delta_z = periodic_delta(world_z, blob_z)
        cosine = math.cos(rotation)
        sine = math.sin(rotation)
        along = (delta_x * cosine + delta_z * sine) / (radius * aspect)
        across = (-delta_x * sine + delta_z * cosine) / radius
        normalised = np.sqrt(along * along + across * across)
        # Soft radial falloff: a threshold at any level gives a rounded contour of the same disc.
        profile = np.clip((1.3 - normalised) / 0.9, 0.0, 1.0)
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
