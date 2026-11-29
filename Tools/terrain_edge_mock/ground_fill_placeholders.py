"""Busy, seamless 1024 px placeholder ground fills for the edge recreation scenes. The owner repaints these later.

One texture tiles every 12 m of ground (1 m = ~85 px). Everything is procedural; no reference art is read.
Retune value per fill with FILL_GAIN (multiplies the final colour) without touching the drawing code.

Run: python Tools/terrain_edge_mock/ground_fill_placeholders.py
"""
import argparse
import os

import numpy as np
from PIL import Image

SIZE = 1024
OUTPUT_FOLDER = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "PaintedGround", "Textures", "Recreations")
DEFAULT_PREVIEW_FOLDER = os.path.join(os.path.dirname(os.path.abspath(__file__)), "previews")

FILL_GAIN = {
    "Fill_Snow": 1.1,
    # Round 14: lower ground measured .388 vs the reference .318.
    "Fill_BlueGround": 1.15,
    # Round 18a: scaled by reference/capture in the Edges2 frame ((47,47,38) / (37,34,24)); the DuskOlive grade warms the fill.
    "Fill_ForestFloor": (1.207, 1.521, 1.979),
    # Round 9: x(0.74, 0.90, 1.12) so the Edges2 pit floor renders the reference's cool (34,38,36), not (46,42,32).
    "Fill_DarkBank": (1.05 * 0.74, 1.2 * 0.90, 1.5 * 1.12),
    # Round 14: x0.93 once the wet dapple was off (sand .616 vs .573).
    "Fill_Sand": (0.91, 0.89, 0.85),
    # Round 15: shelf was a pale slab (mean lum .709); gain 1.3 -> 1.0 plus darker base for a dark grey slab.
    "Fill_Shelf": 1.2,
    "Fill_MossTop": 1.0,
    "Fill_SeaFloor": 1.0,
    "Fill_Needles": (1.9, 1.3, 1.25),
    # Forest-floor gain times (0.81, 0.98, 1.30): the rendered rock top must read cooler and darker than the ground.
    # Round 9b: a further x(0.83, 0.87, 1.05) once rendered ((42,46,37) vs (35,40,39)).
    # Round 18: rescaled for the redrawn forest floor it derives from (was blue (32,43,51) vs reference (35,40,39)).
    "Fill_OutcropTop": (0.814, 1.203, 2.424),
}


SNOW_COVERAGE = 0.55
FROST_COVERAGE = 0.12
SHELF_BASE_COLOUR = (150, 142, 132)
SHELF_STRIATION_COLOUR = (24, 26, 30)
SHELF_PALE_CHIP_COLOUR = (190, 186, 178)
SHELF_FLOW_ANGLE_DEGREES = 35.0
SAND_BLOB_SEED = 1511
SAND_BLOB_AMPLITUDE = 0.03
# Round 16: the 12 m tile's big blobs left a 5 x 2 m view window at .149 spread (.204 wanted); 0.5-2 m patches carry it locally.
SAND_PATCH_AMPLITUDE = 0.13
# The retired wet-dapple pass also lifted the dry sand by ~1.08; restore it so the mean luminance matches the old fill.
SAND_MEAN_RESTORE = 1.078
SEA_FLOOR_COLOUR = (52, 64, 72)
SAND_BASE_COLOUR = (190, 186, 175)
SAND_SMALL_PEBBLES = 2400
SAND_STONES = 90
SAND_PALE_GRAINS = 1500
# Round 14 (observer): the wet clumps read as camouflage blotches; the reference sand is pale with pebbles, so the dapple is off.
SAND_WET_COVERAGE_CENTRE = 1.6
SAND_WET_DARKEN = 0.08
SAND_WET_TINT = (150, 152, 150)
SAND_WET_TINT_AMOUNT = 0.35
SAND_DRY_BRIGHTEN = 1.09
SAND_WET_PEBBLES = 1800
SAND_WET_SEED = 1031
MOSS_BASE_COLOUR = (44, 58, 42)


def luminance(rgb):
    return 0.2126 * rgb[..., 0] + 0.7152 * rgb[..., 1] + 0.0722 * rgb[..., 2]


def soft_blobs(rng, blob_size):
    """Wrapped low-pass noise in -1..1 whose features are roughly blob_size pixels."""
    noise = rng.standard_normal((SIZE, SIZE))
    frequency_y = np.fft.fftfreq(SIZE)[:, None]
    frequency_x = np.fft.fftfreq(SIZE)[None, :]
    sigma = 1.0 / (2.0 * np.pi * blob_size / 2.5)
    gaussian = np.exp(-(frequency_x ** 2 + frequency_y ** 2) / (2.0 * sigma ** 2))
    field = np.real(np.fft.ifft2(np.fft.fft2(noise) * gaussian))
    return field / np.abs(field).max()


def unit_field(rng, blob_size):
    field = soft_blobs(rng, blob_size)
    return (field - field.mean()) / field.std()


def blur_wrapped(layer, sigma_pixels):
    frequency_y = np.fft.fftfreq(SIZE)[:, None]
    frequency_x = np.fft.fftfreq(SIZE)[None, :]
    gaussian = np.exp(-2.0 * (np.pi * sigma_pixels) ** 2 * (frequency_x ** 2 + frequency_y ** 2))
    return np.real(np.fft.ifft2(np.fft.fft2(layer) * gaussian))


def smoothstep(edge_low, edge_high, values):
    fraction = np.clip((values - edge_low) / (edge_high - edge_low), 0.0, 1.0)
    return fraction * fraction * (3.0 - 2.0 * fraction)


def wrapped_region(centre_y, centre_x, patch_height, patch_width):
    rows = (centre_y + np.arange(patch_height) - patch_height // 2) % SIZE
    columns = (centre_x + np.arange(patch_width) - patch_width // 2) % SIZE
    return np.ix_(rows, columns)


def stamp_max(layer, centre_y, centre_x, patch):
    region = wrapped_region(centre_y, centre_x, patch.shape[0], patch.shape[1])
    layer[region] = np.maximum(layer[region], patch)


def wandering_path(rng, start_y, start_x, length, angle, kink_count, wobble):
    """Dense 1 px path; angle random-walks by wobble per step and jumps at kink_count random points."""
    increments = rng.normal(0.0, wobble, length)
    for kink_index in range(kink_count):
        increments[int(rng.integers(10, max(11, length - 10)))] += rng.normal(0.0, 0.7)
    angles = angle + np.cumsum(increments)
    points_y = start_y + np.cumsum(np.sin(angles))
    points_x = start_x + np.cumsum(np.cos(angles))
    return points_y, points_x, angles


def draw_path(layer, points_y, points_x, thickness, value):
    rows = np.round(points_y).astype(int)
    columns = np.round(points_x).astype(int)
    for offset_y in range(thickness):
        for offset_x in range(thickness):
            indices = ((rows + offset_y) % SIZE, (columns + offset_x) % SIZE)
            layer[indices] = np.maximum(layer[indices], value)


def make_ellipse_patch(rng, radius_low, radius_high, ellipse_count_low, ellipse_count_high, edge_softness):
    """Soft irregular blob as a union of overlapping ellipses. Returns (alpha, nearest normalised distance)."""
    radius = rng.uniform(radius_low, radius_high)
    extent = int(radius * 1.9) + 3
    offsets_y, offsets_x = np.mgrid[-extent:extent + 1, -extent:extent + 1].astype(np.float64)
    nearest = np.full(offsets_y.shape, 10.0)
    for ellipse_index in range(int(rng.integers(ellipse_count_low, ellipse_count_high + 1))):
        shift_y, shift_x = rng.uniform(-0.6, 0.6, 2) * radius
        axis_long = radius * rng.uniform(0.6, 1.0)
        axis_short = radius * rng.uniform(0.45, 0.8)
        angle = rng.uniform(0.0, np.pi)
        local_long = (offsets_x - shift_x) * np.cos(angle) + (offsets_y - shift_y) * np.sin(angle)
        local_short = -(offsets_x - shift_x) * np.sin(angle) + (offsets_y - shift_y) * np.cos(angle)
        distance = np.sqrt((local_long / axis_long) ** 2 + (local_short / axis_short) ** 2)
        nearest = np.minimum(nearest, distance)
    alpha = smoothstep(1.0, 1.0 - edge_softness, nearest)
    return alpha, nearest


def clustered_position(rng, acceptance):
    while True:
        centre_y = int(rng.integers(0, SIZE))
        centre_x = int(rng.integers(0, SIZE))
        if rng.random() < acceptance[centre_y, centre_x]:
            return centre_y, centre_x


def cluster_acceptance(rng, blob_size, floor):
    return floor + (1.0 - floor) * smoothstep(-1.2, 1.2, unit_field(rng, blob_size))


def composite(rgb, alpha, colour):
    return rgb * (1.0 - alpha[..., None]) + np.array(colour, dtype=np.float64)[None, None, :] * alpha[..., None]


def base_with_variation(rng, colour, relative_amount, blob_sizes):
    field = sum(unit_field(rng, blob_size) for blob_size in blob_sizes) / np.sqrt(len(blob_sizes))
    return np.array(colour, dtype=np.float64)[None, None, :] * (1.0 + relative_amount * field[..., None])


def scatter_flecks(rng, count, radius_low, radius_high, alpha_low, alpha_high):
    layer = np.zeros((SIZE, SIZE))
    for fleck_index in range(count):
        alpha, nearest = make_ellipse_patch(rng, radius_low, radius_high, 1, 2, 0.5)
        stamp_max(layer, int(rng.integers(0, SIZE)), int(rng.integers(0, SIZE)), alpha * rng.uniform(alpha_low, alpha_high))
    return layer


def scatter_strokes(rng, count, length_low, length_high, angle_centre, angle_spread, thickness, wobble, acceptance=None):
    layer = np.zeros((SIZE, SIZE))
    for stroke_index in range(count):
        if acceptance is None:
            start_y, start_x = int(rng.integers(0, SIZE)), int(rng.integers(0, SIZE))
        else:
            start_y, start_x = clustered_position(rng, acceptance)
        length = int(rng.integers(length_low, length_high + 1))
        points_y, points_x, angles = wandering_path(rng, start_y, start_x, length, angle_centre + rng.normal(0.0, angle_spread), 0, wobble)
        draw_path(layer, points_y, points_x, thickness, 1.0)
    return layer


def round_smudge(rng, radius, ring_strength):
    """Round soft smudge: (alpha, faint darker inner ring). Slightly oval, never lobed."""
    extent = int(radius * 1.25) + 3
    offsets_y, offsets_x = np.mgrid[-extent:extent + 1, -extent:extent + 1].astype(np.float64)
    squash = rng.uniform(0.8, 1.0)
    angle = rng.uniform(0.0, np.pi)
    local_long = offsets_x * np.cos(angle) + offsets_y * np.sin(angle)
    local_short = -offsets_x * np.sin(angle) + offsets_y * np.cos(angle)
    distance = np.sqrt((local_long / radius) ** 2 + (local_short / (radius * squash)) ** 2)
    alpha = smoothstep(1.0, 0.1, distance)
    ring = np.exp(-((distance - 0.6) / 0.2) ** 2) * ring_strength
    return alpha, ring


def clump_acceptance(rng, clump_size, floor, centre, softness):
    field = unit_field(rng, clump_size)
    return floor + (1.0 - floor) * smoothstep(centre - softness, centre + softness, field)


def paint_round_smudges(rng, acceptance, radius_low, radius_high, target_coverage, ring_chance, ring_low, ring_high, tone_low, max_count):
    """Stamps round smudges at clumped positions until mean(coverage > 0.5) reaches target. Returns coverage, ring, tone."""
    coverage = np.zeros((SIZE, SIZE))
    ring = np.zeros((SIZE, SIZE))
    tone = np.ones((SIZE, SIZE))
    placed = 0
    while np.mean(coverage > 0.5) < target_coverage and placed < max_count:
        radius = radius_low + (radius_high - radius_low) * rng.random() ** 1.5
        ring_strength = rng.uniform(ring_low, ring_high) if rng.random() < ring_chance else 0.0
        alpha, ring_patch = round_smudge(rng, radius, ring_strength)
        alpha = alpha * rng.uniform(0.75, 1.0)
        centre_y, centre_x = clustered_position(rng, acceptance)
        region = wrapped_region(centre_y, centre_x, alpha.shape[0], alpha.shape[1])
        replaces = alpha > coverage[region]
        tone[region] = np.where(replaces, rng.uniform(tone_low, 1.0), tone[region])
        ring[region] = np.where(alpha > 0.6, ring_patch, np.maximum(ring[region], ring_patch))
        coverage[region] = np.maximum(coverage[region], alpha)
        placed += 1
    return coverage, ring, tone


def curved_path(rng, start_y, start_x, length, angle, curvature, jitter):
    steps = np.arange(length)
    angles = angle + curvature * steps + np.cumsum(rng.normal(0.0, jitter, length))
    return start_y + np.cumsum(np.sin(angles)), start_x + np.cumsum(np.cos(angles)), angles


def scatter_pebbles(rng, acceptance, count, radius_low, radius_high):
    """Hard-edged round pebbles (radius in px) at clumped positions; returns a 0/1 layer."""
    layer = np.zeros((SIZE, SIZE))
    candidate_rows = rng.integers(0, SIZE, count * 6)
    candidate_columns = rng.integers(0, SIZE, count * 6)
    kept = rng.random(count * 6) < acceptance[candidate_rows, candidate_columns]
    rows = candidate_rows[kept][:count]
    columns = candidate_columns[kept][:count]
    radii = rng.uniform(radius_low, radius_high, rows.shape[0])
    extent = int(np.ceil(radius_high))
    for offset_y in range(-extent, extent + 1):
        for offset_x in range(-extent, extent + 1):
            inside = offset_y ** 2 + offset_x ** 2 <= radii ** 2
            layer[(rows[inside] + offset_y) % SIZE, (columns[inside] + offset_x) % SIZE] = 1.0
    return layer


def build_snow(rng):
    gap_field = unit_field(rng, 90)
    rgb = np.array((104, 112, 140), dtype=np.float64)[None, None, :] * (1.0 + 0.05 * gap_field[..., None])
    acceptance = clump_acceptance(rng, 190, 0.03, 0.2, 0.6)
    coverage, ring, tone = paint_round_smudges(rng, acceptance, 18, 58, SNOW_COVERAGE, 0.2, 0.15, 0.35, 0.96, 6000)
    dab_colour = np.array((228, 228, 238), dtype=np.float64)[None, None, :] * tone[..., None]
    dab_colour = dab_colour * (1.0 - 0.22 * ring[..., None])
    rgb = rgb * (1.0 - coverage[..., None]) + dab_colour * coverage[..., None]

    cracks = np.zeros((SIZE, SIZE))
    for crack_index in range(int(rng.integers(6, 11))):
        points_y, points_x, angles = wandering_path(rng, rng.integers(0, SIZE), rng.integers(0, SIZE), int(rng.integers(200, 601)), rng.uniform(0.0, 2 * np.pi), int(rng.integers(2, 5)), 0.02)
        draw_path(cracks, points_y, points_x, 2, 1.0)
    rgb = composite(rgb, cracks * (1.0 - smoothstep(0.2, 0.7, coverage)), (185, 190, 208))
    return rgb


def paint_frost_dabs(rng, acceptance, radius_low, radius_high, count):
    """Soft pale discs, most drawn as rings (brighter rim, darker centre). Returns (lift, centre_shade) layers."""
    lift = np.zeros((SIZE, SIZE))
    centre_shade = np.zeros((SIZE, SIZE))
    for dab_index in range(count):
        radius = radius_low + (radius_high - radius_low) * rng.random() ** 1.6
        extent = int(radius * 1.3) + 3
        offsets_y, offsets_x = np.mgrid[-extent:extent + 1, -extent:extent + 1].astype(np.float64)
        squash = rng.uniform(0.7, 1.0)
        angle = rng.uniform(0.0, np.pi)
        local_long = offsets_x * np.cos(angle) + offsets_y * np.sin(angle)
        local_short = -offsets_x * np.sin(angle) + offsets_y * np.cos(angle)
        distance = np.sqrt((local_long / radius) ** 2 + (local_short / (radius * squash)) ** 2)
        disc = smoothstep(1.05, 0.6, distance)
        strength = rng.uniform(0.25, 0.55)
        if rng.random() < 0.7:
            rim = np.exp(-((distance - 0.85) / 0.14) ** 2)
            lift_patch = np.clip(disc * 0.3 + rim * 0.7, 0.0, 1.0) * strength
            shade_patch = smoothstep(0.55, 0.0, distance) * 0.5 * strength
        else:
            lift_patch = disc * strength * 0.8
            shade_patch = np.zeros_like(disc)
        centre_y, centre_x = clustered_position(rng, acceptance)
        region = wrapped_region(centre_y, centre_x, lift_patch.shape[0], lift_patch.shape[1])
        lift[region] = np.maximum(lift[region], lift_patch)
        centre_shade[region] = np.maximum(centre_shade[region], shade_patch)
    return lift, centre_shade


def scatter_grass_flick_fans(rng, cluster_count, length_low, length_high):
    layer = np.zeros((SIZE, SIZE))
    for cluster_index in range(cluster_count):
        base_y, base_x = int(rng.integers(0, SIZE)), int(rng.integers(0, SIZE))
        fan_angle = rng.uniform(-np.pi, 0.0)
        for stroke_index in range(int(rng.integers(3, 6))):
            points_y, points_x, angles = wandering_path(rng, base_y + rng.integers(-4, 5), base_x + rng.integers(-9, 10), int(rng.integers(length_low, length_high + 1)), fan_angle + rng.normal(0.0, 0.15), 0, 0.09)
            draw_path(layer, points_y, points_x, 1, 1.0)
    return blur_wrapped(layer, 0.5) * 1.6


def build_blue_ground(rng):
    rgb = base_with_variation(rng, (65, 84, 100), 0.06, (200, 100))
    frost_acceptance = clump_acceptance(rng, 160, 0.07, 0.5, 0.5)
    lift, centre_shade = paint_frost_dabs(rng, frost_acceptance, 12, 34, 620)
    lift = blur_wrapped(lift, 2.2)
    centre_shade = blur_wrapped(centre_shade, 2.5)

    pitted_mask = smoothstep(0.2, 1.3, unit_field(rng, 60)) * frost_acceptance
    grain = blur_wrapped(rng.standard_normal((SIZE, SIZE)), 1.6)
    pitted = blur_wrapped(pitted_mask * smoothstep(-0.8, 0.8, grain / grain.std()), 1.0)
    lift = lift + 0.45 * blur_wrapped(pitted_mask, 10.0)
    lift = np.maximum(lift, pitted * 0.9)

    rgb = composite(rgb, np.clip(lift, 0.0, 1.0) * 0.7, (150, 172, 186))
    rgb = rgb * (1.0 - 0.3 * centre_shade[..., None])

    light_flicks = scatter_grass_flick_fans(rng, 200, 9, 20)
    dark_flicks = scatter_grass_flick_fans(rng, 90, 9, 18)
    rgb = composite(rgb, np.clip(dark_flicks, 0.0, 1.0) * 0.5, (38, 54, 66))
    return composite(rgb, np.clip(light_flicks, 0.0, 1.0) * 0.35, (150, 172, 188))


def build_litter(rng, base, mottling, light_colour, dark_colour, light_count, dark_count, twig_count, twig_colour):
    rgb = base_with_variation(rng, base, mottling, (260, 120, 60))
    light_layer = scatter_flecks(rng, light_count, 1.5, 4.5, 0.55, 1.0)
    dark_layer = scatter_flecks(rng, dark_count, 1.5, 4.5, 0.55, 1.0)
    rgb = composite(rgb, dark_layer, dark_colour)
    rgb = composite(rgb, light_layer, light_colour)
    twigs = scatter_strokes(rng, twig_count, 12, 36, 0.0, 1.6, 2, 0.04)
    return composite(rgb, twigs * 0.8, twig_colour)


def scatter_scribble_tufts(rng, cluster_count, length_low, length_high, thickness):
    """Short wobbly strokes in little groups of two or three, biased horizontal like hand-drawn grass marks."""
    layer = np.zeros((SIZE, SIZE))
    for cluster_index in range(cluster_count):
        base_y, base_x = int(rng.integers(0, SIZE)), int(rng.integers(0, SIZE))
        for stroke_index in range(int(rng.integers(2, 4))):
            points_y, points_x, angles = wandering_path(rng, base_y + rng.integers(-6, 7), base_x + rng.integers(-10, 11), int(rng.integers(length_low, length_high + 1)), rng.normal(0.0, 0.7), 0, 0.22)
            draw_path(layer, points_y, points_x, thickness, 1.0)
    return blur_wrapped(layer, 1.0) * 2.0


def build_forest_floor(rng):
    large_field = unit_field(rng, 320) * 0.8 + unit_field(rng, 150) * 0.6
    warm_field = unit_field(rng, 260)
    rgb = np.array((50, 46, 30), dtype=np.float64)[None, None, :] * (1.0 + 0.2 * large_field[..., None])
    rgb[..., 0] *= 1.0 + 0.06 * warm_field
    rgb[..., 2] *= 1.0 - 0.06 * warm_field
    rgb = rgb * (1.0 + 0.03 * unit_field(rng, 40)[..., None])

    rgb = composite(rgb, np.clip(scatter_scribble_tufts(rng, 60, 14, 30, 2), 0.0, 1.0) * 0.3, (78, 82, 52))
    rgb = composite(rgb, np.clip(scatter_scribble_tufts(rng, 150, 14, 34, 2), 0.0, 1.0) * 0.5, (28, 31, 20))
    rgb = composite(rgb, scatter_flecks(rng, 500, 1.0, 2.2, 0.5, 0.9), (84, 78, 50))
    return composite(rgb, scatter_flecks(rng, 500, 1.0, 2.2, 0.5, 0.9), (28, 28, 20))


def build_outcrop_top(rng):
    rgb = build_forest_floor(rng)
    moss_acceptance = clump_acceptance(rng, 110, 0.02, 0.6, 0.5)
    moss_patches = scatter_flecks(rng, 140, 9.0, 22.0, 0.4, 0.75) * smoothstep(0.1, 0.5, moss_acceptance)
    return composite(rgb, moss_patches, (40, 50, 46))


def build_dark_bank(rng):
    return build_litter(rng, (48, 52, 47), 0.08, (76, 80, 68), (26, 29, 27), 8000, 8000, 70, (28, 28, 24))


def stamp_pebbles_with_shadow_edge(rgb, pebbles, pebble_colour, shadow_strength):
    """Pebbles in pebble_colour with a darker rim along their lower edge."""
    lower_edge = np.clip(np.roll(pebbles, 1, axis=0) - pebbles, 0.0, 1.0)
    rgb = composite(rgb, lower_edge * shadow_strength, (70, 76, 86))
    return composite(rgb, pebbles * 0.95, pebble_colour)


def stamp_outlined_pebble(rgb, rng, centre_y, centre_x, semi_long, outline_colour, fill_colour):
    """Blue-grey oval with a 1-2 px darker ring around a slightly darker fill, composited in place."""
    semi_short = semi_long * rng.uniform(0.5, 0.9)
    extent = int(semi_long) + 3
    offsets_y, offsets_x = np.mgrid[-extent:extent + 1, -extent:extent + 1].astype(np.float64)
    angle = rng.uniform(0.0, np.pi)
    local_long = offsets_x * np.cos(angle) + offsets_y * np.sin(angle)
    local_short = -offsets_x * np.sin(angle) + offsets_y * np.cos(angle)
    distance = np.sqrt((local_long / semi_long) ** 2 + (local_short / semi_short) ** 2)
    pixels_from_edge = (distance - 1.0) * semi_short
    fill_alpha = smoothstep(0.5, -0.5, pixels_from_edge) * 0.4
    ring_alpha = np.clip(1.0 - np.abs(pixels_from_edge + 0.5) / rng.uniform(0.8, 1.3), 0.0, 1.0) * 0.8
    region = wrapped_region(centre_y, centre_x, distance.shape[0], distance.shape[1])
    patch = rgb[region]
    patch = patch * (1.0 - fill_alpha[..., None]) + np.array(fill_colour, dtype=np.float64) * fill_alpha[..., None]
    rgb[region] = patch * (1.0 - ring_alpha[..., None]) + np.array(outline_colour, dtype=np.float64) * ring_alpha[..., None]


def build_sand(rng):
    broad_field = unit_field(rng, 200) * 0.6 + unit_field(rng, 80) * 0.5
    rgb = np.array((165, 174, 179), dtype=np.float64)[None, None, :] * (1.0 + 0.09 * broad_field[..., None]) * (1.0 + 0.03 * unit_field(rng, 25)[..., None])
    for flecks_darker in (True, False):
        grain_layer = np.zeros((SIZE, SIZE))
        grain_rows = rng.integers(0, SIZE, 90000)
        grain_columns = rng.integers(0, SIZE, 90000)
        grain_layer[grain_rows, grain_columns] = rng.uniform(0.4, 1.0, 90000)
        rgb = rgb * (1.0 + (-0.08 if flecks_darker else 0.07) * grain_layer[..., None])

    drift_acceptance = clump_acceptance(rng, 80, 0.12, 0.2, 0.6)
    for dot_index in range(1600):
        dot_y, dot_x = clustered_position(rng, drift_acceptance)
        stamp_outlined_pebble(rgb, rng, dot_y, dot_x, rng.uniform(1.6, 2.6), (96, 108, 118), (120, 132, 142))
    for pebble_index in range(1100):
        pebble_y, pebble_x = clustered_position(rng, drift_acceptance)
        stamp_outlined_pebble(rgb, rng, pebble_y, pebble_x, rng.uniform(3.0, 7.5), (66, 78, 92), (108, 120, 132))
    return rgb


def add_sand_big_value_blobs(blob_rng, rgb):
    # Own RNG so the grain/pebble streams stay identical; mean is restored so only the spread rises.
    field = unit_field(blob_rng, SIZE // 2) * 0.6 + unit_field(blob_rng, SIZE // 4) * 0.8
    mean_before = rgb.mean()
    rgb = rgb * (1.0 + SAND_BLOB_AMPLITUDE * field[..., None])
    patch_field = unit_field(blob_rng, 110) * 0.7 + unit_field(blob_rng, 40) * 0.5
    rgb = rgb * (1.0 + SAND_PATCH_AMPLITUDE * np.clip(patch_field, -2.2, 2.2)[..., None])
    return rgb * (mean_before / rgb.mean()) * SAND_MEAN_RESTORE


def add_sand_wet_dapple(wet_rng, rgb):
    # Own RNG so the dry-sand streams above stay identical to before this pass.
    clump_field = unit_field(wet_rng, 26) * 0.8 + unit_field(wet_rng, 11) * 0.45
    wetness = smoothstep(SAND_WET_COVERAGE_CENTRE - 0.25, SAND_WET_COVERAGE_CENTRE + 0.25, clump_field)
    wet_mask = wetness[..., None]
    wet_colour = rgb * (1.0 - SAND_WET_DARKEN)
    wet_colour = wet_colour * (1.0 - SAND_WET_TINT_AMOUNT) + np.array(SAND_WET_TINT, dtype=np.float64)[None, None, :] * (1.0 - SAND_WET_DARKEN) * SAND_WET_TINT_AMOUNT
    rgb = rgb * SAND_DRY_BRIGHTEN * (1.0 - wet_mask) + wet_colour * wet_mask
    wet_pebbles = scatter_pebbles(wet_rng, 0.04 + 0.96 * wetness, SAND_WET_PEBBLES, 1.0, 2.4)
    lit_tops = np.clip(wet_pebbles - np.roll(wet_pebbles, 1, axis=0), 0.0, 1.0)
    rgb = composite(rgb, wet_pebbles * 0.9, (70, 72, 74))
    return composite(rgb, lit_tops * 0.85, (200, 200, 196))


def build_sea_floor(rng):
    field = (unit_field(rng, 200) + unit_field(rng, 110) + unit_field(rng, 60)) / np.sqrt(3.0)
    return np.array(SEA_FLOOR_COLOUR, dtype=np.float64)[None, None, :] * (1.0 + 0.05 * field[..., None])


def tapered_stroke_alpha(points_y, points_x, max_width):
    """Antialiased stroke along a path, thin to thick to thin, wrapped on the tile."""
    count = len(points_y)
    radius = 0.5 * max_width * np.sin(np.pi * (np.arange(count) + 0.5) / count) ** 0.8
    rows = np.round(points_y).astype(int)
    columns = np.round(points_x).astype(int)
    fraction_y = points_y - rows
    fraction_x = points_x - columns
    layer = np.zeros((SIZE, SIZE))
    reach = int(np.ceil(max_width * 0.5)) + 1
    for offset_y in range(-reach, reach + 1):
        for offset_x in range(-reach, reach + 1):
            distance = np.hypot(offset_y - fraction_y, offset_x - fraction_x)
            coverage = np.clip(radius + 0.5 - distance, 0.0, 1.0)
            indices = ((rows + offset_y) % SIZE, (columns + offset_x) % SIZE)
            np.maximum.at(layer, indices, coverage)
    return layer


def draw_shelf_flow_clusters(rng):
    """10-16 clusters of 3-6 near-parallel curved, tapered strokes sharing one flow direction."""
    ink = np.zeros((SIZE, SIZE))
    for cluster_index in range(int(rng.integers(10, 17))):
        centre_y = float(rng.uniform(0.0, SIZE))
        centre_x = float(rng.uniform(0.0, SIZE))
        cluster_angle = np.radians(SHELF_FLOW_ANGLE_DEGREES + rng.uniform(-15.0, 15.0))
        cluster_curvature = float(rng.uniform(-0.0012, 0.0012))
        across_y = np.cos(cluster_angle)
        across_x = -np.sin(cluster_angle)
        spacing = float(rng.uniform(5.0, 16.0))
        for stroke_index in range(int(rng.integers(3, 7))):
            sideways = (stroke_index - 2.0) * spacing + float(rng.uniform(-3.0, 3.0))
            slide = float(rng.uniform(-40.0, 40.0))
            length = int(rng.uniform(0.15, 0.35) * SIZE)
            start_y = centre_y + sideways * across_y + slide * np.sin(cluster_angle)
            start_x = centre_x + sideways * across_x + slide * np.cos(cluster_angle)
            curvature = cluster_curvature + float(rng.uniform(-0.0004, 0.0004))
            points_y, points_x, angles = curved_path(rng, start_y, start_x, length, cluster_angle + float(rng.normal(0.0, 0.03)), curvature, 0.004)
            stroke = tapered_stroke_alpha(points_y, points_x, float(rng.uniform(1.6, 3.6)))
            ink = np.maximum(ink, stroke * float(rng.uniform(0.35, 0.6)))
    return ink


def build_shelf(rng):
    mottle = unit_field(rng, SIZE // 3) * 0.03 + unit_field(rng, SIZE // 8) * 0.03
    rgb = np.array(SHELF_BASE_COLOUR, dtype=np.float64)[None, None, :] * (1.0 + mottle[..., None])
    rgb = composite(rgb, draw_shelf_flow_clusters(rng), SHELF_STRIATION_COLOUR)
    everywhere = np.ones((SIZE, SIZE))
    dark_flecks = scatter_pebbles(rng, everywhere, 450, 0.6, 1.5)
    rgb = composite(rgb, dark_flecks * 0.3, SHELF_STRIATION_COLOUR)
    pale_chips = scatter_pebbles(rng, everywhere, 70, 1.0, 2.0)
    return composite(rgb, pale_chips * 0.22, SHELF_PALE_CHIP_COLOUR)


def build_moss_top(rng):
    rgb = base_with_variation(rng, MOSS_BASE_COLOUR, 0.06, (200, 90))
    hollow_acceptance = clump_acceptance(rng, 90, 0.02, 0.6, 0.5)
    hollows = scatter_flecks(rng, 260, 6.0, 16.0, 0.35, 0.7) * smoothstep(0.1, 0.5, hollow_acceptance)
    rgb = composite(rgb, hollows, (26, 36, 30))
    clump_field = clump_acceptance(rng, 60, 0.15, 0.0, 0.8)
    blades_dark = scatter_strokes(rng, 5000, 5, 12, -np.pi / 2.0, 0.45, 1, 0.08, clump_field)
    blades_light = scatter_strokes(rng, 4500, 5, 11, -np.pi / 2.0, 0.45, 1, 0.08, clump_field)
    rgb = composite(rgb, blades_dark * 0.7, (34, 52, 36))
    return composite(rgb, blades_light * 0.55, (78, 98, 62))


def build_needles(rng):
    rgb = base_with_variation(rng, (48, 37, 32), 0.07, (440, 280, 200))
    marks = np.zeros((SIZE, SIZE))
    attempts = 0
    target_coverage = float(rng.uniform(0.04, 0.08))
    while np.count_nonzero(marks) / marks.size < target_coverage and attempts < 6000:
        length = int(rng.integers(120, 241))
        points_y, points_x, angles = wandering_path(rng, rng.integers(0, SIZE), rng.integers(0, SIZE), length, rng.normal(0.0, 0.25), 0, 0.0)
        streak = np.zeros((SIZE, SIZE))
        draw_path(streak, points_y, points_x, 2, 1.0)
        shade = rng.choice([-1.0, 1.0])
        marks = np.where(streak > 0, shade, marks)
        attempts += 1
    return rgb * (1.0 + 0.045 * marks[..., None])


FILLS = [
    ("Fill_Snow", build_snow, 11),
    ("Fill_BlueGround", build_blue_ground, 12),
    ("Fill_ForestFloor", build_forest_floor, 13),
    ("Fill_DarkBank", build_dark_bank, 14),
    ("Fill_Sand", build_sand, 15),
    ("Fill_Shelf", build_shelf, 16),
    ("Fill_SeaFloor", build_sea_floor, 18),
    ("Fill_Needles", build_needles, 17),
    ("Fill_MossTop", build_moss_top, 19),
    ("Fill_OutcropTop", build_outcrop_top, 20),
]


def main():
    argument_parser = argparse.ArgumentParser()
    argument_parser.add_argument("--preview-folder", default=DEFAULT_PREVIEW_FOLDER)
    argument_parser.add_argument("--only", nargs="*", default=None, help="fill names to regenerate; default all")
    parsed_arguments = argument_parser.parse_args()
    preview_folder = parsed_arguments.preview_folder
    os.makedirs(OUTPUT_FOLDER, exist_ok=True)
    os.makedirs(preview_folder, exist_ok=True)
    for name, builder, seed in FILLS:
        if parsed_arguments.only is not None and name not in parsed_arguments.only:
            continue
        rgb_255 = builder(np.random.default_rng(seed)) * np.asarray(FILL_GAIN[name], dtype=np.float64)
        pixels = np.round(np.clip(rgb_255, 0.0, 255.0)).astype(np.uint8)
        Image.fromarray(pixels, "RGB").save(os.path.join(OUTPUT_FOLDER, name + ".png"))
        Image.fromarray(np.tile(pixels, (2, 2, 1)), "RGB").save(os.path.join(preview_folder, name + "_2x2.png"))
        lum = luminance(pixels.astype(np.float64) / 255.0)
        low, high = np.percentile(lum, [10, 90])
        mean_srgb = pixels.reshape(-1, 3).mean(axis=0)
        print("%s  mean sRGB (%.0f,%.0f,%.0f)  lum std %.3f  mean lum %.3f  spread p90-p10 %.3f" % (name, mean_srgb[0], mean_srgb[1], mean_srgb[2], lum.std(), lum.mean(), high - low))


if __name__ == "__main__":
    main()
