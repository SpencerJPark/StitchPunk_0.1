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


def render_rock_pile():
    rng = np.random.default_rng(5)
    canvas = new_canvas()
    contact_patch(canvas, CENTER_X, BASE_Y - 4, 118, 14)
    # (center_x, center_y, radius_x, radius_y, lit grey, dark grey); back stones first
    stones = [
        (CENTER_X + 14, BASE_Y - 128, 58, 50, (150, 150, 146), (88, 88, 90)),
        (CENTER_X - 52, BASE_Y - 58, 62, 52, (146, 146, 142), (84, 84, 86)),
        (CENTER_X + 56, BASE_Y - 52, 56, 46, (138, 138, 136), (80, 80, 84)),
        (CENTER_X - 4, BASE_Y - 34, 46, 32, (158, 156, 150), (94, 92, 94)),
    ]
    for center_x, center_y, radius_x, radius_y, lit, dark in stones:
        points = rounded_blob(rng, center_x, center_y, radius_x, radius_y, squareness=2.3)
        paint_lit_shape(canvas, points, lit, dark, (-radius_x * 0.16, -radius_y * 0.2))
        crack_start = (center_x + radius_x * 0.1, center_y + radius_y * 0.1)
        crack_end = (center_x + radius_x * 0.35, center_y + radius_y * 0.5)
        cv2.line(canvas, tuple(scaled([crack_start])[0]), tuple(scaled([crack_end])[0]),
                 rgb_to_bgra(blend(dark, INK_COLOR, 0.6)), int(1.4 * SUPERSAMPLE), cv2.LINE_AA)
    return downsample(canvas)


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


def render_rock_stack():
    rng = np.random.default_rng(21)
    canvas = new_canvas()
    contact_patch(canvas, CENTER_X, BASE_Y - 4, 96, 12)
    # bottom slab first; each upper slab narrower and slightly offset
    slabs = [
        (CENTER_X - 2, BASE_Y - 70, 82, 66, (128, 134, 124), (74, 80, 76)),
        (CENTER_X + 10, BASE_Y - 190, 64, 62, (138, 144, 132), (80, 86, 80)),
        (CENTER_X - 6, BASE_Y - 300, 72, 52, (148, 152, 138), (86, 92, 84)),
    ]
    for center_x, center_y, radius_x, radius_y, lit, dark in slabs:
        points = rounded_blob(rng, center_x, center_y, radius_x, radius_y, squareness=3.2, wobble=0.04)
        paint_lit_shape(canvas, points, lit, dark, (-radius_x * 0.15, -radius_y * 0.18))
        seam_y = center_y + radius_y * 0.25
        seam = np.array([(center_x - radius_x * 0.7 + step * radius_x * 0.2,
                          seam_y + 3 * math.sin(step * 1.7)) for step in range(8)])
        cv2.polylines(canvas, [scaled(seam)], False, rgb_to_bgra(blend(dark, INK_COLOR, 0.5)),
                      int(1.4 * SUPERSAMPLE), cv2.LINE_AA)
    top_x, top_y, top_rx, top_ry = slabs[-1][:4]
    moss_points = rounded_blob(rng, top_x - 6, top_y - top_ry * 0.78, top_rx * 0.78, top_ry * 0.34, wobble=0.12)
    paint_lit_shape(canvas, moss_points, (104, 130, 70), (60, 82, 46), (-6, -3), light_scale=0.8, outline=2.2)
    for droop_x in (-0.45, 0.1, 0.5):
        drip = rounded_blob(rng, top_x - 6 + droop_x * top_rx * 0.78, top_y - top_ry * 0.5, 9, 13, wobble=0.1,
                            point_count=16)
        paint_lit_shape(canvas, drip, (96, 122, 64), (58, 78, 44), (-2, -2), light_scale=0.8, outline=1.8)
    return downsample(canvas)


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
