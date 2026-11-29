"""Layered drooping-frond pine placeholder cards (dusk forest, Edges2): 256x512 straight-alpha RGBA.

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
INK_COLOR = (34, 30, 28)
TRUNK_COLOR = (68, 52, 40)
CENTER_X = 128.0
TIER_COUNT = 9
PALETTES = {
    "Pine_Khaki": {"mid": (118, 110, 78), "light": (150, 140, 98), "shadow": (72, 68, 50)},
    "Pine_BlueGrey": {"mid": (92, 104, 112), "light": (122, 134, 140), "shadow": (58, 66, 74)},
}


def rgb_to_bgra(color, alpha=255):
    return (int(color[2]), int(color[1]), int(color[0]), alpha)


def blend(color_a, color_b, amount):
    return tuple(color_a[i] * (1 - amount) + color_b[i] * amount for i in range(3))


def depth_color(palette, depth):
    if depth < 0.5:
        return blend(palette["shadow"], palette["mid"], depth * 2)
    return blend(palette["mid"], palette["light"], (depth - 0.5) * 2)


def scaled(points):
    return np.round(np.array(points, dtype=np.float64) * SUPERSAMPLE).astype(np.int32)


def build_frond(rng, anchor, side, length, start_angle):
    anchor = np.array(anchor, dtype=np.float64)
    end = anchor + np.array([side * length * math.cos(start_angle) * 0.9,
                             length * (math.sin(start_angle) * 0.4 + 0.38)])
    control = anchor + np.array([side * length * 0.62, length * (0.02 + 0.15 * math.sin(start_angle))])
    sample_count = 26
    params = np.linspace(0.0, 1.0, sample_count)
    centre = np.array([(1 - t) ** 2 * anchor + 2 * (1 - t) * t * control + t ** 2 * end for t in params])
    tangent = np.gradient(centre, axis=0)
    tangent /= np.linalg.norm(tangent, axis=1)[:, None] + 1e-9
    normal = np.stack([-tangent[:, 1], tangent[:, 0]], axis=1)
    if normal[len(normal) // 2][1] > 0:
        normal = -normal  # normal[:, ] now points to the upper side
    base_width = length * rng.uniform(0.17, 0.24)
    teeth = rng.uniform(5.5, 8.5)
    phase = rng.uniform(0, 1)
    upper = []
    lower = []
    for index, t in enumerate(params):
        profile = (t ** 0.4) * ((1 - t) ** 0.75) * 2.3
        saw = abs(((t * teeth + phase) % 1.0) - 0.5) * 2.0
        scallop = 1.0 + 0.55 * saw * min(1.0, t * 3)
        upper.append(centre[index] + normal[index] * base_width * profile * 0.38)
        lower.append(centre[index] - normal[index] * base_width * profile * 0.62 * scallop)
    outline = np.array(upper + lower[::-1])
    return centre, normal, base_width, outline


def draw_frond(canvas, rng, palette, anchor, side, length, start_angle, depth):
    centre, normal, base_width, outline = build_frond(rng, anchor, side, length, start_angle)
    fill = depth_color(palette, depth)
    polygon = scaled(outline)
    cv2.fillPoly(canvas, [polygon], rgb_to_bgra(fill))
    highlight = blend(fill, palette["light"], 0.45)
    top_edge = centre + normal * base_width * 0.12
    cv2.polylines(canvas, [scaled(top_edge[4:-5])], False, rgb_to_bgra(highlight), int(1.6 * SUPERSAMPLE), cv2.LINE_AA)
    stroke_count = int(rng.integers(1, 4))
    for stroke_index in range(stroke_count):
        offset = (stroke_index - (stroke_count - 1) / 2.0) * 0.28 + rng.uniform(-0.05, 0.05)
        first = int(rng.integers(3, 7))
        last = int(rng.integers(17, 22))
        stroke = centre + normal * base_width * offset * 0.5
        cv2.polylines(canvas, [scaled(stroke[first:last])], False, rgb_to_bgra(INK_COLOR),
                      int(1.1 * SUPERSAMPLE), cv2.LINE_AA)
    cv2.polylines(canvas, [polygon], True, rgb_to_bgra(INK_COLOR), int(2.4 * SUPERSAMPLE), cv2.LINE_AA)


def draw_trunk(canvas, rng):
    top_y = 395.0
    bottom_y = 498.0
    points = [(CENTER_X - 9, top_y), (CENTER_X + 8, top_y), (CENTER_X + 10, 470), (CENTER_X + 20, bottom_y),
              (CENTER_X - 22, bottom_y), (CENTER_X - 11, 468)]
    polygon = scaled(points)
    cv2.fillPoly(canvas, [polygon], rgb_to_bgra(TRUNK_COLOR))
    cv2.line(canvas, tuple(scaled([(CENTER_X - 2, 410)])[0]), tuple(scaled([(CENTER_X - 3, 480)])[0]),
             rgb_to_bgra((46, 36, 30)), int(1.6 * SUPERSAMPLE), cv2.LINE_AA)
    cv2.polylines(canvas, [polygon], True, rgb_to_bgra(INK_COLOR), int(2.6 * SUPERSAMPLE), cv2.LINE_AA)


def render_pine(palette, seed):
    rng = np.random.default_rng(seed)
    canvas = np.zeros((CARD_HEIGHT * SUPERSAMPLE, CARD_WIDTH * SUPERSAMPLE, 4), dtype=np.uint8)
    draw_trunk(canvas, rng)
    tier_order = list(range(TIER_COUNT - 1, -1, -1))  # top tier first, lower tiers overlap in front
    for tier in tier_order:
        fraction = tier / (TIER_COUNT - 1)  # 0 bottom, 1 top
        anchor_y = 372.0 - fraction * 315.0 + rng.uniform(-4, 4)
        reach = 100.0 * (1.0 - fraction) ** 0.6 + 30.0
        frond_count = int(round(11 - fraction * 6)) + int(rng.integers(-1, 2))
        frond_count = max(5, min(11, frond_count))
        angles = np.sort(rng.uniform(0.05, 1.1, frond_count))
        sides = [1 if index % 2 == 0 else -1 for index in range(frond_count)]
        if rng.uniform() < 0.5:
            sides = [-side for side in sides]
        draw_list = []
        for angle, side in zip(angles, sides):
            steepness = angle / 1.1
            length = reach * rng.uniform(0.75, 1.1) * (1.0 - 0.35 * steepness) * (1.05 if side > 0 else 0.93)
            depth = np.clip(0.25 + 0.55 * steepness + rng.uniform(-0.2, 0.25) + 0.12 * (1 - fraction), 0.0, 1.0)
            anchor = (CENTER_X + side * rng.uniform(0, 4), anchor_y + rng.uniform(-6, 8) + steepness * 6)
            draw_list.append((depth, anchor, side, length, angle))
        draw_list.sort(key=lambda entry: entry[0])
        for depth, anchor, side, length, angle in draw_list:
            draw_frond(canvas, rng, palette, anchor, side, length, angle, depth)
    tip = [(CENTER_X - 5, 44), (CENTER_X + 1, 6 + rng.uniform(0, 4)), (CENTER_X + 6, 46)]
    cv2.fillPoly(canvas, [scaled(tip)], rgb_to_bgra(palette["mid"]))
    cv2.polylines(canvas, [scaled(tip)], True, rgb_to_bgra(INK_COLOR), int(2.2 * SUPERSAMPLE), cv2.LINE_AA)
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
    mean_bgr = image_bgra[:, :, :3][opaque].mean(axis=0)
    print(f"{name}: mean RGB ({mean_bgr[2]:.0f},{mean_bgr[1]:.0f},{mean_bgr[0]:.0f}) opaque fraction {opaque.mean():.3f}")


def main():
    previews = []
    for index, (name, palette) in enumerate(PALETTES.items()):
        image = render_pine(palette, 11 + index * 0)
        cv2.imwrite(f"{OUTPUT_DIRECTORY}\\{name}.png", image)
        report(name, image)
        previews.append(image)
    if PREVIEW_PATH:
        background = np.zeros((CARD_HEIGHT, CARD_WIDTH * 2, 3), dtype=np.float32)
        background[:] = (40, 58, 55)  # BGR of (55,58,40)
        for index, image in enumerate(previews):
            alpha = (image[:, :, 3:4] >= 128).astype(np.float32)
            region = background[:, index * CARD_WIDTH:(index + 1) * CARD_WIDTH]
            region[:] = region * (1 - alpha) + image[:, :, :3] * alpha
        cv2.imwrite(PREVIEW_PATH, background.astype(np.uint8))


if __name__ == "__main__":
    main()
