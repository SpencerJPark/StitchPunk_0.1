"""Busy, seamless 1024 px placeholder ground fills for the edge recreation scenes. The owner repaints these later.

One texture tiles every 12 m of ground (1 m = ~85 px). Everything is procedural; no reference art is read.
Retune value per fill with FILL_GAIN (multiplies the final colour) without touching the drawing code.

Run: python Tools/terrain_edge_mock/ground_fill_placeholders.py
"""
import os

import numpy as np
from PIL import Image

SIZE = 1024
OUTPUT_FOLDER = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "PaintedGround", "Textures", "Recreations")
PREVIEW_FOLDER = "C:/Users/spenc/AppData/Local/Temp/claude/fbb2198090845187/16461881-ba7c-46cb-9b9e-9db356badffe/scratchpad/fills"

FILL_GAIN = {
    "Fill_Snow": 1.1,
    "Fill_BlueGround": 1.32,
    "Fill_ForestFloor": (0.95, 1.1, 1.25),
    "Fill_DarkBank": (1.05, 1.2, 1.5),
    "Fill_Sand": 1.0,
    "Fill_Shelf": 1.0,
    "Fill_Needles": 1.0,
}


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


def build_snow(rng):
    gap_field = unit_field(rng, 90)
    rgb = np.array((104, 112, 140), dtype=np.float64)[None, None, :] * (1.0 + 0.05 * gap_field[..., None])
    acceptance = cluster_acceptance(rng, 160, 0.12)
    coverage = np.zeros((SIZE, SIZE))
    tone = np.ones((SIZE, SIZE))
    ring = np.zeros((SIZE, SIZE))
    placed = 0
    while np.mean(coverage > 0.5) < 0.55 and placed < 3000:
        alpha, nearest = make_ellipse_patch(rng, 12, 45, 2, 4, 0.5)
        ring_strength = 0.0 if rng.random() < 0.6 else rng.uniform(0.3, 0.6)
        ring_patch = np.exp(-((nearest - 0.86) / 0.09) ** 2) * ring_strength
        centre_y, centre_x = clustered_position(rng, acceptance)
        region = wrapped_region(centre_y, centre_x, alpha.shape[0], alpha.shape[1])
        replaces = alpha > coverage[region]
        tone[region] = np.where(replaces, rng.uniform(0.92, 1.0), tone[region])
        ring[region] = np.where(alpha > 0.6, ring_patch, np.maximum(ring[region], ring_patch))
        coverage[region] = np.maximum(coverage[region], alpha)
        placed += 1
    dab_colour = np.array((228, 228, 238), dtype=np.float64)[None, None, :] * tone[..., None]
    dab_colour = dab_colour * (1.0 - 0.22 * ring[..., None])
    rgb = rgb * (1.0 - coverage[..., None]) + dab_colour * coverage[..., None]

    cracks = np.zeros((SIZE, SIZE))
    for crack_index in range(int(rng.integers(6, 11))):
        points_y, points_x, angles = wandering_path(rng, rng.integers(0, SIZE), rng.integers(0, SIZE), int(rng.integers(200, 601)), rng.uniform(0.0, 2 * np.pi), int(rng.integers(2, 5)), 0.02)
        draw_path(cracks, points_y, points_x, 2, 1.0)
    rgb = composite(rgb, cracks * (1.0 - smoothstep(0.2, 0.7, coverage)), (185, 190, 208))
    return rgb


def build_blue_ground(rng):
    rgb = base_with_variation(rng, (74, 96, 110), 0.07, (200, 100))
    frost_field = unit_field(rng, 70) + 0.6 * unit_field(rng, 200) + 0.35 * unit_field(rng, 25)
    threshold = np.quantile(frost_field, 0.75)
    frost = smoothstep(threshold - 0.25, threshold + 0.35, frost_field)
    rgb = composite(rgb, frost * 0.55, (150, 168, 178))

    tuft_layer = np.zeros((SIZE, SIZE))
    for cluster_index in range(520):
        base_y, base_x = int(rng.integers(0, SIZE)), int(rng.integers(0, SIZE))
        for stroke_index in range(int(rng.integers(3, 8))):
            length = int(rng.integers(10, 26))
            points_y, points_x, angles = wandering_path(rng, base_y + rng.integers(-3, 4), base_x + rng.integers(-5, 6), length, -np.pi / 2 + rng.normal(0.0, 0.3), 0, 0.03)
            draw_path(tuft_layer, points_y, points_x, 2, 1.0)
    rgb = composite(rgb, tuft_layer * 0.85, (45, 62, 72))
    ticks = scatter_strokes(rng, 450, 4, 9, 0.0, 3.0, 2, 0.05)
    rgb = composite(rgb, ticks * 0.6, (170, 188, 196))
    return rgb


def build_litter(rng, base, mottling, light_colour, dark_colour, light_count, dark_count, twig_count, twig_colour):
    rgb = base_with_variation(rng, base, mottling, (260, 120, 60))
    light_layer = scatter_flecks(rng, light_count, 1.5, 4.5, 0.55, 1.0)
    dark_layer = scatter_flecks(rng, dark_count, 1.5, 4.5, 0.55, 1.0)
    rgb = composite(rgb, dark_layer, dark_colour)
    rgb = composite(rgb, light_layer, light_colour)
    twigs = scatter_strokes(rng, twig_count, 12, 36, 0.0, 1.6, 2, 0.04)
    return composite(rgb, twigs * 0.8, twig_colour)


def build_forest_floor(rng):
    return build_litter(rng, (62, 61, 48), 0.10, (92, 86, 62), (38, 38, 30), 9000, 9000, 160, (34, 30, 23))


def build_dark_bank(rng):
    return build_litter(rng, (48, 52, 47), 0.08, (76, 80, 68), (26, 29, 27), 8000, 8000, 70, (28, 28, 24))


def build_sand(rng):
    rgb = base_with_variation(rng, (188, 184, 170), 0.045, (240, 110))
    grain_layer = np.zeros((SIZE, SIZE))
    grain_count = 90000
    grain_rows = rng.integers(0, SIZE, grain_count)
    grain_columns = rng.integers(0, SIZE, grain_count)
    grain_sizes = rng.integers(1, 3, grain_count)
    for offset in range(2):
        selected = grain_sizes > offset
        grain_layer[(grain_rows[selected] + offset) % SIZE, grain_columns[selected]] = 1.0
        grain_layer[grain_rows[selected], (grain_columns[selected] + offset) % SIZE] = 1.0
    rgb = composite(rgb, grain_layer * 0.65, (120, 118, 110))

    acceptance = cluster_acceptance(rng, 140, 0.2)
    for pebble_index in range(150):
        radius = rng.uniform(2.5, 7.0)
        extent = int(radius * 1.5) + 3
        offsets_y, offsets_x = np.mgrid[-extent:extent + 1, -extent:extent + 1].astype(np.float64)
        angle = rng.uniform(0.0, np.pi)
        axis_long = radius
        axis_short = radius * rng.uniform(0.7, 1.0)
        local_long = offsets_x * np.cos(angle) + offsets_y * np.sin(angle)
        local_short = -offsets_x * np.sin(angle) + offsets_y * np.cos(angle)
        distance = np.sqrt((local_long / axis_long) ** 2 + (local_short / axis_short) ** 2)
        inside = distance <= 1.0
        outline = inside & ((1.0 - distance) * axis_short < 1.6)
        shade = 1.0 + 0.12 * (-offsets_y + -offsets_x) / (2.0 * radius) + rng.uniform(-0.05, 0.05)
        colour = np.where(outline[..., None], np.array((60, 60, 62), dtype=np.float64)[None, None, :], np.array((150, 150, 148), dtype=np.float64)[None, None, :] * shade[..., None])
        centre_y, centre_x = clustered_position(rng, acceptance)
        region = wrapped_region(centre_y, centre_x, colour.shape[0], colour.shape[1])
        rgb[region] = np.where(inside[..., None], colour, rgb[region])
    return rgb


def build_shelf(rng):
    rgb = base_with_variation(rng, (168, 168, 164), 0.075, (180, 70))
    fine_field = unit_field(rng, 9)
    rgb = rgb * (1.0 + 0.03 * fine_field[..., None])
    striations = np.zeros((SIZE, SIZE))
    main_angle = np.radians(-15.0)
    for line_index in range(int(rng.integers(25, 41))):
        length = int(rng.integers(150, 701))
        points_y, points_x, angles = wandering_path(rng, rng.integers(0, SIZE), rng.integers(0, SIZE), length, main_angle + rng.normal(0.0, 0.05), 0, 0.012)
        draw_path(striations, points_y, points_x, 2, 1.0)
        if rng.random() < 0.45:
            fork_at = int(rng.integers(length // 4, length - 5))
            branch_y, branch_x, branch_angles = wandering_path(rng, points_y[fork_at], points_x[fork_at], int(rng.integers(60, 220)), angles[fork_at] + rng.choice([-1.0, 1.0]) * rng.uniform(0.15, 0.35), 0, 0.012)
            draw_path(striations, branch_y, branch_x, 2, 1.0)
    cracks = np.zeros((SIZE, SIZE))
    for crack_index in range(int(rng.integers(3, 6))):
        points_y, points_x, angles = wandering_path(rng, rng.integers(0, SIZE), rng.integers(0, SIZE), int(rng.integers(150, 401)), np.radians(rng.uniform(55.0, 100.0)), int(rng.integers(1, 3)), 0.02)
        draw_path(cracks, points_y, points_x, 1, 1.0)
    halo = np.clip(blur_wrapped(striations, 3.0) * 3.0, 0.0, 1.0)
    rgb = rgb * (1.0 - 0.14 * halo[..., None])
    rgb = composite(rgb, striations * 0.9, (80, 82, 86))
    return composite(rgb, cracks * 0.85, (70, 72, 76))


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
    ("Fill_Needles", build_needles, 17),
]


def main():
    os.makedirs(OUTPUT_FOLDER, exist_ok=True)
    os.makedirs(PREVIEW_FOLDER, exist_ok=True)
    for name, builder, seed in FILLS:
        rgb_255 = builder(np.random.default_rng(seed)) * np.asarray(FILL_GAIN[name], dtype=np.float64)
        pixels = np.round(np.clip(rgb_255, 0.0, 255.0)).astype(np.uint8)
        Image.fromarray(pixels, "RGB").save(os.path.join(OUTPUT_FOLDER, name + ".png"))
        Image.fromarray(np.tile(pixels, (2, 2, 1)), "RGB").save(os.path.join(PREVIEW_FOLDER, name + "_2x2.png"))
        lum = luminance(pixels.astype(np.float64) / 255.0)
        low, high = np.percentile(lum, [10, 90])
        mean_srgb = pixels.reshape(-1, 3).mean(axis=0)
        print("%s  mean sRGB (%.0f,%.0f,%.0f)  mean lum %.3f  spread p90-p10 %.3f" % (name, mean_srgb[0], mean_srgb[1], mean_srgb[2], lum.mean(), high - low))


if __name__ == "__main__":
    main()
