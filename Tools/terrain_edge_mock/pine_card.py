"""Dense drooping-clump pine placeholder cards (dusk forest, Edges2): 256x512 straight-alpha RGBA.

Palettes are measured (means over small boxes) from leaf pixels of pines in the Edges2 reference; nothing is copied.
Usage: python pine_card.py [preview_path]
"""
import math
import sys

import cv2
import numpy as np

CARD_WIDTH = 256
CARD_HEIGHT = 512
SUPERSAMPLE = 4
OUTPUT_DIRECTORY = r"C:\Users\spenc\Documents\GitHub\Stitch_Punk\Assets\PaintedGround\Textures\Recreations"
PREVIEW_PATH = sys.argv[1] if len(sys.argv) > 1 else None
INK_COLOR = (24, 22, 20)
TRUNK_COLOR = (62, 48, 38)
CENTER_X = 128.0
FOLIAGE_TOP_Y = 14.0
FOLIAGE_BOTTOM_Y = 452.0
WIDEST_FRACTION = 0.78  # silhouette is widest this far down the foliage (about 22 % above the bottom)
HALF_WIDTH_MAX = 78.0  # tree is about 0.62 of the card wide
TIER_COUNT = 8
FIRST_TIER_Y = 34.0
LAST_TIER_Y = 372.0
PALETTES = {
    "Pine_Khaki": {"light": (142, 134, 112), "mid": (90, 86, 70), "shadow": (30, 30, 24)},
    "Pine_BlueGrey": {"light": (112, 130, 144), "mid": (62, 76, 88), "shadow": (16, 22, 28)},
    "Pine_Snow": {"light": (70, 84, 100), "mid": (52, 64, 80), "shadow": (40, 52, 66),
                  "snow_lit": (205, 214, 232), "snow_edge": (150, 160, 185)},
}


def rgb_to_bgra(color, alpha=255):
    return (int(color[2]), int(color[1]), int(color[0]), alpha)


def blend(color_a, color_b, amount):
    return tuple(color_a[index] * (1 - amount) + color_b[index] * amount for index in range(3))


def depth_color(palette, depth):
    if depth < 0.5:
        return blend(palette["shadow"], palette["mid"], depth * 2)
    return blend(palette["mid"], palette["light"], (depth - 0.5) * 2)


def scaled(points):
    return np.round(np.array(points, dtype=np.float64) * SUPERSAMPLE).astype(np.int32)


def silhouette_half_width(y):
    fraction = (y - FOLIAGE_TOP_Y) / (FOLIAGE_BOTTOM_Y - FOLIAGE_TOP_Y)
    fraction = min(max(fraction, 0.0), 1.0)
    if fraction < WIDEST_FRACTION:
        return HALF_WIDTH_MAX * (fraction / WIDEST_FRACTION) ** 0.75
    softened = (fraction - WIDEST_FRACTION) / (1.0 - WIDEST_FRACTION)
    return HALF_WIDTH_MAX * (1.0 - 0.12 * softened ** 2)


def fill_polygon(canvas, points, color):
    cv2.fillPoly(canvas, [scaled(points)], rgb_to_bgra(color))


def draw_line(canvas, start, end, color, thickness):
    cv2.line(canvas, tuple(scaled([start])[0]), tuple(scaled([end])[0]), rgb_to_bgra(color),
             max(1, int(thickness * SUPERSAMPLE)), cv2.LINE_AA)


def clump_frame(root_x, root_y, length, side, root_angle):
    """Centerline, tangents and teardrop half widths of one drooping clump (angle is from straight down)."""
    sample_count = 40
    parameters = np.linspace(0.0, 1.0, sample_count)
    angles = root_angle * (1.0 - 0.6 * parameters)  # clumps curve toward hanging straight down
    step = length / (sample_count - 1)
    tangent_x = side * np.sin(angles)
    tangent_y = np.cos(angles)
    centre_x = root_x + np.concatenate([[0.0], np.cumsum(tangent_x[:-1] * step)])
    centre_y = root_y + np.concatenate([[0.0], np.cumsum(tangent_y[:-1] * step)])
    return parameters, centre_x, centre_y, tangent_x, tangent_y


def offset_edge(centre_x, centre_y, tangent_x, tangent_y, half_widths, sign):
    return np.stack([centre_x + sign * -tangent_y * half_widths, centre_y + sign * tangent_x * half_widths], axis=1)


def draw_clump(canvas, rng, palette, root_x, root_y, length, side, root_angle, snow_rng):
    parameters, centre_x, centre_y, tangent_x, tangent_y = clump_frame(root_x, root_y, length, side, root_angle)
    peak_half_width = length * rng.uniform(0.3, 0.36)
    teeth = 4
    sawtooth = ((parameters * teeth + rng.uniform(0, 1)) % 1.0) * 2.0 - 1.0
    body = np.minimum(1.0, 0.3 + parameters * 4.5) * (1.0 - parameters) ** 0.85
    half_widths = peak_half_width * body * (1.0 + 0.32 * sawtooth)
    left_edge = offset_edge(centre_x, centre_y, tangent_x, tangent_y, half_widths, 1.0)
    right_edge = offset_edge(centre_x, centre_y, tangent_x, tangent_y, half_widths, -1.0)
    # offset +1 points down-left for a rightward clump; the lit side is whichever edge faces up
    if abs(math.sin(root_angle)) < 0.15:
        lit_sign = 1.0 if rng.uniform() < 0.5 else -1.0
    else:
        lit_sign = -side
    lit_edge = offset_edge(centre_x, centre_y, tangent_x, tangent_y, half_widths, lit_sign)
    shade_edge = offset_edge(centre_x, centre_y, tangent_x, tangent_y, half_widths, -lit_sign)
    centre_line = np.stack([centre_x, centre_y], axis=1)
    fill_polygon(canvas, np.concatenate([left_edge, right_edge[::-1]]), blend(palette["shadow"], palette["mid"], 0.4))
    lit_strength = rng.uniform(0.45, 0.75)
    fill_polygon(canvas, np.concatenate([lit_edge[3:], centre_line[3:][::-1]]), depth_color(palette, lit_strength))
    draw_line_strip(canvas, centre_line[2:-3], blend(palette["shadow"], palette["mid"], 0.1), 1.3)
    for sample in range(3, 38, 2):
        for sign in (1.0, -1.0):
            is_lit = sign == lit_sign
            reach = half_widths[sample] * rng.uniform(1.0, 1.35) + 1.5
            start = (centre_x[sample], centre_y[sample])
            outward_x = -tangent_y[sample] * sign
            outward_y = tangent_x[sample] * sign
            end = (start[0] + outward_x * reach + tangent_x[sample] * 3.0, start[1] + outward_y * reach + tangent_y[sample] * 3.0)
            depth = rng.uniform(0.55, 0.95) if is_lit else rng.uniform(0.05, 0.4)
            draw_line(canvas, start, end, depth_color(palette, depth), 1.2)
    draw_line_strip(canvas, shade_edge[6:-2], INK_COLOR, 1.6)
    if "snow_lit" in palette:
        draw_snow_cap(canvas, palette, centre_x, centre_y, tangent_x, tangent_y, half_widths, lit_sign, snow_rng)


def draw_line_strip(canvas, points, color, thickness):
    cv2.polylines(canvas, [scaled(points)], False, rgb_to_bgra(color), max(1, int(thickness * SUPERSAMPLE)), cv2.LINE_AA)


def draw_snow_cap(canvas, palette, centre_x, centre_y, tangent_x, tangent_y, half_widths, lit_sign, snow_rng):
    cap_end = int(snow_rng.integers(18, 24))
    cap_indices = np.arange(2, cap_end)
    reach = np.maximum(half_widths, 1.0)
    for inset, color in ((1.0, palette["snow_edge"]), (0.8, palette["snow_lit"])):
        lit_side = offset_edge(centre_x, centre_y, tangent_x, tangent_y, reach * 1.05 * inset, lit_sign)[cap_indices]
        shade_side = offset_edge(centre_x, centre_y, tangent_x, tangent_y, reach * 0.55 * inset, -lit_sign)[cap_indices]
        crossing_steps = 14
        mix = np.linspace(0.0, 1.0, crossing_steps)
        scallop = np.abs(np.sin(mix * math.pi * 3.0)) * 3.2
        base_x = lit_side[-1, 0] * (1 - mix) + shade_side[-1, 0] * mix
        base_y = lit_side[-1, 1] * (1 - mix) + shade_side[-1, 1] * mix + scallop + (0.0 if inset == 1.0 else -2.0)
        lower_edge = np.stack([base_x, base_y], axis=1)
        fill_polygon(canvas, np.concatenate([lit_side, lower_edge, shade_side[::-1]]), color)
    for _ in range(5):
        mix = snow_rng.uniform(0.1, 0.9)
        index = cap_end - 1
        start_x = centre_x[index] + (-tangent_y[index]) * lit_sign * reach[index] * (1.0 - 2.0 * mix)
        start_y = centre_y[index] + 1.0 + abs(math.sin(mix * math.pi * 3.0)) * 3.0
        draw_line(canvas, (start_x, start_y), (start_x + tangent_x[index] * 5.0, start_y + 6.0), palette["mid"], 1.3)


def draw_trunk(canvas):
    top_y = 420.0
    bottom_y = 498.0
    points = [(CENTER_X - 9, top_y), (CENTER_X + 8, top_y), (CENTER_X + 10, 478), (CENTER_X + 20, bottom_y),
              (CENTER_X - 22, bottom_y), (CENTER_X - 11, 476)]
    polygon = scaled(points)
    cv2.fillPoly(canvas, [polygon], rgb_to_bgra(TRUNK_COLOR))
    cv2.line(canvas, tuple(scaled([(CENTER_X - 2, 440)])[0]), tuple(scaled([(CENTER_X - 3, 488)])[0]),
             rgb_to_bgra((42, 33, 27)), int(1.6 * SUPERSAMPLE), cv2.LINE_AA)
    cv2.polylines(canvas, [polygon], True, rgb_to_bgra(INK_COLOR), int(2.4 * SUPERSAMPLE), cv2.LINE_AA)


def draw_tip(canvas, palette):
    tip = [(CENTER_X - 7, 52), (CENTER_X - 2, 22), (CENTER_X + 1, 8), (CENTER_X + 4, 22), (CENTER_X + 8, 52)]
    cv2.fillPoly(canvas, [scaled(tip)], rgb_to_bgra(blend(palette["shadow"], palette["mid"], 0.7)))
    cv2.polylines(canvas, [scaled(tip)], True, rgb_to_bgra(INK_COLOR), int(2.0 * SUPERSAMPLE), cv2.LINE_AA)


def tier_root_heights(rng):
    weights = rng.uniform(0.75, 1.25, TIER_COUNT - 1)
    steps = weights / weights.sum() * (LAST_TIER_Y - FIRST_TIER_Y)
    return FIRST_TIER_Y + np.concatenate([[0.0], np.cumsum(steps)])


def draw_tier(canvas, rng, palette, tier_y, tier_progress, snow_rng):
    length_scale = 0.55 + 0.45 * tier_progress
    reach_at_tip = lambda length: silhouette_half_width(tier_y + length * 0.8)
    core_bottom_y = tier_y + 70.0 * (0.7 + 0.3 * tier_progress)
    core_top_half = silhouette_half_width(tier_y + 4.0) * 0.75
    core_bottom_half = silhouette_half_width(core_bottom_y) * 0.3
    # dark core so no background shows between the clump roots in the inner part of the tree
    fill_polygon(canvas, [(CENTER_X - core_top_half, tier_y + 4.0), (CENTER_X + core_top_half, tier_y + 4.0),
                          (CENTER_X + core_bottom_half, core_bottom_y), (CENTER_X - core_bottom_half, core_bottom_y)],
                 blend(palette["shadow"], palette["mid"], 0.25))
    clump_specs = []
    for side in (-1.0, 1.0):
        per_side = 3
        for slot in range(per_side):
            fraction = (slot + 1) / per_side
            length = rng.uniform(62.0, 92.0) * length_scale
            angle = rng.uniform(0.6, 1.1) * (0.6 if slot == 0 else 1.0)  # from straight down: 35-63 deg, i.e. 27-55 deg below horizontal
            tip_x = reach_at_tip(length) * (0.2 + 0.8 * fraction) * rng.uniform(0.92, 1.0)
            root_x = CENTER_X + side * (tip_x - length * math.sin(angle) * 0.7)
            clump_specs.append((abs(tip_x), root_x, tier_y + rng.uniform(-2.0, 4.0) + 5.0 * (1 - fraction), length, side, angle))
    for _ in range(int(rng.integers(1, 3))):
        side = rng.choice([-1.0, 1.0])
        length = rng.uniform(50.0, 70.0) * length_scale
        clump_specs.append((0.0, CENTER_X + side * rng.uniform(0.0, 8.0), tier_y + rng.uniform(0.0, 6.0), length, side, rng.uniform(0.05, 0.25)))
    for _, root_x, root_y, length, side, angle in sorted(clump_specs, key=lambda spec: -spec[0]):
        draw_clump(canvas, rng, palette, root_x, root_y, length, side, angle, snow_rng)


def render_pine(palette, seed):
    rng = np.random.default_rng(seed)
    snow_rng = np.random.default_rng(seed + 1)
    canvas = np.zeros((CARD_HEIGHT * SUPERSAMPLE, CARD_WIDTH * SUPERSAMPLE, 4), dtype=np.uint8)
    draw_trunk(canvas)
    draw_tip(canvas, palette)
    tier_heights = tier_root_heights(rng)
    for tier in reversed(range(TIER_COUNT)):  # upper tiers droop over the ones below
        draw_tier(canvas, rng, palette, tier_heights[tier], tier / (TIER_COUNT - 1), snow_rng)
    return downsample(canvas)


def downsample(canvas):
    alpha = canvas[:, :, 3:4].astype(np.float32) / 255.0
    premultiplied = np.concatenate([canvas[:, :, :3].astype(np.float32) * alpha, alpha * 255.0], axis=2)
    small = cv2.resize(premultiplied, (CARD_WIDTH, CARD_HEIGHT), interpolation=cv2.INTER_AREA)
    small_alpha = small[:, :, 3:4] / 255.0
    color = np.where(small_alpha > 1e-4, small[:, :, :3] / np.maximum(small_alpha, 1e-4), 0.0)
    return np.clip(np.concatenate([color, small[:, :, 3:4]], axis=2), 0, 255).astype(np.uint8)


def report(name, image_bgra):
    opaque = image_bgra[:, :, 3] >= 128
    rows = np.where(opaque.any(axis=1))[0]
    columns = np.where(opaque.any(axis=0))[0]
    width = columns[-1] - columns[0] + 1
    height = rows[-1] - rows[0] + 1
    hull = cv2.convexHull(cv2.findNonZero(opaque.astype(np.uint8)))
    hull_mask = np.zeros(opaque.shape, dtype=np.uint8)
    cv2.fillConvexPoly(hull_mask, hull, 1)
    coverage = (opaque & (hull_mask > 0)).sum() / max(1, hull_mask.sum())
    print(f"{name}: hull coverage {coverage:.3f}")
    print(f"{name}: bbox {width}x{height} width/height {width / height:.3f} width/card {width / CARD_WIDTH:.2f}")


def main():
    previews = []
    for name, palette in PALETTES.items():
        image = render_pine(palette, 11)
        cv2.imwrite(f"{OUTPUT_DIRECTORY}\\{name}.png", image)
        report(name, image)
        previews.append(image)
    if PREVIEW_PATH:
        background = np.zeros((CARD_HEIGHT, CARD_WIDTH * len(previews), 3), dtype=np.float32)
        background[:] = (35, 48, 45)  # BGR of olive (45,48,35)
        for index, image in enumerate(previews):
            alpha = image[:, :, 3:4].astype(np.float32) / 255.0
            region = background[:, index * CARD_WIDTH:(index + 1) * CARD_WIDTH]
            region[:] = region * (1 - alpha) + image[:, :, :3] * alpha
        cv2.imwrite(PREVIEW_PATH, background.astype(np.uint8))


if __name__ == "__main__":
    main()
