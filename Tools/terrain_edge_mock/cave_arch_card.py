"""Cave mouth card for Movable Cliffs (Edges2 recreation): 512x512 alpha-clipped RGBA.

Usage: python cave_arch_card.py [preview_path]
"""
import math
import sys

import cv2
import numpy as np

CARD_SIZE = 512
OUTPUT_PATH = r"C:\Users\spenc\Documents\GitHub\Stitch_Punk\Assets\PaintedGround\Textures\Recreations\CaveArch.png"
PREVIEW_PATH = sys.argv[1] if len(sys.argv) > 1 else None
INK_COLOR = (18, 16, 20)
MOSS_COLOR_BGR = (52, 94, 86)
CENTER_X = 256.0
OPENING_HALF_WIDTH = 141.0
OPENING_TOP_Y = 128.0
ARCH_CENTER = np.array([CENTER_X, 330.0])


def build_opening_outline(rng):
    points = []
    spring_y = OPENING_TOP_Y + OPENING_HALF_WIDTH
    for height_fraction in np.linspace(0.0, 1.0, 5):
        y = CARD_SIZE - 1 - height_fraction * (CARD_SIZE - 1 - spring_y)
        points.append((CENTER_X - OPENING_HALF_WIDTH + rng.uniform(-6, 6) + (1 - height_fraction) * 4, y))
    for angle in np.linspace(math.pi, 0.0, 15)[1:-1]:
        radius = OPENING_HALF_WIDTH + rng.uniform(-7, 7)
        points.append((CENTER_X + radius * math.cos(angle), spring_y - radius * math.sin(angle)))
    for height_fraction in np.linspace(1.0, 0.0, 5):
        y = CARD_SIZE - 1 - height_fraction * (CARD_SIZE - 1 - spring_y)
        points.append((CENTER_X + OPENING_HALF_WIDTH + rng.uniform(-6, 6) - (1 - height_fraction) * 3, y))
    return np.array(points, dtype=np.float32)


def resample_path(points, sample_count):
    segment_lengths = np.linalg.norm(np.diff(points, axis=0), axis=1)
    cumulative = np.concatenate([[0.0], np.cumsum(segment_lengths)])
    targets = np.linspace(0.0, cumulative[-1], sample_count)
    return np.stack([np.interp(targets, cumulative, points[:, 0]), np.interp(targets, cumulative, points[:, 1])], axis=1)


def build_blocks(opening_outline, rng):
    block_count = 11
    sample_count = 200
    dense = resample_path(opening_outline, sample_count)
    weights = rng.uniform(0.7, 1.5, block_count)
    boundaries = np.concatenate([[0.0], np.cumsum(weights) / weights.sum()])
    blocks = []
    for block_index in range(block_count):
        start_index = int(boundaries[block_index] * (sample_count - 1))
        end_index = int(boundaries[block_index + 1] * (sample_count - 1))
        end_index = max(end_index, start_index + 3)
        inner_points = dense[start_index:end_index + 1]
        thickness_start = rng.uniform(38, 80)
        thickness_end = rng.uniform(38, 80)
        outer_points = []
        for point_index, point in enumerate(inner_points):
            previous_point = inner_points[max(point_index - 1, 0)]
            next_point = inner_points[min(point_index + 1, len(inner_points) - 1)]
            tangent = next_point - previous_point
            tangent = tangent / (np.linalg.norm(tangent) + 1e-6)
            normal = np.array([-tangent[1], tangent[0]])
            if np.dot(normal, point - ARCH_CENTER) < 0:
                normal = -normal
            mix = point_index / max(len(inner_points) - 1, 1)
            thickness = thickness_start * (1 - mix) + thickness_end * mix
            outer_points.append(point + normal * thickness)
        outer_points = np.array(outer_points)
        # Only the corners jitter so each block keeps a straight-ish chunky outer face.
        outer_points = np.array([outer_points[0] + rng.uniform(-5, 5, 2), outer_points[-1] + rng.uniform(-5, 5, 2)])
        polygon = np.array(list(inner_points) + [outer_points[1], outer_points[0]], dtype=np.float32)
        blocks.append((polygon, outer_points))
    return blocks


def draw_block(color_image, mask_image, polygon, outer_points, rng):
    tone = int(rng.uniform(70, 110))
    fill_color = (int(tone * 0.80), int(tone * 0.92), int(tone * 1.0))
    integer_polygon = polygon.astype(np.int32)
    block_mask = np.zeros(color_image.shape[:2], np.uint8)
    cv2.fillPoly(block_mask, [integer_polygon], 255)
    cv2.fillPoly(mask_image, [integer_polygon], 255)
    layer = color_image.copy()
    cv2.fillPoly(layer, [integer_polygon], fill_color, cv2.LINE_AA)
    value_noise = rng.integers(-6, 7, color_image.shape[:2]).astype(np.int16)
    noisy = np.clip(layer.astype(np.int16) + value_noise[:, :, None], 0, 255).astype(np.uint8)
    color_image[block_mask > 0] = noisy[block_mask > 0]
    # Lighter top edge along the outer face.
    light_color = tuple(min(255, channel + 34) for channel in fill_color)
    inset_edge = (outer_points + np.array([0, 8])).astype(np.int32)
    cv2.line(color_image, tuple(inset_edge[0]), tuple(inset_edge[1]), light_color, 5, cv2.LINE_AA)
    mid_point = polygon.mean(axis=0)
    crack_start = (int(mid_point[0] + rng.uniform(-10, 10)), int(mid_point[1] + rng.uniform(-10, 10)))
    crack_end = (crack_start[0] + int(rng.uniform(-14, 14)), crack_start[1] + int(rng.uniform(10, 24)))
    cv2.line(color_image, crack_start, crack_end, INK_COLOR, 3, cv2.LINE_AA)
    ink_width = int(rng.integers(4, 7))
    cv2.polylines(color_image, [integer_polygon], True, INK_COLOR, ink_width, cv2.LINE_AA)
    cv2.polylines(mask_image, [integer_polygon], True, 255, ink_width)


def draw_moss(color_image, mask_image, outer_points, rng):
    left_point, right_point = outer_points
    cap_polygon = np.array([left_point + [0, 3], right_point + [0, 3], right_point + [0, 24], left_point + [0, 24]], dtype=np.int32)
    cv2.fillPoly(color_image, [cap_polygon], MOSS_COLOR_BGR, cv2.LINE_AA)
    cv2.fillPoly(mask_image, [cap_polygon], 255)
    for _drip in range(int(rng.integers(2, 5))):
        anchor = left_point + (right_point - left_point) * rng.uniform(0.1, 0.9)
        drip_length = rng.uniform(16, 34)
        drip_polygon = np.array([
            (anchor[0] - 7, anchor[1] + 12), (anchor[0] + 7, anchor[1] + 12),
            (anchor[0] + 3, anchor[1] + 12 + drip_length), (anchor[0] - 2, anchor[1] + 16 + drip_length * 0.6),
        ], dtype=np.int32)
        cv2.fillPoly(color_image, [drip_polygon], MOSS_COLOR_BGR, cv2.LINE_AA)
        cv2.fillPoly(mask_image, [drip_polygon], 255)
        cv2.polylines(color_image, [drip_polygon], True, INK_COLOR, 3, cv2.LINE_AA)
        cv2.polylines(mask_image, [drip_polygon], True, 255, 3)
    cv2.polylines(color_image, [cap_polygon], True, INK_COLOR, 3, cv2.LINE_AA)
    cv2.polylines(mask_image, [cap_polygon], True, 255, 3)


def draw_opening(color_image, mask_image, opening_outline, rng):
    closed = np.concatenate([opening_outline, [[opening_outline[-1][0], CARD_SIZE + 4], [opening_outline[0][0], CARD_SIZE + 4]]])
    polygon = closed.astype(np.int32)
    opening_mask = np.zeros(color_image.shape[:2], np.uint8)
    cv2.fillPoly(opening_mask, [polygon], 255)
    base = int(rng.uniform(22, 28))
    layer = color_image.copy()
    layer[:] = (base + 6, base + 2, base - 2)
    for _hatch in range(16):
        start_x = rng.uniform(CENTER_X - 130, CENTER_X + 110)
        start_y = rng.uniform(150, 480)
        end_point = (int(start_x + rng.uniform(25, 50)), int(start_y - rng.uniform(25, 55)))
        cv2.line(layer, (int(start_x), int(start_y)), end_point, (10, 8, 8), int(rng.integers(3, 6)), cv2.LINE_AA)
    lip_polygon = np.array([
        (CENTER_X - OPENING_HALF_WIDTH - 10, CARD_SIZE), (CENTER_X - OPENING_HALF_WIDTH + 6, CARD_SIZE - 20),
        (CENTER_X - 40, CARD_SIZE - 28), (CENTER_X + 50, CARD_SIZE - 24),
        (CENTER_X + OPENING_HALF_WIDTH - 4, CARD_SIZE - 18), (CENTER_X + OPENING_HALF_WIDTH + 10, CARD_SIZE)], dtype=np.int32)
    cv2.fillPoly(layer, [lip_polygon], (58, 52, 46), cv2.LINE_AA)
    color_image[opening_mask > 0] = layer[opening_mask > 0]
    cv2.fillPoly(mask_image, [polygon], 255)
    cv2.polylines(color_image, [polygon[:-2]], False, INK_COLOR, 6, cv2.LINE_AA)
    cv2.polylines(mask_image, [polygon[:-2]], False, 255, 6)


def main():
    rng = np.random.default_rng(7)
    color_image = np.zeros((CARD_SIZE, CARD_SIZE, 3), np.uint8)
    mask_image = np.zeros((CARD_SIZE, CARD_SIZE), np.uint8)
    opening_outline = build_opening_outline(rng)
    blocks = build_blocks(opening_outline, rng)
    for polygon, outer_points in blocks:
        draw_block(color_image, mask_image, polygon, outer_points, rng)
    for polygon, outer_points in blocks:
        if polygon.mean(axis=0)[1] < 300:
            draw_moss(color_image, mask_image, outer_points, rng)
    draw_opening(color_image, mask_image, opening_outline, rng)
    alpha = np.where(mask_image > 127, 255, 0).astype(np.uint8)
    color_image[alpha == 0] = 0
    cv2.imwrite(OUTPUT_PATH, np.dstack([color_image, alpha]))
    if PREVIEW_PATH:
        background = np.zeros_like(color_image)
        background[:] = (56, 74, 88)
        weight = (alpha / 255.0)[:, :, None]
        cv2.imwrite(PREVIEW_PATH, (color_image * weight + background * (1 - weight)).astype(np.uint8))


if __name__ == "__main__":
    main()
