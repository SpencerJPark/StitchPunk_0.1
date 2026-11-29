"""Drooping leaf-hand pine placeholder cards (dusk forest, Edges2): 256x512 straight-alpha RGBA.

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
INK_COLOR = (18, 14, 12)
OUTLINE_THICKNESS = 2.0
TRUNK_COLOR = (62, 48, 38)
CENTER_X = 128.0
FOLIAGE_TOP_Y = 14.0
FOLIAGE_BOTTOM_Y = 470.0
WIDEST_FRACTION = 0.85  # silhouette is widest this far down the foliage (about 22 % above the bottom)
DARK_LUMINANCE_LIMIT = 45.0
CORE_INSET = 0.86  # dark core silhouette is this fraction of the outline half width
FIRST_TIER_Y = 36.0
LAST_TIER_Y = 392.0
SHADOW_DROP = 10.0  # px a hand's shadow falls below it
SHADOW_BLUR = 5.0  # gaussian sigma in card px
SHADOW_STRENGTH = 0.45
PALETTES = {
    "Pine_Khaki": {"light": (211, 186, 138), "mid": (150, 138, 106), "shadow": (74, 66, 54), "deep": (30, 28, 24)},
    "Pine_BlueGrey": {"light": (150, 160, 158), "mid": (92, 104, 106), "shadow": (30, 40, 48), "deep": (9, 13, 20)},
    "Pine_Snow": {"light": (70, 84, 100), "mid": (52, 64, 80), "shadow": (40, 52, 66), "deep": (20, 26, 38),
                  "snow_lit": (225, 232, 245), "snow_edge": (150, 165, 200)},
}
PINECONE_COLOR = (34, 22, 14)
VARIANT_SUFFIXES = ("A", "B", "C", "D")
# per-variant silhouette parameters; D renders its own seed then mirrors horizontally
VARIANTS = {
    "A": {"seed": 11, "half_width_max": 84.0, "tier_count": 10, "top_offset": -8.0, "hand_skip": 0.42, "pinecones": 6, "mirror": False, "outline_thickness": 1.0, "shadow_strength": 0.28},
    "B": {"seed": 29, "half_width_max": 72.0, "tier_count": 9, "top_offset": 9.0, "hand_skip": 0.40, "pinecones": 0, "mirror": False, "outline_thickness": 1.0, "shadow_strength": 0.28},
    "C": {"seed": 47, "half_width_max": 90.0, "tier_count": 11, "top_offset": 3.0, "hand_skip": 0.40, "pinecones": 5, "mirror": False, "outline_thickness": 1.0, "shadow_strength": 0.28},
    "D": {"seed": 83, "half_width_max": 78.0, "tier_count": 8, "top_offset": -10.0, "hand_skip": 0.34, "pinecones": 7, "mirror": True, "outline_thickness": 1.0, "shadow_strength": 0.28},
}
SNOW_VARIANT = {"seed": 11, "half_width_max": 88.0, "tier_count": 10, "top_offset": 0.0, "hand_skip": 0.0,
                "pinecones": 0, "mirror": False, "outline_thickness": 2.0, "shadow_strength": 0.45}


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


def centre_x_at(variant, y):
    fraction = min(max((y - FOLIAGE_TOP_Y) / (FOLIAGE_BOTTOM_Y - FOLIAGE_TOP_Y), 0.0), 1.0)
    return CENTER_X + variant["top_offset"] * (1.0 - fraction)


def silhouette_half_width(variant, y):
    fraction = (y - FOLIAGE_TOP_Y) / (FOLIAGE_BOTTOM_Y - FOLIAGE_TOP_Y)
    fraction = min(max(fraction, 0.0), 1.0)
    if fraction < WIDEST_FRACTION:
        return variant["half_width_max"] * (fraction / WIDEST_FRACTION) ** 0.85
    softened = (fraction - WIDEST_FRACTION) / (1.0 - WIDEST_FRACTION)
    return variant["half_width_max"] * (1.0 - 0.12 * softened ** 2)


def fill_polygon(canvas, points, color):
    cv2.fillPoly(canvas, [scaled(points)], rgb_to_bgra(color))


def draw_line(canvas, start, end, color, thickness):
    cv2.line(canvas, tuple(scaled([start])[0]), tuple(scaled([end])[0]), rgb_to_bgra(color),
             max(1, int(thickness * SUPERSAMPLE)), cv2.LINE_AA)



def offset_edge(centre_x, centre_y, tangent_x, tangent_y, half_widths, sign):
    return np.stack([centre_x + sign * -tangent_y * half_widths, centre_y + sign * tangent_x * half_widths], axis=1)


def lobe_half_widths(parameters, peak_half_width):
    # sin ramp at the root, circular cap at the tip so the end is always round
    rise = np.sin(np.minimum(1.0, parameters / 0.4) * math.pi / 2.0)
    cap = np.sqrt(np.clip(1.0 - ((parameters - 0.4) / 0.6) ** 2, 0.0, 1.0))
    return peak_half_width * np.where(parameters < 0.4, rise, cap)


def drop_clump_shadow(canvas, palette, lobes, shadow_strength):
    shift = int(SHADOW_DROP * SUPERSAMPLE)
    all_points = np.concatenate([scaled(lobe[7]) for lobe in lobes])
    margin = int(SHADOW_BLUR * SUPERSAMPLE * 4)
    left = max(0, int(all_points[:, 0].min()) - margin)
    right = min(canvas.shape[1], int(all_points[:, 0].max()) + margin)
    top = max(0, int(all_points[:, 1].min()) - margin)
    bottom = min(canvas.shape[0], int(all_points[:, 1].max()) + shift + margin)
    mask = np.zeros((bottom - top, right - left), dtype=np.float32)
    for lobe in lobes:
        cv2.fillPoly(mask, [scaled(lobe[7]) + np.array([-left, shift - top], dtype=np.int32)], 1.0)
    blurred = cv2.GaussianBlur(mask, (0, 0), SHADOW_BLUR * SUPERSAMPLE)
    region = canvas[top:bottom, left:right]
    weight = (blurred * shadow_strength * (region[:, :, 3] > 0))[:, :, None]
    shadow_bgr = np.array(rgb_to_bgra(palette["shadow"])[:3], dtype=np.float32)
    region[:, :, :3] = (region[:, :, :3] * (1.0 - weight) + shadow_bgr * weight).astype(np.uint8)



def draw_snow_dab(canvas, palette, centre, radius_x, radius_y):
    center_pixels = tuple(int(value) for value in scaled([centre])[0])
    axes_pixels = (max(1, int(radius_x * SUPERSAMPLE)), max(1, int(radius_y * SUPERSAMPLE)))
    cv2.ellipse(canvas, center_pixels, axes_pixels, 0, 0, 360, rgb_to_bgra(palette["snow_edge"]), -1, cv2.LINE_AA)
    lifted_centre = (center_pixels[0], center_pixels[1] - int(radius_y * 0.38 * SUPERSAMPLE))
    lit_axes = (max(1, int(axes_pixels[0] * 0.9)), max(1, int(axes_pixels[1] * 0.7)))
    cv2.ellipse(canvas, lifted_centre, lit_axes, 0, 0, 360, rgb_to_bgra(palette["snow_lit"]), -1, cv2.LINE_AA)


def draw_snow_cap(canvas, palette, centre_x, centre_y, tangent_x, tangent_y, half_widths, lit_sign, snow_rng):
    if snow_rng.uniform() > 0.62:  # snow gathers in clumps, not on every frond
        return
    for _ in range(int(snow_rng.integers(2, 4))):
        index = int(snow_rng.integers(4, 22))
        inset = snow_rng.uniform(0.3, 0.55)
        dab_x = centre_x[index] + -tangent_y[index] * lit_sign * half_widths[index] * inset
        dab_y = centre_y[index] + tangent_x[index] * lit_sign * half_widths[index] * inset
        radius_x = max(3.0, half_widths[index] * snow_rng.uniform(0.55, 0.85))
        draw_snow_dab(canvas, palette, (dab_x, dab_y), radius_x, radius_x * snow_rng.uniform(0.6, 0.85))


def draw_line_strip(canvas, points, color, thickness):
    cv2.polylines(canvas, [scaled(points)], False, rgb_to_bgra(color), max(1, int(thickness * SUPERSAMPLE)), cv2.LINE_AA)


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


def draw_dark_core(canvas, palette, variant):
    sample_ys = np.linspace(FOLIAGE_TOP_Y + 4.0, FOLIAGE_BOTTOM_Y - 14.0, 60)
    left = [(centre_x_at(variant, y) - silhouette_half_width(variant, y) * CORE_INSET, y) for y in sample_ys]
    right = [(centre_x_at(variant, y) + silhouette_half_width(variant, y) * CORE_INSET, y) for y in sample_ys]
    fill_polygon(canvas, left + right[::-1], palette["deep"])


def draw_pinecones(canvas, rng, variant):
    for _ in range(variant["pinecones"]):
        y = rng.uniform(110.0, 400.0)
        x = centre_x_at(variant, y) + rng.uniform(-0.55, 0.55) * silhouette_half_width(variant, y)
        cv2.ellipse(canvas, tuple(int(value) for value in scaled([(x, y)])[0]),
                    (int(3.2 * SUPERSAMPLE), int(4.8 * SUPERSAMPLE)), float(rng.uniform(-25, 25)), 0, 360,
                    rgb_to_bgra(PINECONE_COLOR), -1, cv2.LINE_AA)


def draw_tip(canvas, palette, tip_x):
    tip = [(tip_x - 7, 52), (tip_x - 2, 22), (tip_x + 1, 8), (tip_x + 4, 22), (tip_x + 8, 52)]
    cv2.fillPoly(canvas, [scaled(tip)], rgb_to_bgra(palette["mid"]))
    cv2.polylines(canvas, [scaled(tip)], True, rgb_to_bgra(INK_COLOR), int(2.0 * SUPERSAMPLE), cv2.LINE_AA)


def tier_root_heights(rng, variant):
    weights = rng.uniform(0.75, 1.25, variant["tier_count"] - 1)
    steps = weights / weights.sum() * (LAST_TIER_Y - FIRST_TIER_Y)
    return FIRST_TIER_Y + np.concatenate([[0.0], np.cumsum(steps)])



NARROW_LEAF_FACTOR = 0.72
LIT_FRACTION_OF_WIDTH = 0.42  # lit colour covers only this outer share of the leaf width
LIT_LENGTH_END_INDEX = 30  # lit strip stops short of the tip so the tip stays mid
STEM_SHADOW_END_INDEX = 14  # underside near the stem is drawn in shadow
LEAF_LENGTH_RANGE = (44.0, 60.5)
LEAF_HALF_WIDTH_RANGE = (7.2, 8.8)
SIDE_LEAF_ANGLE_LIMITS = (0.26, 0.96)  # radians from straight down: 15-55 degrees
FRONT_LEAF_ANGLE_LIMITS = (-0.75, 0.75)


def leaf_frame(root_x, root_y, length, side, root_angle):
    """Centerline and tangents of one hanging leaf; the angle (from straight down) grows slightly so the tip curls outward."""
    sample_count = 40
    parameters = np.linspace(0.0, 1.0, sample_count)
    angles = root_angle * (1.0 + 0.22 * parameters)
    step = length / (sample_count - 1)
    tangent_x = side * np.sin(angles)
    tangent_y = np.cos(angles)
    centre_x = root_x + np.concatenate([[0.0], np.cumsum(tangent_x[:-1] * step)])
    centre_y = root_y + np.concatenate([[0.0], np.cumsum(tangent_y[:-1] * step)])
    return parameters, centre_x, centre_y, tangent_x, tangent_y


def build_leaves(rng, root_x, root_y, length_scale, side, hand_angle, angle_limits, shaded=False):
    leaf_count = int(rng.integers(3, 5)) if shaded else int(rng.integers(4, 6))
    leaves = []
    for index in range(leaf_count):
        offset = index - (leaf_count - 1) / 2.0
        angle = float(np.clip(hand_angle + offset * rng.uniform(0.2, 0.28), angle_limits[0], angle_limits[1]))
        length = rng.uniform(*LEAF_LENGTH_RANGE) * length_scale
        peak_half_width = rng.uniform(*LEAF_HALF_WIDTH_RANGE) * math.sqrt(length_scale) * (NARROW_LEAF_FACTOR if shaded else 1.0)
        parameters, centre_x, centre_y, tangent_x, tangent_y = leaf_frame(root_x, root_y, length, side, angle)
        half_widths = lobe_half_widths(parameters, peak_half_width)
        outline = np.concatenate([offset_edge(centre_x, centre_y, tangent_x, tangent_y, half_widths, 1.0),
                                  offset_edge(centre_x, centre_y, tangent_x, tangent_y, half_widths, -1.0)[::-1]])
        leaves.append((angle, parameters, centre_x, centre_y, tangent_x, tangent_y, half_widths, outline))
    leaves.sort(key=lambda leaf: -abs(leaf[0]))  # most horizontal first so the hanging leaves overlap them
    return leaves


def draw_shaded_leaf(canvas, rng, palette, leaf, outline_thickness, exposure):
    _, _, centre_x, centre_y, tangent_x, tangent_y, half_widths, outline = leaf
    centre_line = np.stack([centre_x, centre_y], axis=1)
    lit_sign = -(1.0 if tangent_x[20] >= 0.0 else -1.0)
    body_color = blend(palette["shadow"], palette["mid"], exposure)
    fill_polygon(canvas, outline, body_color)
    lit_edge = offset_edge(centre_x, centre_y, tangent_x, tangent_y, half_widths, lit_sign)
    lit_inner = offset_edge(centre_x, centre_y, tangent_x, tangent_y, half_widths * (1.0 - 2.0 * LIT_FRACTION_OF_WIDTH), lit_sign)
    if exposure > 0.25:
        lit_color = blend(blend(palette["mid"], palette["light"], 0.6), palette["light"], rng.uniform(0.3, 1.0)) if exposure > 0.6             else blend(palette["mid"], palette["light"], 0.5)
        fill_polygon(canvas, np.concatenate([lit_edge[STEM_SHADOW_END_INDEX:LIT_LENGTH_END_INDEX],
                                             lit_inner[STEM_SHADOW_END_INDEX:LIT_LENGTH_END_INDEX][::-1]]), lit_color)
    stem_edge = offset_edge(centre_x, centre_y, tangent_x, tangent_y, half_widths, -lit_sign)
    fill_polygon(canvas, np.concatenate([stem_edge[1:STEM_SHADOW_END_INDEX], centre_line[1:STEM_SHADOW_END_INDEX][::-1]]),
                 blend(palette["shadow"], palette["deep"], 0.45))
    draw_line_strip(canvas, centre_line[3:34], blend(palette["shadow"], palette["deep"], 0.6), 1.2)
    cv2.polylines(canvas, [scaled(outline)], True, rgb_to_bgra(INK_COLOR), int(outline_thickness * rng.uniform(0.8, 1.2) * SUPERSAMPLE), cv2.LINE_AA)


def draw_leaf(canvas, rng, palette, leaf, snow_rng, outline_thickness):
    _, _, centre_x, centre_y, tangent_x, tangent_y, half_widths, outline = leaf
    centre_line = np.stack([centre_x, centre_y], axis=1)
    outward_sign = 1.0 if tangent_x[20] >= 0.0 else -1.0
    lit_sign = -outward_sign  # offset +1 points down-left for a rightward leaf, so the lit outer/upper edge is the opposite
    fill_polygon(canvas, outline, palette["mid"])
    lit_edge = offset_edge(centre_x, centre_y, tangent_x, tangent_y, half_widths, lit_sign)
    fill_polygon(canvas, np.concatenate([lit_edge[1:38], centre_line[1:38][::-1]]),
                 blend(palette["light"], palette["mid"], rng.uniform(0.0, 0.18)))
    if "snow_lit" in palette:
        draw_snow_cap(canvas, palette, centre_x, centre_y, tangent_x, tangent_y, half_widths, lit_sign, snow_rng)
    draw_line_strip(canvas, centre_line[3:34], blend(palette["shadow"], palette["deep"], 0.5), 1.4)
    ink_thickness = int(outline_thickness * rng.uniform(0.8, 1.2) * SUPERSAMPLE)
    cv2.polylines(canvas, [scaled(outline)], True, rgb_to_bgra(INK_COLOR), ink_thickness, cv2.LINE_AA)


def draw_hand(canvas, rng, palette, snow_rng, variant, stem_start, root_x, root_y, length_scale, side, hand_angle, angle_limits, exposure=1.0):
    shaded = variant["hand_skip"] > 0.0
    leaves = build_leaves(rng, root_x, root_y, length_scale, side, hand_angle, angle_limits, shaded)
    drop_clump_shadow(canvas, palette, leaves, variant['shadow_strength'])
    if abs(root_x - stem_start[0]) > 4.0:
        draw_line(canvas, stem_start, (root_x, root_y), INK_COLOR, 7.0)
        draw_line(canvas, stem_start, (root_x, root_y), blend(palette["shadow"], palette["mid"], 0.3) if variant["hand_skip"] <= 0.0 else palette["shadow"], 4.0)
    for leaf in leaves:
        if shaded:
            draw_shaded_leaf(canvas, rng, palette, leaf, variant['outline_thickness'], exposure)
        else:
            draw_leaf(canvas, rng, palette, leaf, snow_rng, variant['outline_thickness'])


FRONT_EXPOSURE = 0.55


def EXPOSURE_BY_FRACTION(fraction):
    return 0.32 + 0.68 * fraction ** 1.2  # hands near the trunk sit in shadow, outer hands catch light


def draw_tier(canvas, rng, palette, tier_y, tier_progress, snow_rng, variant):
    base_scale = 0.9 + 0.1 * tier_progress
    reach = silhouette_half_width(variant, tier_y + 50.0)
    centre_x = centre_x_at(variant, tier_y + 25.0)
    hand_skip = variant["hand_skip"]
    # backing wedge so no background shows between hands inside the cone
    fill_polygon(canvas, [(centre_x - reach * 0.12, tier_y), (centre_x + reach * 0.12, tier_y),
                          (centre_x + reach * 0.8, tier_y + 50.0), (centre_x - reach * 0.8, tier_y + 50.0)],
                 blend(palette["deep"], palette["shadow"], 0.7) if hand_skip > 0.0 else blend(palette["shadow"], palette["mid"], 0.55))
    hand_count = 4 if reach > 80.0 else (3 if reach > 45.0 else 2)
    specs = []
    for side in (-1.0, 1.0):
        for slot in range(hand_count):
            fraction = (slot + 1) / hand_count
            hand_angle = rng.uniform(0.4, 0.85)
            skipped = hand_skip > 0.0 and rng.uniform() < hand_skip and slot < hand_count - 1  # outermost hand stays
            hand_scale = base_scale * rng.uniform(0.8, 1.2)
            offset = max(5.0, reach * fraction - math.sin(hand_angle) * 47.0 * hand_scale * 0.85)
            root_y = tier_y + 6.0 + 22.0 * fraction + rng.uniform(-3.0, 4.0)
            if not skipped:
                specs.append((fraction, centre_x + side * offset, root_y, side, hand_angle, hand_scale, SIDE_LEAF_ANGLE_LIMITS, EXPOSURE_BY_FRACTION(fraction)))
    front_count = int(rng.integers(3, 5))
    for slot in range(front_count):
        spread = (slot - (front_count - 1) / 2.0) / max(1.0, front_count / 2.0)
        root_x = centre_x + spread * reach * 0.45 + rng.uniform(-6.0, 6.0)
        if hand_skip > 0.0 and rng.uniform() < hand_skip:
            continue
        root_y = tier_y + 4.0 + 26.0 * ((slot * 0.618) % 1.0) + rng.uniform(0.0, 6.0)
        specs.append((0.0, root_x, root_y, 1.0 if spread >= 0 else -1.0, rng.uniform(-0.4, 0.4),
                      base_scale * rng.uniform(0.8, 1.2), FRONT_LEAF_ANGLE_LIMITS, FRONT_EXPOSURE))
    for fraction, root_x, root_y, side, hand_angle, hand_scale, limits, exposure in sorted(specs, key=lambda spec: spec[2]):
        draw_hand(canvas, rng, palette, snow_rng, variant, (centre_x + side * 2.0, tier_y), root_x, root_y, hand_scale, side,
                  hand_angle, limits, exposure)


def render_pine(palette, variant):
    seed = variant["seed"]
    rng = np.random.default_rng(seed)
    snow_rng = np.random.default_rng(seed + 1)
    canvas = np.zeros((CARD_HEIGHT * SUPERSAMPLE, CARD_WIDTH * SUPERSAMPLE, 4), dtype=np.uint8)
    draw_trunk(canvas)
    if variant["hand_skip"] > 0.0:
        draw_dark_core(canvas, palette, variant)
    draw_tip(canvas, palette, centre_x_at(variant, 30.0))
    tier_heights = tier_root_heights(rng, variant)
    tier_count = variant["tier_count"]
    for tier in reversed(range(tier_count)):  # upper tiers droop over the ones below
        draw_tier(canvas, rng, palette, tier_heights[tier], tier / (tier_count - 1), snow_rng, variant)
    draw_pinecones(canvas, rng, variant)
    image = downsample(canvas)
    return image[:, ::-1].copy() if variant["mirror"] else image


def downsample(canvas):
    alpha = canvas[:, :, 3:4].astype(np.float32) / 255.0
    premultiplied = np.concatenate([canvas[:, :, :3].astype(np.float32) * alpha, alpha * 255.0], axis=2)
    small = cv2.resize(premultiplied, (CARD_WIDTH, CARD_HEIGHT), interpolation=cv2.INTER_AREA)
    small_alpha = small[:, :, 3:4] / 255.0
    color = np.where(small_alpha > 1e-4, small[:, :, :3] / np.maximum(small_alpha, 1e-4), 0.0)
    binary_alpha = np.where(small[:, :, 3:4] >= 128.0, 255.0, 0.0)
    return np.clip(np.concatenate([color, binary_alpha], axis=2), 0, 255).astype(np.uint8)


def report(name, image_bgra, palette):
    opaque = image_bgra[:, :, 3] >= 128
    rgb = image_bgra[:, :, :3][opaque][:, ::-1].astype(np.float32)
    luminance = rgb @ np.array([0.2126, 0.7152, 0.0722], dtype=np.float32)
    percentile_rgb = {level: tuple(int(round(value)) for value in np.percentile(rgb, level, axis=0)) for level in (50, 90, 98)}
    dark_percent = 100.0 * (luminance < DARK_LUMINANCE_LIMIT).mean()
    print(f"{name}: p50 {percentile_rgb[50]} p90 {percentile_rgb[90]} p98 {percentile_rgb[98]} "
          f"lum p50 {np.percentile(luminance, 50):.0f} dark(<45) {dark_percent:.1f}% opaque {opaque.sum()}")


def main():
    previews = []
    for color_name in ("Pine_Khaki", "Pine_BlueGrey"):
        palette = PALETTES[color_name]
        for suffix in VARIANT_SUFFIXES:
            image = render_pine(palette, VARIANTS[suffix])
            cv2.imwrite(f"{OUTPUT_DIRECTORY}\\{color_name}_{suffix}.png", image)
            if suffix == "A":
                cv2.imwrite(f"{OUTPUT_DIRECTORY}\\{color_name}.png", image)
            report(f"{color_name}_{suffix}", image, palette)
            previews.append(image)
    cv2.imwrite(f"{OUTPUT_DIRECTORY}\\Pine_Snow.png", render_pine(PALETTES["Pine_Snow"], SNOW_VARIANT))
    if PREVIEW_PATH:
        columns = 4
        rows = (len(previews) + columns - 1) // columns
        background = np.zeros((CARD_HEIGHT * rows, CARD_WIDTH * columns, 3), dtype=np.float32)
        background[:] = (35, 48, 45)  # BGR of olive (45,48,35)
        for index, image in enumerate(previews):
            alpha = image[:, :, 3:4].astype(np.float32) / 255.0
            top = (index // columns) * CARD_HEIGHT
            left = (index % columns) * CARD_WIDTH
            region = background[top:top + CARD_HEIGHT, left:left + CARD_WIDTH]
            region[:] = region * (1 - alpha) + image[:, :, :3] * alpha
        cv2.imwrite(PREVIEW_PATH, background.astype(np.uint8))
        small_height = 125 * rows  # in-game apparent height, to judge the silhouette at play scale
        small_width = int(background.shape[1] * small_height / background.shape[0])
        cv2.imwrite(PREVIEW_PATH.replace(".png", "_125.png"),
                    cv2.resize(background.astype(np.uint8), (small_width, small_height), interpolation=cv2.INTER_AREA))


if __name__ == "__main__":
    main()
