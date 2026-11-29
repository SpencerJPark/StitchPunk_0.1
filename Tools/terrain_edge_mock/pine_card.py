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
HALF_WIDTH_MAX = 88.0  # bottom tier about 0.82 of the card wide
TIER_COUNT = 10
FIRST_TIER_Y = 36.0
LAST_TIER_Y = 392.0
SHADOW_DROP = 10.0  # px a hand's shadow falls below it
SHADOW_BLUR = 5.0  # gaussian sigma in card px
SHADOW_STRENGTH = 0.45
PALETTES = {
    "Pine_Khaki": {"light": (236, 212, 154), "mid": (150, 128, 88), "shadow": (52, 36, 22), "deep": (28, 18, 10)},
    "Pine_BlueGrey": {"light": (158, 170, 170), "mid": (108, 121, 124), "shadow": (26, 34, 52), "deep": (14, 18, 30)},
    "Pine_Snow": {"light": (70, 84, 100), "mid": (52, 64, 80), "shadow": (40, 52, 66), "deep": (20, 26, 38),
                  "snow_lit": (225, 232, 245), "snow_edge": (150, 165, 200)},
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
        return HALF_WIDTH_MAX * (fraction / WIDEST_FRACTION) ** 0.85
    softened = (fraction - WIDEST_FRACTION) / (1.0 - WIDEST_FRACTION)
    return HALF_WIDTH_MAX * (1.0 - 0.12 * softened ** 2)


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


def drop_clump_shadow(canvas, palette, lobes):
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
    weight = (blurred * SHADOW_STRENGTH * (region[:, :, 3] > 0))[:, :, None]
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


def draw_tip(canvas, palette):
    tip = [(CENTER_X - 7, 52), (CENTER_X - 2, 22), (CENTER_X + 1, 8), (CENTER_X + 4, 22), (CENTER_X + 8, 52)]
    cv2.fillPoly(canvas, [scaled(tip)], rgb_to_bgra(palette["mid"]))
    cv2.polylines(canvas, [scaled(tip)], True, rgb_to_bgra(INK_COLOR), int(2.0 * SUPERSAMPLE), cv2.LINE_AA)


def tier_root_heights(rng):
    weights = rng.uniform(0.75, 1.25, TIER_COUNT - 1)
    steps = weights / weights.sum() * (LAST_TIER_Y - FIRST_TIER_Y)
    return FIRST_TIER_Y + np.concatenate([[0.0], np.cumsum(steps)])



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


def build_leaves(rng, root_x, root_y, length_scale, side, hand_angle, angle_limits):
    leaf_count = int(rng.integers(4, 6))
    leaves = []
    for index in range(leaf_count):
        offset = index - (leaf_count - 1) / 2.0
        angle = float(np.clip(hand_angle + offset * rng.uniform(0.2, 0.28), angle_limits[0], angle_limits[1]))
        length = rng.uniform(*LEAF_LENGTH_RANGE) * length_scale
        peak_half_width = rng.uniform(*LEAF_HALF_WIDTH_RANGE) * math.sqrt(length_scale)
        parameters, centre_x, centre_y, tangent_x, tangent_y = leaf_frame(root_x, root_y, length, side, angle)
        half_widths = lobe_half_widths(parameters, peak_half_width)
        outline = np.concatenate([offset_edge(centre_x, centre_y, tangent_x, tangent_y, half_widths, 1.0),
                                  offset_edge(centre_x, centre_y, tangent_x, tangent_y, half_widths, -1.0)[::-1]])
        leaves.append((angle, parameters, centre_x, centre_y, tangent_x, tangent_y, half_widths, outline))
    leaves.sort(key=lambda leaf: -abs(leaf[0]))  # most horizontal first so the hanging leaves overlap them
    return leaves


def draw_leaf(canvas, rng, palette, leaf, snow_rng):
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
    ink_thickness = int(OUTLINE_THICKNESS * rng.uniform(0.8, 1.2) * SUPERSAMPLE)
    cv2.polylines(canvas, [scaled(outline)], True, rgb_to_bgra(INK_COLOR), ink_thickness, cv2.LINE_AA)


def draw_hand(canvas, rng, palette, snow_rng, stem_start, root_x, root_y, length_scale, side, hand_angle, angle_limits):
    leaves = build_leaves(rng, root_x, root_y, length_scale, side, hand_angle, angle_limits)
    drop_clump_shadow(canvas, palette, leaves)
    if abs(root_x - stem_start[0]) > 4.0:
        draw_line(canvas, stem_start, (root_x, root_y), INK_COLOR, 7.0)
        draw_line(canvas, stem_start, (root_x, root_y), blend(palette["shadow"], palette["mid"], 0.3), 4.0)
    for leaf in leaves:
        draw_leaf(canvas, rng, palette, leaf, snow_rng)


def draw_tier(canvas, rng, palette, tier_y, tier_progress, snow_rng):
    base_scale = 0.9 + 0.1 * tier_progress
    reach = silhouette_half_width(tier_y + 50.0)
    # backing wedge so no background shows between hands inside the cone
    fill_polygon(canvas, [(CENTER_X - reach * 0.12, tier_y), (CENTER_X + reach * 0.12, tier_y),
                          (CENTER_X + reach * 0.8, tier_y + 50.0), (CENTER_X - reach * 0.8, tier_y + 50.0)],
                 blend(palette["shadow"], palette["mid"], 0.55))
    hand_count = 4 if reach > 80.0 else (3 if reach > 45.0 else 2)
    specs = []
    for side in (-1.0, 1.0):
        for slot in range(hand_count):
            fraction = (slot + 1) / hand_count
            hand_angle = rng.uniform(0.4, 0.85)
            hand_scale = base_scale * rng.uniform(0.8, 1.2)
            offset = max(5.0, reach * fraction - math.sin(hand_angle) * 47.0 * hand_scale * 0.85)
            root_y = tier_y + 6.0 + 22.0 * fraction + rng.uniform(-3.0, 4.0)
            specs.append((fraction, CENTER_X + side * offset, root_y, side, hand_angle, hand_scale, SIDE_LEAF_ANGLE_LIMITS))
    front_count = int(rng.integers(3, 5))
    for slot in range(front_count):
        spread = (slot - (front_count - 1) / 2.0) / max(1.0, front_count / 2.0)
        root_x = CENTER_X + spread * reach * 0.45 + rng.uniform(-6.0, 6.0)
        root_y = tier_y + 4.0 + 26.0 * ((slot * 0.618) % 1.0) + rng.uniform(0.0, 6.0)
        specs.append((0.0, root_x, root_y, 1.0 if spread >= 0 else -1.0, rng.uniform(-0.4, 0.4),
                      base_scale * rng.uniform(0.8, 1.2), FRONT_LEAF_ANGLE_LIMITS))
    for fraction, root_x, root_y, side, hand_angle, hand_scale, limits in sorted(specs, key=lambda spec: spec[2]):
        draw_hand(canvas, rng, palette, snow_rng, (CENTER_X + side * 2.0, tier_y), root_x, root_y, hand_scale, side,
                  hand_angle, limits)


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
    binary_alpha = np.where(small[:, :, 3:4] >= 128.0, 255.0, 0.0)
    return np.clip(np.concatenate([color, binary_alpha], axis=2), 0, 255).astype(np.uint8)


def report(name, image_bgra, palette):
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
    visible = image_bgra[:, :, 3] > 0
    partial_fraction = ((image_bgra[:, :, 3] > 0) & (image_bgra[:, :, 3] < 255)).sum() / max(1, visible.sum())
    brightness = image_bgra[:, :, :3][visible].astype(np.float32).mean(axis=1)
    percentiles = np.percentile(brightness, [5, 10, 50, 90, 98])
    mean_rgb = image_bgra[:, :, :3][visible].mean(axis=0)[::-1]
    print(f"{name}: brightness p5 {percentiles[0]:.0f} p10 {percentiles[1]:.0f} p50 {percentiles[2]:.0f} "
          f"p90 {percentiles[3]:.0f} p98 {percentiles[4]:.0f} mean rgb {tuple(int(value) for value in mean_rgb)} "
          f"partial alpha {partial_fraction:.4f}")
    deep_threshold = (np.mean(palette["deep"]) + np.mean(palette["shadow"])) / 2.0
    deep_fraction = (brightness <= deep_threshold).mean()
    print(f"{name}: deep/near-black fraction of foliage {deep_fraction:.3f} (brightness <= {deep_threshold:.0f})")
    print(f"{name}: bbox {width}x{height} width/height {width / height:.3f} width/card {width / CARD_WIDTH:.2f}")


def main():
    previews = []
    for name, palette in PALETTES.items():
        image = render_pine(palette, 11)
        cv2.imwrite(f"{OUTPUT_DIRECTORY}\\{name}.png", image)
        report(name, image, palette)
        previews.append(image)
    if PREVIEW_PATH:
        background = np.zeros((CARD_HEIGHT, CARD_WIDTH * len(previews), 3), dtype=np.float32)
        background[:] = (35, 48, 45)  # BGR of olive (45,48,35)
        for index, image in enumerate(previews):
            alpha = image[:, :, 3:4].astype(np.float32) / 255.0
            region = background[:, index * CARD_WIDTH:(index + 1) * CARD_WIDTH]
            region[:] = region * (1 - alpha) + image[:, :, :3] * alpha
        cv2.imwrite(PREVIEW_PATH, background.astype(np.uint8))
        small_height = 125  # in-game apparent height, to judge the silhouette at play scale
        small_width = int(background.shape[1] * small_height / CARD_HEIGHT)
        cv2.imwrite(PREVIEW_PATH.replace(".png", "_125.png"),
                    cv2.resize(background.astype(np.uint8), (small_width, small_height), interpolation=cv2.INTER_AREA))


if __name__ == "__main__":
    main()
