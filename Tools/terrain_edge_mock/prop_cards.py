"""Placeholder prop cards (rock pile, barrel, rock stack): 256x512 straight-alpha RGBA, base at bottom-centre.

Usage: python prop_cards.py [preview_path]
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
INK_COLOR = (34, 30, 28)
CENTER_X = 128.0
BASE_Y = 500.0


def rgb_to_bgra(color, alpha=255):
    return (int(color[2]), int(color[1]), int(color[0]), alpha)


def blend(color_a, color_b, amount):
    return tuple(color_a[i] * (1 - amount) + color_b[i] * amount for i in range(3))


def scaled(points):
    return np.round(np.array(points, dtype=np.float64) * SUPERSAMPLE).astype(np.int32)


def new_canvas():
    return np.zeros((CARD_HEIGHT * SUPERSAMPLE, CARD_WIDTH * SUPERSAMPLE, 4), dtype=np.uint8)


def rounded_blob(rng, center_x, center_y, radius_x, radius_y, squareness=2.6, wobble=0.05, point_count=36):
    # superellipse with a little radius noise so no two stones match
    phases = rng.uniform(0, 2 * math.pi, 3)
    points = []
    for index in range(point_count):
        angle = 2 * math.pi * index / point_count
        cosine, sine = math.cos(angle), math.sin(angle)
        exponent = 2.0 / squareness
        offset_x = math.copysign(abs(cosine) ** exponent, cosine)
        offset_y = math.copysign(abs(sine) ** exponent, sine)
        noise = 1 + wobble * (math.sin(angle * 3 + phases[0]) + 0.6 * math.sin(angle * 5 + phases[1]))
        points.append((center_x + radius_x * offset_x * noise, center_y + radius_y * offset_y * noise))
    return np.array(points)


def fill_mask(points):
    mask = np.zeros((CARD_HEIGHT * SUPERSAMPLE, CARD_WIDTH * SUPERSAMPLE), dtype=np.uint8)
    cv2.fillPoly(mask, [scaled(points)], 255)
    return mask


def paint_lit_shape(canvas, points, lit_color, dark_color, light_shift, light_scale=0.78, outline=2.6):
    """Dark base, lit top-left cap clipped to the shape, then the ink outline."""
    shape_mask = fill_mask(points)
    centroid = points.mean(axis=0)
    lit_points = (points - centroid) * light_scale + centroid + np.array(light_shift)
    lit_mask = cv2.bitwise_and(fill_mask(lit_points), shape_mask)
    canvas[shape_mask > 0] = rgb_to_bgra(dark_color)
    canvas[lit_mask > 0] = rgb_to_bgra(lit_color)
    soft = cv2.GaussianBlur(lit_mask, (0, 0), 3 * SUPERSAMPLE)  # soft terminator between lit and dark
    mix = (soft.astype(np.float32) / 255.0)[:, :, None]
    inside = shape_mask > 0
    base_mix = (np.array(rgb_to_bgra(dark_color)[:3], dtype=np.float32) * (1 - mix)
                + np.array(rgb_to_bgra(lit_color)[:3], dtype=np.float32) * mix)
    canvas[:, :, :3][inside] = base_mix[inside].astype(np.uint8)
    cv2.polylines(canvas, [scaled(points)], True, rgb_to_bgra(INK_COLOR), int(outline * SUPERSAMPLE), cv2.LINE_AA)


def contact_patch(canvas, center_x, center_y, radius_x, radius_y):
    patch = np.zeros(canvas.shape[:2], dtype=np.uint8)
    cv2.ellipse(patch, (int(center_x * SUPERSAMPLE), int(center_y * SUPERSAMPLE)),
                (int(radius_x * SUPERSAMPLE), int(radius_y * SUPERSAMPLE)), 0, 0, 360, 255, -1, cv2.LINE_AA)
    patch = cv2.GaussianBlur(patch, (0, 0), 4 * SUPERSAMPLE)
    alpha = (patch.astype(np.float32) * 0.55).astype(np.uint8)
    empty = canvas[:, :, 3] < alpha
    canvas[empty] = np.stack([np.full(empty.sum(), INK_COLOR[2]), np.full(empty.sum(), INK_COLOR[1]),
                              np.full(empty.sum(), INK_COLOR[0]), alpha[empty]], axis=1)


def downsample(canvas):
    alpha = canvas[:, :, 3:4].astype(np.float32) / 255.0
    premultiplied = np.concatenate([canvas[:, :, :3].astype(np.float32) * alpha, alpha * 255.0], axis=2)
    small = cv2.resize(premultiplied, (CARD_WIDTH, CARD_HEIGHT), interpolation=cv2.INTER_AREA)
    small_alpha = small[:, :, 3:4] / 255.0
    color = np.where(small_alpha > 1e-4, small[:, :, :3] / np.maximum(small_alpha, 1e-4), 0.0)
    return np.clip(np.concatenate([color, small[:, :, 3:4]], axis=2), 0, 255).astype(np.uint8)


ROCK_BODY = (78, 80, 82)
ROCK_SHADOW = (40, 42, 46)
ROCK_LIT_TOP = (150, 150, 146)
ROCK_INK = (20, 18, 18)
ROCK_OUTLINE_WIDTH = 3.0
LIT_CAP_FRACTION = 0.26
SHADOW_FRACTION = 0.30
SLAB_TEMPLATE = [(-0.95, 0.05), (-1.0, 0.5), (-0.7, 0.92), (-0.1, 1.0), (0.6, 0.94), (1.0, 0.55), (0.92, 0.04), (0.2, 0.0)]


def slab_polygon(rng, center_x, bottom_y, half_width, height):
    """Flat-ish angular slab, 8 corners, y grows upward in the template."""
    mirror = -1.0 if rng.random() < 0.5 else 1.0
    points = []
    for template_x, template_y in SLAB_TEMPLATE:
        jitter_x = rng.uniform(-0.07, 0.07)
        jitter_y = rng.uniform(-0.06, 0.06)
        points.append((center_x + mirror * (template_x + jitter_x) * half_width,
                       bottom_y - np.clip(template_y + jitter_y, 0.0, 1.0) * height))
    return np.array(points)


def angular_stone_polygon(rng, center_x, center_y, radius_x, radius_y, corner_count):
    """Irregular polygon with a flattened base; corner_count corners."""
    even_angles = np.linspace(0, 2 * math.pi, corner_count, endpoint=False)
    angles = even_angles + rng.uniform(-0.25, 0.25, corner_count) + rng.uniform(0, 2 * math.pi)
    points = []
    for angle in angles:
        radius_scale = rng.uniform(0.78, 1.08)
        point_x = center_x + math.cos(angle) * radius_x * radius_scale
        point_y = center_y + math.sin(angle) * radius_y * radius_scale
        points.append((point_x, min(point_y, center_y + radius_y * 0.72)))
    return np.array(points)


def horizontal_cut_mask(shape_mask, cut_y, slant, keep_above):
    """shape_mask restricted to one side of a slightly slanted horizontal line (card units)."""
    half_plane = np.zeros_like(shape_mask)
    left, right = 0.0, float(CARD_WIDTH)
    edge_y = 0 if keep_above else CARD_HEIGHT
    corners = [(left, edge_y), (right, edge_y), (right, cut_y + slant), (left, cut_y - slant)]
    cv2.fillPoly(half_plane, [scaled(corners)], 255)
    return cv2.bitwise_and(shape_mask, half_plane)


def paint_ink_stone(canvas, rng, points):
    shape_mask = fill_mask(points)
    top_y, bottom_y = points[:, 1].min(), points[:, 1].max()
    height = bottom_y - top_y
    slant = rng.uniform(-0.05, 0.05) * height
    lit_cut = top_y + LIT_CAP_FRACTION * height
    shadow_cut = bottom_y - SHADOW_FRACTION * height
    canvas[shape_mask > 0] = rgb_to_bgra(ROCK_BODY)
    canvas[horizontal_cut_mask(shape_mask, shadow_cut, slant, False) > 0] = rgb_to_bgra(ROCK_SHADOW)
    canvas[horizontal_cut_mask(shape_mask, lit_cut, slant, True) > 0] = rgb_to_bgra(ROCK_LIT_TOP)
    boundary_xs = np.where(shape_mask[int(lit_cut * SUPERSAMPLE)] > 0)[0] / SUPERSAMPLE
    if boundary_xs.size > 8:
        span = boundary_xs.max() - boundary_xs.min()
        line_start = boundary_xs.min() + span * rng.uniform(0.0, 0.15)
        line_end = boundary_xs.max() - span * rng.uniform(0.2, 0.4)
        cv2.line(canvas, tuple(scaled([(line_start, lit_cut - slant)])[0]), tuple(scaled([(line_end, lit_cut + slant)])[0]),
                 rgb_to_bgra(ROCK_INK), int(2.2 * SUPERSAMPLE), cv2.LINE_AA)
    cv2.polylines(canvas, [scaled(points)], True, rgb_to_bgra(ROCK_INK), int(ROCK_OUTLINE_WIDTH * SUPERSAMPLE), cv2.LINE_AA)
    for crack_index in range(int(rng.integers(1, 3))):
        start_x = rng.uniform(points[:, 0].min(), points[:, 0].max())
        start_y = top_y + height * rng.uniform(0.4, 0.75)
        end = (start_x + rng.uniform(-14, 14), start_y + rng.uniform(8, 18))
        middle = (start_x + (end[0] - start_x) * 0.5 + rng.uniform(-4, 4), start_y + (end[1] - start_y) * 0.5)
        crack_mask = np.zeros_like(shape_mask)
        cv2.polylines(crack_mask, [scaled([(start_x, start_y), middle, end])], False, 255, int(1.8 * SUPERSAMPLE), cv2.LINE_AA)
        canvas[cv2.bitwise_and(crack_mask, shape_mask) > 100] = rgb_to_bgra(ROCK_INK)


BOULDER_LIT = (128, 130, 126)
BOULDER_MID = (88, 92, 90)
BOULDER_SHADOW = (52, 56, 58)
BOULDER_MOSS = (58, 70, 60)
BOULDER_OUTLINE_WIDTH = 3.0


def paint_boulder(canvas, rng, center_x, center_y, radius_x, radius_y, moss=False):
    """Rounded lumpy boulder: mid body, shadow crescent lower-right, lit cap upper-left, inked outline."""
    points = rounded_blob(rng, center_x, center_y, radius_x, radius_y, squareness=2.3, wobble=0.07)
    shape_mask = fill_mask(points)
    centroid = points.mean(axis=0)
    shadow_keep = cv2.bitwise_and(shape_mask, cv2.bitwise_not(
        fill_mask((points - centroid) * 0.86 + centroid + np.array([-radius_x * 0.16, -radius_y * 0.2]))))
    lit_mask = cv2.bitwise_and(shape_mask, fill_mask(
        (points - centroid) * 0.6 + centroid + np.array([-radius_x * 0.26, -radius_y * 0.3])))
    canvas[shape_mask > 0] = rgb_to_bgra(BOULDER_MID)
    canvas[shadow_keep > 0] = rgb_to_bgra(BOULDER_SHADOW)
    canvas[lit_mask > 0] = rgb_to_bgra(BOULDER_LIT)
    if moss:
        moss_points = rounded_blob(rng, center_x + radius_x * 0.1, center_y - radius_y * 0.78,
                                   radius_x * 0.5, radius_y * 0.2, squareness=2.2, wobble=0.15)
        canvas[cv2.bitwise_and(fill_mask(moss_points), shape_mask) > 0] = rgb_to_bgra(BOULDER_MOSS)
    cv2.polylines(canvas, [scaled(points)], True, rgb_to_bgra(ROCK_INK), int(BOULDER_OUTLINE_WIDTH * SUPERSAMPLE), cv2.LINE_AA)


def binarize_alpha(image_bgra):
    result = image_bgra.copy()
    result[:, :, 3] = np.where(result[:, :, 3] >= 128, 255, 0)
    result[result[:, :, 3] == 0] = 0
    return result


def render_rock_pile():
    rng = np.random.default_rng(5)
    canvas = new_canvas()
    contact_patch(canvas, CENTER_X, BASE_Y - 4, 96, 9)
    # (center_x, center_y, radius_x, radius_y); back stones first, whole cluster wider than tall
    stones = [
        (CENTER_X + 14, BASE_Y - 44, 54, 38),
        (CENTER_X - 48, BASE_Y - 26, 44, 26),
        (CENTER_X + 62, BASE_Y - 20, 32, 20),
        (CENTER_X - 4, BASE_Y - 20, 38, 20),
    ]
    for center_x, center_y, radius_x, radius_y in stones:
        paint_boulder(canvas, rng, center_x, center_y, radius_x, radius_y)
    return binarize_alpha(downsample(canvas))


def render_barrel():
    rng = np.random.default_rng(9)
    canvas = new_canvas()
    contact_patch(canvas, CENTER_X + 6, BASE_Y - 6, 100, 12)
    tilt = math.radians(-14)
    center = np.array([CENTER_X + 4, BASE_Y - 100])
    half_height, half_width = 90.0, 58.0
    rotation = np.array([[math.cos(tilt), -math.sin(tilt)], [math.sin(tilt), math.cos(tilt)]])

    def barrel_point(along, across, bulge=True):
        # along -1..1 top to bottom, across -1..1 left to right; staves bulge in the middle
        swell = 1.0 + (0.18 * (1 - along * along) if bulge else 0.0)
        local = np.array([across * half_width * swell * (0.82 if abs(along) > 0.99 else 1.0), along * half_height])
        return center + rotation @ local

    outline = [barrel_point(-1, across / 10.0) for across in range(-10, 11)]
    outline += [barrel_point(along / 10.0, 1.0) for along in range(-9, 10)]
    outline += [barrel_point(1, across / 10.0) for across in range(10, -11, -1)]
    outline += [barrel_point(along / 10.0, -1.0) for along in range(9, -10, -1)]
    outline_points = np.array(outline)
    paint_lit_shape(canvas, outline_points, (136, 112, 66), (82, 66, 40), (-14, -6), light_scale=0.8)
    shape_mask = fill_mask(outline_points)
    stave_count = 6
    for stave in range(1, stave_count):
        across = -1 + 2 * stave / stave_count
        line = np.array([barrel_point(along / 12.0, across) for along in range(-12, 13)])
        cv2.polylines(canvas, [scaled(line)], False, rgb_to_bgra(blend((82, 66, 40), INK_COLOR, 0.65)),
                      int(1.5 * SUPERSAMPLE), cv2.LINE_AA)
    for hoop_along in (-0.58, 0.58):
        hoop = np.array([barrel_point(hoop_along, across / 10.0) for across in range(-10, 11)])
        thickness = np.array([0.0, 11.0]) @ rotation.T
        hoop_band = np.concatenate([hoop, (hoop + thickness)[::-1]])
        hoop_mask = cv2.bitwise_and(fill_mask(hoop_band), shape_mask)
        canvas[hoop_mask > 0] = rgb_to_bgra((52, 46, 42))
        cv2.polylines(canvas, [scaled(hoop_band)], True, rgb_to_bgra(INK_COLOR), int(1.8 * SUPERSAMPLE), cv2.LINE_AA)
    cv2.polylines(canvas, [scaled(outline_points)], True, rgb_to_bgra(INK_COLOR), int(2.8 * SUPERSAMPLE), cv2.LINE_AA)
    rim = np.array([barrel_point(-1, across / 10.0) for across in range(-10, 11)])
    cv2.polylines(canvas, [scaled(rim)], False, rgb_to_bgra((176, 150, 96)), int(2.2 * SUPERSAMPLE), cv2.LINE_AA)
    return downsample(canvas)


WET_ROCK_MID = (68, 72, 70)
WET_ROCK_SHADOW = (40, 44, 44)
WET_ROCK_LIT = (110, 112, 106)
MOSS_LIT = (92, 104, 72)
MOSS_SHADE = (60, 70, 50)


def paint_mask_color(canvas, mask, color):
    canvas[mask > 0] = rgb_to_bgra(color)


def ink_mask_contours(canvas, mask, width):
    contours, _ = cv2.findContours(mask, cv2.RETR_EXTERNAL, cv2.CHAIN_APPROX_NONE)
    cv2.drawContours(canvas, contours, -1, rgb_to_bgra(ROCK_INK), int(width * SUPERSAMPLE), cv2.LINE_AA)


def render_rock_stack():
    """One squat mossy rock mass with strata cracks, outline chips and a drooping moss cap."""
    rng = np.random.default_rng(21)
    canvas = new_canvas()
    mass_half_width, mass_half_height = 112.0, 102.0
    mass_center_y = BASE_Y - mass_half_height + 2
    top_y = mass_center_y - mass_half_height
    contact_patch(canvas, CENTER_X, BASE_Y - 4, 118, 11)
    body_points = rounded_blob(rng, CENTER_X, mass_center_y, mass_half_width, mass_half_height,
                               squareness=3.3, wobble=0.045, point_count=72)
    body_mask = fill_mask(body_points)
    centroid = body_points.mean(axis=0)
    paint_mask_color(canvas, body_mask, WET_ROCK_MID)
    shadow_mask = cv2.bitwise_and(body_mask, cv2.bitwise_not(fill_mask(
        (body_points - centroid) * 0.9 + centroid + np.array([-mass_half_width * 0.14, -mass_half_height * 0.16]))))
    paint_mask_color(canvas, shadow_mask, WET_ROCK_SHADOW)
    lit_mask = cv2.bitwise_and(body_mask, fill_mask(
        (body_points - centroid) * 0.62 + centroid + np.array([-mass_half_width * 0.24, -mass_half_height * 0.2])))
    paint_mask_color(canvas, lit_mask, WET_ROCK_LIT)
    inner_mask = cv2.erode(body_mask, np.ones((7 * SUPERSAMPLE, 7 * SUPERSAMPLE), np.uint8))
    # strata cracks: slightly tilted, stop short of the silhouette so the mass stays one piece
    for crack_fraction in (0.42, 0.62, 0.8):
        crack_y = top_y + mass_half_height * 2 * crack_fraction
        tilt = rng.uniform(-9, 9)
        crack_points = [(CENTER_X - 120, crack_y - tilt)]
        for step in range(1, 9):
            crack_points.append((CENTER_X - 120 + step * 30, crack_y - tilt + 2 * tilt * step / 8 + rng.uniform(-2.5, 2.5)))
        crack_mask = np.zeros_like(body_mask)
        cv2.polylines(crack_mask, [scaled(crack_points)], False, 255, int(2.2 * SUPERSAMPLE), cv2.LINE_AA)
        keep = cv2.bitwise_and(crack_mask, inner_mask)
        canvas[keep > 100] = rgb_to_bgra(ROCK_INK)
    cv2.polylines(canvas, [scaled(body_points)], True, rgb_to_bgra(ROCK_INK), int(3.0 * SUPERSAMPLE), cv2.LINE_AA)
    # chips: small ink notches biting into the outline
    for chip_fraction in (0.18, 0.5, 0.78):
        chip_index = int(len(body_points) * chip_fraction)
        chip_x, chip_y = body_points[chip_index]
        direction = np.array([CENTER_X - chip_x, mass_center_y - chip_y])
        direction = direction / np.linalg.norm(direction)
        tip = np.array([chip_x, chip_y]) + direction * 13
        side = np.array([-direction[1], direction[0]]) * 9
        cv2.fillPoly(canvas, [scaled([np.array([chip_x, chip_y]) + side, tip, np.array([chip_x, chip_y]) - side])],
                     rgb_to_bgra(ROCK_INK), cv2.LINE_AA)
    # moss cap: band over the top edge plus 4 drooping lobes, allowed to overhang the outline a little
    cap_region = np.zeros_like(body_mask)
    cv2.rectangle(cap_region, (0, int((top_y - 14) * SUPERSAMPLE)), (CARD_WIDTH * SUPERSAMPLE, int((top_y + 26) * SUPERSAMPLE)), 255, -1)
    lobe_centers = [-80, -34, 14, 60, 96]
    for lobe_center in lobe_centers:
        lobe_depth = rng.uniform(34, 58)
        lobe_width = rng.uniform(24, 32)
        cv2.ellipse(cap_region, (int((CENTER_X + lobe_center) * SUPERSAMPLE), int((top_y + 24) * SUPERSAMPLE)),
                    (int(lobe_width * SUPERSAMPLE), int(lobe_depth * SUPERSAMPLE)), 0, 0, 360, 255, -1, cv2.LINE_AA)
    fat_body_mask = cv2.dilate(body_mask, np.ones((6 * SUPERSAMPLE, 6 * SUPERSAMPLE), np.uint8))
    cap_mask = cv2.bitwise_and(cap_region, fat_body_mask)
    cap_mask = cv2.morphologyEx(cap_mask, cv2.MORPH_CLOSE, np.ones((5 * SUPERSAMPLE, 5 * SUPERSAMPLE), np.uint8))
    paint_mask_color(canvas, cap_mask, MOSS_SHADE)
    cap_lit = cv2.bitwise_and(cap_mask, cv2.erode(cap_mask, np.ones((9 * SUPERSAMPLE, 9 * SUPERSAMPLE), np.uint8)))
    cap_lit_shifted = np.roll(cap_lit, (-5 * SUPERSAMPLE, -4 * SUPERSAMPLE), axis=(0, 1))
    paint_mask_color(canvas, cv2.bitwise_and(cap_mask, cap_lit_shifted), MOSS_LIT)
    ink_mask_contours(canvas, cap_mask, 2.6)
    return binarize_alpha(downsample(canvas))


def report(name, image_bgra):
    opaque = image_bgra[:, :, 3] >= 128
    rows = np.where(opaque.any(axis=1))[0]
    columns = np.where(opaque.any(axis=0))[0]
    print(f"{name}: bbox x {columns.min()}-{columns.max()} y {rows.min()}-{rows.max()} "
          f"({columns.max() - columns.min() + 1}x{rows.max() - rows.min() + 1} px)")


def main():
    cards = {"Prop_RockPile": render_rock_pile(), "Prop_Barrel": render_barrel(), "Prop_RockStack": render_rock_stack()}
    for name, image in cards.items():
        cv2.imwrite(f"{OUTPUT_DIRECTORY}\\{name}.png", image)
        report(name, image)
    if PREVIEW_PATH:
        background = np.zeros((CARD_HEIGHT, CARD_WIDTH * 3, 3), dtype=np.float32)
        background[:] = (150, 158, 160)  # BGR of (160,158,150)
        for index, image in enumerate(cards.values()):
            alpha = image[:, :, 3:4].astype(np.float32) / 255.0
            region = background[:, index * CARD_WIDTH:(index + 1) * CARD_WIDTH]
            region[:] = region * (1 - alpha) + image[:, :, :3] * alpha
        cv2.imwrite(PREVIEW_PATH, background.astype(np.uint8))


if __name__ == "__main__":
    main()
