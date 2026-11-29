"""Rim transition strip: 1024x256 tiling texture for the cliff rim.

R = hand-placed fill dabs (explicit coordinate lists, clusters with bare gaps between).
G = smooth 1 -> 0 ramp down v plus a +-3% low-frequency wash. B = 0.
u spans 8 m (128 px/m); v spans 256 px = 2 m (128 px/m), row 0 = rim.
Output: Assets/PaintedGround/Textures/Cliffs/RimTransitionStrip.png
"""
import os

import numpy as np
from PIL import Image

STRIP_WIDTH_PIXELS = 1024
STRIP_HEIGHT_PIXELS = 256
PIXELS_PER_METRE = 128.0
STRIP_WIDTH_METRES = 8.0

# Clusters per 8 m tile: (start px, width px, reach px). Reach is how far the lobe hangs below the rim row (row 0 = rim).
# Widths 0.4-2.1 m, unequal bare gaps (wrapping), 2 of 6 reach only v 0.2, two reach v 0.6-0.75.
CLUSTER_LAYOUT = [
    (24, 58, 52),      # 0.45 m, short
    (110, 192, 160),   # 1.5 m, deep
    (342, 52, 50),     # 0.4 m, short
    (424, 268, 192),   # 2.1 m, deep drape
    (780, 90, 70),     # 0.7 m
    (902, 102, 70),    # 0.8 m
]


def smooth_unit(value):
    clamped = min(max(value, 0.0), 1.0)
    return clamped * clamped * (3.0 - 2.0 * clamped)


def build_cluster_dabs(random_generator, start_u, width_u, reach_depth):
    """One hanging lobe: big wide dabs at the rim, mixed mid dabs tapering irregularly, a few strays below."""
    dabs = []
    centre_u = start_u + width_u * 0.5
    skew = random_generator.uniform(-0.25, 0.25)
    layer_count = 2 if width_u < 70 else 3 if reach_depth < 80 else 4
    for layer in range(layer_count):
        layer_fraction = layer / (layer_count - 1)
        half_width = width_u * 0.5 * (1.0 - 0.5 * layer_fraction ** 1.1) * random_generator.uniform(0.85, 1.1)
        layer_centre_u = centre_u + skew * layer_fraction * width_u * random_generator.uniform(0.3, 1.0)
        if layer == 0:
            # rim row: overlapping large dabs, wider than tall, sizes 0.45-0.9 m but never wider than the lobe
            cursor = start_u
            while cursor < start_u + width_u - 6:
                dab_width = min(random_generator.uniform(50, 100), start_u + width_u - cursor)
                dab_width = max(dab_width, min(width_u, 30.0))
                centre = min(cursor + dab_width * 0.5, start_u + width_u - dab_width * 0.5)
                dabs.append((centre, random_generator.uniform(6, 16), dab_width, random_generator.uniform(0.7, 0.9)))
                cursor += dab_width * random_generator.uniform(0.45, 0.65)
            continue
        depth = reach_depth * smooth_unit(layer_fraction) * 0.82 + random_generator.uniform(-4, 4) + 14
        main_width = max(half_width * 2.0 * random_generator.uniform(0.6, 0.9), 16.0)
        dabs.append((layer_centre_u, depth, main_width, random_generator.uniform(0.95, 1.2)))
        if half_width > 55:
            for side in (-1.0, 1.0):
                side_width = main_width * random_generator.uniform(0.35, 0.6)
                dabs.append((layer_centre_u + side * half_width * random_generator.uniform(0.45, 0.7),
                             depth + random_generator.uniform(-10, 14), side_width, random_generator.uniform(0.95, 1.2)))
    # lobe tip: one rounded dab whose bottom sits at the reach
    tip_width = max(width_u * 0.3 * random_generator.uniform(0.8, 1.2), 14.0)
    dabs.append((centre_u + skew * width_u * 0.5, reach_depth - tip_width * 0.55, tip_width, 1.1))
    # small strays under the lobe
    for _ in range(2 if reach_depth < 100 else 3):
        dabs.append((centre_u + random_generator.uniform(-0.45, 0.45) * width_u,
                     reach_depth + random_generator.uniform(6, 26), random_generator.uniform(10, 18), random_generator.uniform(1.0, 1.3)))
    return dabs


def build_dab_list():
    random_generator = np.random.default_rng(11)
    all_dabs = []
    for start_u, width_u, reach_depth in CLUSTER_LAYOUT:
        all_dabs.extend(build_cluster_dabs(random_generator, start_u, width_u, reach_depth))
    return all_dabs


DAB_LIST = build_dab_list()


def build_fill_dab_coverage():
    row_index, column_index = np.mgrid[0:STRIP_HEIGHT_PIXELS, 0:STRIP_WIDTH_PIXELS]
    pixel_u = column_index + 0.5
    pixel_depth = row_index + 0.5
    coverage = np.zeros((STRIP_HEIGHT_PIXELS, STRIP_WIDTH_PIXELS), dtype=np.float32)
    edge_softness = 1.5
    for centre_u_base, centre_depth, dab_width, height_ratio in DAB_LIST:
        radius_u = dab_width * 0.5
        radius_depth = dab_width * height_ratio * 0.5
        for wrap_shift in (-STRIP_WIDTH_PIXELS, 0, STRIP_WIDTH_PIXELS):
            normalised = np.sqrt(
                ((pixel_u - (centre_u_base + wrap_shift)) / radius_u) ** 2
                + ((pixel_depth - centre_depth) / radius_depth) ** 2
            )
            edge_distance = (1.0 - normalised) * (radius_u + radius_depth) * 0.5
            dab = np.clip(edge_distance / edge_softness + 0.5, 0.0, 1.0)
            coverage = np.maximum(coverage, dab)
    return coverage


def build_low_frequency_wash():
    random_generator = np.random.default_rng(7)
    grid_columns, grid_rows = 8, 4
    grid = random_generator.uniform(-1.0, 1.0, (grid_rows, grid_columns))
    wash = np.zeros((STRIP_HEIGHT_PIXELS, STRIP_WIDTH_PIXELS), dtype=np.float32)
    column_positions = np.arange(STRIP_WIDTH_PIXELS) / STRIP_WIDTH_PIXELS * grid_columns
    row_positions = np.arange(STRIP_HEIGHT_PIXELS) / STRIP_HEIGHT_PIXELS * (grid_rows - 1)
    column_floor = np.floor(column_positions).astype(int)
    column_fraction = column_positions - column_floor
    column_fraction = column_fraction * column_fraction * (3 - 2 * column_fraction)
    row_floor = np.minimum(np.floor(row_positions).astype(int), grid_rows - 2)
    row_fraction = row_positions - row_floor
    row_fraction = row_fraction * row_fraction * (3 - 2 * row_fraction)
    for row in range(STRIP_HEIGHT_PIXELS):
        left = grid[row_floor[row], column_floor % grid_columns]
        right = grid[row_floor[row], (column_floor + 1) % grid_columns]
        left_below = grid[row_floor[row] + 1, column_floor % grid_columns]
        right_below = grid[row_floor[row] + 1, (column_floor + 1) % grid_columns]
        top_mix = left + (right - left) * column_fraction
        bottom_mix = left_below + (right_below - left_below) * column_fraction
        wash[row] = top_mix + (bottom_mix - top_mix) * row_fraction[row]
    return wash * 0.03


def build_depth_ramp_with_wash():
    depth_fraction = (np.arange(STRIP_HEIGHT_PIXELS) + 0.5) / STRIP_HEIGHT_PIXELS
    smooth = depth_fraction * depth_fraction * (3.0 - 2.0 * depth_fraction)
    ramp = (1.0 - smooth)[:, None] * np.ones((1, STRIP_WIDTH_PIXELS), dtype=np.float32)
    return np.clip(ramp + build_low_frequency_wash(), 0.0, 1.0)


def main():
    red = build_fill_dab_coverage()
    green = build_depth_ramp_with_wash()
    image_data = np.zeros((STRIP_HEIGHT_PIXELS, STRIP_WIDTH_PIXELS, 3), dtype=np.uint8)
    image_data[..., 0] = np.round(red * 255).astype(np.uint8)
    image_data[..., 1] = np.round(green * 255).astype(np.uint8)
    repo_root = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
    output_path = os.path.join(repo_root, "Assets", "PaintedGround", "Textures", "Cliffs", "RimTransitionStrip.png")
    os.makedirs(os.path.dirname(output_path), exist_ok=True)
    Image.fromarray(image_data, "RGB").save(output_path)
    print("wrote", output_path)

    print("dab count:", len(DAB_LIST))
    print("row 0 coverage pct: %.1f" % (100.0 * (image_data[0, :, 0] >= 128).mean()))
    bare_columns = image_data[0:9, :, 0].max(axis=0) < 8
    print("bare gap runs (columns, rows 0-8, circular):", set_runs(bare_columns))
    previous_mean = 9.0
    for band_start, band_end in ((0, 40), (40, 100), (100, 200), (200, 256)):
        band_mean = image_data[band_start:band_end, :, 0].mean() / 255.0
        print("R mean rows %d-%d: %.4f %s" % (band_start, band_end, band_mean, "ok" if band_mean < previous_mean else "NOT DECREASING"))
        previous_mean = band_mean
    print("columns bare through row 60:", int((image_data[0:60, :, 0].max(axis=0) < 8).sum()))
    preview_path = "C:/Users/spenc/AppData/Local/Temp/claude/fbb2198090845187/4624e10f-3050-4876-879f-35550a6a4beb/scratchpad/strip_r_v4.png"
    Image.fromarray(np.tile(image_data[..., 0], (1, 2)), "L").save(preview_path)


def set_runs(bare_columns):
    """Circular run lengths of True values."""
    count = len(bare_columns)
    if bare_columns.all():
        return [count]
    start = int(np.argmin(bare_columns))
    rolled = np.roll(bare_columns, -start)
    runs = []
    run_length = 0
    for is_bare in rolled:
        if is_bare:
            run_length += 1
        else:
            if run_length:
                runs.append(run_length)
            run_length = 0
    if run_length:
        runs.append(run_length)
    return runs


if __name__ == "__main__":
    main()
