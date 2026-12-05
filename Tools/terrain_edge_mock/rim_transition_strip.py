"""Rim transition strip: 1024x256 tiling texture for the cliff rim.

R = rim-hang scallop (round 15A): the lower edge of fill hanging from the rim. Row 0 is always covered; each column's lower edge
is a fraction (0.45-1.0) of the hang depth the wall shader computes per pixel, shaped by overlapping rounded lobes (0.3-0.9 m wide).
G = smooth 1 -> 0 ramp down v plus a +-3% low-frequency wash.
B = foot fringe mask (round 15A, D-31): near-continuous tufted fringe, ~85 % of the foot line, merging rounded lobes 0.3-1.0 m tall
(wall shader span 1.25 m for tall walls) topped by many thin leaning blade tips 14-60 px tall, 3 gaps of 0.3-0.5 m per 8 m tile.
u spans 8 m (128 px/m); v spans 256 px = 2 m (128 px/m), row 0 = rim.
Output: Assets/Textures/Terrain/RimTransitions/RimTransitionStrip.png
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
FOOT_CLUMP_LAYOUT = [(330, 60), (260, 38), (280, 56)]
FOOT_LAYOUT_START_PX = 20
FOOT_MIN_LOBE_HEIGHT_PX = 61   # 0.3 m at the 1.25 m span
FOOT_MAX_LOBE_HEIGHT_PX = 190  # ~0.93 m
FOOT_MAX_HEIGHT_PX = 215       # blade tips; the shader fades the fringe from v 0.88 (225 px)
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
    """Per clump: overlapping rounded lobes (mixed width 40-190 px, height 28-150 px) whose outer edges meet the clump ends, ."""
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
                lobe_height = random_generator.uniform(FOOT_MIN_LOBE_HEIGHT_PX, FOOT_MAX_LOBE_HEIGHT_PX)
                lobes.append((cursor + lobe_width * 0.5, lobe_width, lobe_height, "lobe"))
                cursor += lobe_width * random_generator.uniform(0.55, 0.8) if cursor + lobe_width < clump_end - 1 else lobe_width
        clump_start = clump_end + gap_width
    return lobes


def build_foot_blade_tips():
    """Thin tapering blades along each clump (every 9-22 px, 25 px clear of clump ends): (base centre px, base width px, height px, lean px)."""
    random_generator = np.random.default_rng(47)
    blades = []
    clump_start = FOOT_LAYOUT_START_PX
    for clump_width, gap_width in FOOT_CLUMP_LAYOUT:
        clump_end = clump_start + clump_width
        cursor = clump_start + 25.0
        while cursor < clump_end - 25.0:
            blades.append((cursor, random_generator.uniform(6, 14), random_generator.uniform(14, 60), random_generator.uniform(-10, 10)))
            cursor += random_generator.uniform(9, 22)
        clump_start = clump_end + gap_width
    return blades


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
            profile = height * (1.0 - side ** 2.4) ** (1.0 / 2.4)
            tuft = np.clip((profile - height_above_foot) / FOOT_EDGE_SOFTNESS + 0.5, 0.0, 1.0)
            tuft = np.where(np.abs(pixel_u - (centre_u + wrap_shift)) < width * 0.5, tuft, 0.0)
            mask = np.maximum(mask, tuft)
    for blade_centre, base_width, blade_height, lean in build_foot_blade_tips():
        base_height = lobe_profile_1d(np.array([blade_centre]))[0]
        blade_height = min(blade_height, FOOT_MAX_HEIGHT_PX - base_height)
        if blade_height <= 1.0:
            continue
        blade_bottom = base_height - 8.0
        t = (height_above_foot - blade_bottom) / (blade_height + 8.0)
        inside = (t >= 0.0) & (t < 1.0)
        half_width = np.maximum(0.5 * base_width * (1.0 - t), 0.7)
        for wrap_shift in (-STRIP_WIDTH_PIXELS, 0, STRIP_WIDTH_PIXELS):
            centre_at_t = blade_centre + wrap_shift + lean * t
            coverage = np.clip(0.5 + (half_width - np.abs(pixel_u - centre_at_t)) / 1.0, 0.0, 1.0) * inside
            mask = np.maximum(mask, coverage.astype(np.float32))
    return mask


def build_rim_hang_scallop():
    """Per column the lower edge of the hanging fill as a 0.45-1.0 fraction of the strip height, from overlapping rounded lobes."""
    random_generator = np.random.default_rng(31)
    column_u = np.arange(STRIP_WIDTH_PIXELS) + 0.5
    profile = np.full(STRIP_WIDTH_PIXELS, 0.45, dtype=np.float32)
    cursor = 0.0
    while cursor < STRIP_WIDTH_PIXELS:
        lobe_width = random_generator.uniform(40, 115)
        lobe_depth = random_generator.uniform(0.62, 1.0)
        centre = cursor + lobe_width * 0.5
        for wrap_shift in (-STRIP_WIDTH_PIXELS, 0, STRIP_WIDTH_PIXELS):
            side = np.clip(np.abs(column_u - (centre + wrap_shift)) / (lobe_width * 0.5), 0.0, 1.0)
            lobe = 0.45 + (lobe_depth - 0.45) * (1.0 - side ** 2.2) ** (1.0 / 2.2)
            profile = np.maximum(profile, lobe)
        cursor += lobe_width * random_generator.uniform(0.5, 0.8)
    row_depth_fraction = ((np.arange(STRIP_HEIGHT_PIXELS) + 0.5) / STRIP_HEIGHT_PIXELS)[:, None]
    return np.clip((profile[None, :] - row_depth_fraction) * STRIP_HEIGHT_PIXELS / 2.5 + 0.5, 0.0, 1.0).astype(np.float32)


def main():
    red = build_rim_hang_scallop()
    green = build_depth_ramp_with_wash()
    image_data = np.zeros((STRIP_HEIGHT_PIXELS, STRIP_WIDTH_PIXELS, 3), dtype=np.uint8)
    image_data[..., 0] = np.round(red * 255).astype(np.uint8)
    image_data[..., 1] = np.round(green * 255).astype(np.uint8)
    image_data[..., 2] = np.round(build_foot_fringe_mask() * 255).astype(np.uint8)
    repo_root = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
    output_path = os.path.join(repo_root, "Assets", "Textures", "Terrain", "RimTransitions", "RimTransitionStrip.png")
    os.makedirs(os.path.dirname(output_path), exist_ok=True)
    Image.fromarray(image_data, "RGB").save(output_path)
    print("wrote", output_path)

    blue = image_data[..., 2]
    print("B row 255 coverage pct: %.1f" % (100.0 * (blue[255] >= 128).mean()))
    gap_runs = set_runs(blue[250:256].max(axis=0) < 8)
    print("B bare gap runs:", len(gap_runs), gap_runs)
    tallest_row = int(np.argmax(blue.max(axis=1) > 0))
    print("B max tuft v: %.3f (top row %d)" % ((255 - tallest_row) / 255.0, tallest_row))
    print("row 0 coverage pct: %.1f" % (100.0 * (image_data[0, :, 0] >= 128).mean()))
    bare_columns = image_data[0:9, :, 0].max(axis=0) < 8
    print("bare gap runs (columns, rows 0-8, circular):", set_runs(bare_columns))
    print("R lower edge fraction min %.2f max %.2f" % (float((image_data[..., 0] >= 128).sum(axis=0).min()) / STRIP_HEIGHT_PIXELS, float((image_data[..., 0] >= 128).sum(axis=0).max()) / STRIP_HEIGHT_PIXELS))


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
