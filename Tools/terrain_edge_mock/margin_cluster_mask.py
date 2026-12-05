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
OUTPUT_PATH = os.path.join(REPO_ROOT, "Assets", "Textures", "Terrain", "NoiseSources", "MarginClusterMask.png")
PREVIEW_DIRECTORY = os.path.join(os.path.dirname(__file__), "previews")

# Round 15A (D-29): the fill crosses the rim, so the mask is clumps of overlapping blobs of clearly different size with a
# lobed (not disc) outline. Clump centres, blob counts, radii and peaks come from a fixed seed: deterministic, hand-tuned count.
# A clump's peak is its priority, so a high-peak clump survives a high threshold (it reaches the rim) and hangs lower on the wall.
CLUMP_COUNT = 40
RANDOM_SEED = 15


def build_clumps():
    """List of (x, z, radius, aspect, rotation, peak, lobe phase a, lobe phase b, lobe amount) blobs."""
    generator = np.random.default_rng(RANDOM_SEED)
    blobs = []
    for _ in range(CLUMP_COUNT):
        centre_x, centre_z = generator.uniform(0.0, WORLD_METRES, 2)
        clump_peak = generator.uniform(0.42, 1.0)
        blob_count = int(generator.integers(3, 6))
        for blob_index in range(blob_count):
            if blob_index == 0:
                radius = generator.uniform(0.55, 1.15)
                offset_x = offset_z = 0.0
            else:
                radius = generator.uniform(0.22, 0.7)
                direction = generator.uniform(0.0, 2.0 * math.pi)
                reach = generator.uniform(0.5, 1.1)
                offset_x, offset_z = reach * math.cos(direction), reach * math.sin(direction)
            blobs.append((centre_x + offset_x, centre_z + offset_z, radius, generator.uniform(1.0, 1.6),
                          generator.uniform(0.0, math.pi), clump_peak * generator.uniform(0.9, 1.0),
                          generator.uniform(0.0, 6.28), generator.uniform(0.0, 6.28), generator.uniform(0.15, 0.3)))
    return blobs


def periodic_delta(coordinate_a, coordinate_b):
    delta = coordinate_a - coordinate_b
    return delta - WORLD_METRES * np.round(delta / WORLD_METRES)


def render_mask():
    pixel_centres = (np.arange(SIZE) + 0.5) * (WORLD_METRES / SIZE)
    world_x, world_z = np.meshgrid(pixel_centres, pixel_centres)
    mask = np.zeros((SIZE, SIZE), dtype=np.float32)
    for blob_x, blob_z, radius, aspect, rotation, peak, phase_a, phase_b, lobe_amount in build_clumps():
        delta_x = periodic_delta(world_x, blob_x)
        delta_z = periodic_delta(world_z, blob_z)
        cosine = math.cos(rotation)
        sine = math.sin(rotation)
        along = (delta_x * cosine + delta_z * sine) / (radius * aspect)
        across = (-delta_x * sine + delta_z * cosine) / radius
        angle = np.arctan2(across, along)
        lobes = 1.0 + lobe_amount * np.sin(3.0 * angle + phase_a) + 0.6 * lobe_amount * np.sin(5.0 * angle + phase_b)
        normalised = np.sqrt(along * along + across * across) / lobes
        profile = np.clip((1.3 - normalised) / 0.9, 0.0, 1.0)
        profile = profile * profile * (3.0 - 2.0 * profile)
        mask = np.maximum(mask, peak * profile)
    return mask


def save_png(path, grey):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    grey_bytes = np.clip(grey * 255.0 + 0.5, 0, 255).astype(np.uint8)
    Image.fromarray(np.stack([grey_bytes] * 3, axis=-1), "RGB").save(path)


def report_run_statistics(mask, threshold):
    binary = mask > threshold
    runs_per_ten_metres = []
    run_lengths_metres = []
    for row in range(0, SIZE, 8):
        line = binary[row]
        rolled = np.roll(line, 1)
        starts = int(np.sum(line & ~rolled))
        runs_per_ten_metres.append(starts * 10.0 / WORLD_METRES)
        if starts:
            edges = np.flatnonzero(line != rolled)
            for run_start, run_end in zip(edges[::2], edges[1::2]):
                run_lengths_metres.append((run_end - run_start) * WORLD_METRES / SIZE)
    print("rim threshold %.3f coverage %.2f; fill clumps per 10 m of rim %.1f; clump length m mean %.2f p10 %.2f p90 %.2f" % (
        threshold, binary.mean(), np.mean(runs_per_ten_metres), np.mean(run_lengths_metres),
        np.percentile(run_lengths_metres, 10), np.percentile(run_lengths_metres, 90)))


def main():
    mask = render_mask()
    save_png(OUTPUT_PATH, mask)
    rim_threshold = float(np.percentile(mask, 60.0))
    report_run_statistics(mask, rim_threshold)
    print("mask percentiles 30/40/50/60/70/80:", [round(float(np.percentile(mask, p)), 3) for p in (30, 40, 50, 60, 70, 80)])
    for threshold, name in [(rim_threshold, "rim"), (0.55, "t55")]:
        binary = (mask > threshold).astype(np.float32)
        save_png(os.path.join(PREVIEW_DIRECTORY, "margin_mask_%s.png" % name), np.tile(binary, (2, 2)))
    print("wrote", OUTPUT_PATH)


if __name__ == "__main__":
    main()
