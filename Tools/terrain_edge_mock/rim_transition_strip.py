"""Rim transition strip: 1024x256 tiling texture for the cliff rim.

R = hand-placed fill dabs (explicit coordinate lists, clusters with bare gaps between).
G = smooth 1 -> 0 ramp down v plus a +-3% low-frequency wash.
B = foot fringe mask: lower-ground grass tufts rising from the bottom row (the foot line, v = 0 in Unity). Clusters of overlapping
tufts with bare gaps between; overlapping rounded lobes grouped in clumps with 5 bare gaps; nothing above v 0.6.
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

# Round 7A (ledger D-11): 8 small clusters per 8 m tile, clearly unequal, three bare stretches of 1.0-1.2 m (wrapping gaps).
# (start px, width px, reach px below the rim row). Largest lobe 100 px = 0.78 m wide, 100 px = 0.78 m deep; nothing below v 0.45.
CLUSTER_LAYOUT = [
    (20, 100, 100),
    (160, 40, 46),
    (235, 64, 70),
    (430, 28, 32),
    (610, 76, 86),
    (720, 36, 42),
    (900, 56, 62),
    (975, 30, 34),
]
# Foot fringe, round 12A: soft CLUMPS of the lower ground riding up the wall base, not stalagmite teeth.
# Layout round the 1024 px tile (8 m): (clump width px, gap width px). 5 gaps of 0.4-0.9 m, clump runs 0.3-1.9 m, ~64 % foot coverage.
FOOT_CLUMP_LAYOUT = [(240, 60), (150, 100), (170, 52), (52, 90), (40, 70)]
FOOT_LAYOUT_START_PX = 20
FOOT_MAX_HEIGHT_PX = 150  # v 0.59 of the 256 px strip: nothing above v 0.6
FOOT_BLADE_COUNT_BY_CLUMP = {240: 3, 150: 2, 170: 2, 52: 0, 40: 0}
FOOT_EDGE_SOFTNESS = 2.5
RIM_ATTACH_FRACTION = 0.72  # dab centre depth as a fraction of its vertical radius: keeps the top row's chord well under the full width


def build_cluster_dabs(random_generator, start_u, width_u, reach_depth):
    """One cluster: 2-5 overlapping rounded dabs (big one touching the rim) plus 1-3 small strays below."""
    dabs = []
    centre_u = start_u + width_u * 0.5
    main_width = width_u * random_generator.uniform(0.62, 0.74)
    main_radius_depth = main_width * 0.5
    dabs.append((centre_u + random_generator.uniform(-0.08, 0.08) * width_u, main_radius_depth * RIM_ATTACH_FRACTION, main_width, 1.0))
    extra_count = 1 if width_u < 45 else 2 if width_u < 80 else 3
    for index in range(extra_count):
        side = -1.0 if index % 2 == 0 else 1.0
        extra_width = width_u * random_generator.uniform(0.32, 0.5)
        offset_u = side * (width_u * 0.5 - extra_width * 0.5) * random_generator.uniform(0.7, 1.0)
        extra_depth = min(reach_depth - extra_width * 0.5 - 3.0, main_radius_depth * random_generator.uniform(0.9, 1.5))
        dabs.append((centre_u + offset_u, max(extra_depth, extra_width * 0.3), extra_width, 1.0))
    stray_count = 1 if reach_depth < 50 else 2 if reach_depth < 90 else 3
    for _ in range(stray_count):
        stray_width = random_generator.uniform(9, 14)
        dabs.append((centre_u + random_generator.uniform(-0.3, 0.3) * width_u,
                     reach_depth - stray_width * 0.5 - random_generator.uniform(0, 4), stray_width, 1.0))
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


def build_foot_lobes():
    """Per clump: overlapping rounded lobes (mixed width 40-190 px, height 28-150 px) whose outer edges meet the clump ends, plus short blade tips."""
    random_generator = np.random.default_rng(23)
    lobes = []  # (centre px, width px, height px, kind)
    clump_start = FOOT_LAYOUT_START_PX
    for clump_width, gap_width in FOOT_CLUMP_LAYOUT:
        clump_end = clump_start + clump_width
        if clump_width <= 60:
            lobes.append((clump_start + clump_width * 0.5, clump_width, random_generator.uniform(30, 44), "lobe"))
        else:
            cursor = clump_start
            while cursor < clump_end - 1:
                remaining = clump_end - cursor
                lobe_width = min(random_generator.uniform(60, 130), remaining)
                if remaining - lobe_width < 45:
                    lobe_width = remaining
                lobe_height = random_generator.uniform(34, 112)
                lobes.append((cursor + lobe_width * 0.5, lobe_width, lobe_height, "lobe"))
                cursor += lobe_width * random_generator.uniform(0.55, 0.8) if cursor + lobe_width < clump_end - 1 else lobe_width
            for _ in range(FOOT_BLADE_COUNT_BY_CLUMP.get(clump_width, 0)):
                blade_centre = random_generator.uniform(clump_start + 0.2 * clump_width, clump_end - 0.2 * clump_width)
                lobes.append((blade_centre, random_generator.uniform(12, 18), random_generator.uniform(14, 26), "blade"))
        clump_start = clump_end + gap_width
    return lobes


def build_foot_fringe_mask():
    row_index, column_index = np.mgrid[0:STRIP_HEIGHT_PIXELS, 0:STRIP_WIDTH_PIXELS]
    pixel_u = column_index + 0.5
    height_above_foot = (STRIP_HEIGHT_PIXELS - 1 - row_index) + 0.5
    lobes = build_foot_lobes()
    column_u = np.arange(STRIP_WIDTH_PIXELS) + 0.5

    def lobe_profile_1d(columns):
        profile = np.zeros_like(columns)
        for centre_u, width, height, kind in lobes:
            if kind != "lobe":
                continue
            side = np.clip(np.abs(columns - centre_u) / (width * 0.5), 0.0, 1.0)
            profile = np.maximum(profile, height * (1.0 - side ** 2.4) ** (1.0 / 2.4))
        return profile

    mask = np.zeros((STRIP_HEIGHT_PIXELS, STRIP_WIDTH_PIXELS), dtype=np.float32)
    for centre_u, width, height, kind in lobes:
        for wrap_shift in (-STRIP_WIDTH_PIXELS, 0, STRIP_WIDTH_PIXELS):
            side = np.clip(np.abs(pixel_u - (centre_u + wrap_shift)) / (width * 0.5), 0.0, 1.0)
            if kind == "lobe":
                profile = height * (1.0 - side ** 2.4) ** (1.0 / 2.4)
            else:
                base = lobe_profile_1d(np.array([centre_u]))[0]
                profile = (base - 6.0 + height * (1.0 - side ** 2)) * (side < 1.0)
                profile = np.minimum(profile, FOOT_MAX_HEIGHT_PX)
            tuft = np.clip((profile - height_above_foot) / FOOT_EDGE_SOFTNESS + 0.5, 0.0, 1.0)
            tuft = np.where(np.abs(pixel_u - (centre_u + wrap_shift)) < width * 0.5, tuft, 0.0)
            mask = np.maximum(mask, tuft)
    return mask


def main():
    red = build_fill_dab_coverage()
    green = build_depth_ramp_with_wash()
    image_data = np.zeros((STRIP_HEIGHT_PIXELS, STRIP_WIDTH_PIXELS, 3), dtype=np.uint8)
    image_data[..., 0] = np.round(red * 255).astype(np.uint8)
    image_data[..., 1] = np.round(green * 255).astype(np.uint8)
    image_data[..., 2] = np.round(build_foot_fringe_mask() * 255).astype(np.uint8)
    repo_root = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
    output_path = os.path.join(repo_root, "Assets", "PaintedGround", "Textures", "Cliffs", "RimTransitionStrip.png")
    os.makedirs(os.path.dirname(output_path), exist_ok=True)
    Image.fromarray(image_data, "RGB").save(output_path)
    print("wrote", output_path)

    blue = image_data[..., 2]
    print("B row 255 coverage pct: %.1f" % (100.0 * (blue[255] >= 128).mean()))
    gap_runs = set_runs(blue[250:256].max(axis=0) < 8)
    print("B bare gap runs:", len(gap_runs), gap_runs)
    tallest_row = int(np.argmax(blue.max(axis=1) > 0))
    print("B max tuft v: %.3f (top row %d)" % ((255 - tallest_row) / 255.0, tallest_row))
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
