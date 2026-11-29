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
DAB_HEIGHT_OVER_WIDTH = 1.25

# Hand-authored dabs in pixels: (centre u px, centre depth px, width px, height over width).
# Clusters (start px, width px): 40/35, 170/110, 460/55, 615/170 (merged drape), 915/70.
# Bare gaps between them: 95, 180, 100, 130, 79 px (wrapping past u=1024 back to 40).
SOLID_ZONE_DABS = [
    (50, 6, 24, 1.3), (66, 12, 20, 1.4),
    (185, 4, 40, 1.2), (212, 8, 56, 1.3), (245, 3, 36, 1.25), (268, 10, 30, 1.4), (230, 0, 40, 1.2),
    (472, 3, 34, 1.2), (495, 7, 40, 1.3), (510, 1, 24, 1.4),
    (630, 4, 36, 1.2), (655, 9, 50, 1.3), (685, 2, 44, 1.2), (712, 6, 56, 1.25), (745, 3, 42, 1.4), (772, 8, 34, 1.3),
    (928, 5, 30, 1.3), (950, 8, 44, 1.2), (972, 2, 28, 1.4),
]
DRIP_DABS = [
    (52, 38, 11, 1.4), (52, 52, 9, 1.4), (53, 64, 8, 1.4),
    (190, 40, 20, 1.3), (191, 62, 17, 1.4), (189, 82, 14, 1.3), (190, 98, 12, 1.4),
    (225, 48, 28, 1.2), (226, 76, 24, 1.3), (224, 102, 21, 1.4), (226, 126, 18, 1.3),
    (225, 148, 16, 1.4), (224, 168, 14, 1.3), (225, 186, 12, 1.4), (225, 202, 10, 1.4),
    (262, 36, 18, 1.4), (263, 56, 16, 1.3), (262, 74, 14, 1.4), (263, 92, 12, 1.3), (262, 108, 10, 1.4), (262, 122, 9, 1.4),
    (478, 30, 24, 1.3), (479, 54, 20, 1.4), (478, 76, 17, 1.3), (479, 96, 14, 1.4), (478, 108, 11, 1.3),
    (502, 32, 16, 1.4), (503, 50, 13, 1.3), (502, 64, 11, 1.4),
    (640, 40, 34, 1.2), (641, 66, 28, 1.3), (640, 90, 22, 1.3), (641, 110, 17, 1.4),
    (690, 34, 60, 1.2), (691, 70, 44, 1.3), (690, 102, 36, 1.2), (691, 128, 28, 1.3), (690, 148, 20, 1.4),
    (728, 40, 22, 1.4), (728, 60, 18, 1.3), (729, 78, 15, 1.4),
    (760, 38, 40, 1.2), (760, 64, 30, 1.3), (761, 88, 22, 1.4), (760, 108, 16, 1.3),
    (940, 36, 24, 1.3), (941, 58, 21, 1.4), (940, 80, 18, 1.3), (941, 100, 16, 1.4), (940, 120, 14, 1.3),
    (941, 138, 12, 1.4), (940, 154, 11, 1.3), (940, 170, 10, 1.4), (940, 184, 9, 1.4),
    (970, 32, 16, 1.4), (970, 52, 14, 1.3), (971, 70, 12, 1.4), (970, 86, 10, 1.4),
]
STRAY_DABS = [(130, 120, 16, 1.3), (400, 190, 14, 1.4), (560, 64, 18, 1.2), (840, 220, 12, 1.4),
              (1000, 150, 13, 1.3), (580, 96, 10, 1.4), (330, 225, 11, 1.4)]
DAB_LIST = SOLID_ZONE_DABS + DRIP_DABS + STRAY_DABS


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
    preview_path = "C:/Users/spenc/AppData/Local/Temp/claude/fbb2198090845187/4624e10f-3050-4876-879f-35550a6a4beb/scratchpad/strip_r_v3.png"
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
