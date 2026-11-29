"""Cave mouth card for Movable Cliffs (Edges2 recreation): 512x512 alpha-clipped RGBA.

A round dark opening framed by lumpy rounded stone blocks that follow the arch radially,
so the silhouette is a dome in a rock wall rather than a gabled door.

Usage: python cave_arch_card.py [preview_path]
"""
import math
import sys

import cv2
import numpy as np

CARD_SIZE = 512
OUTPUT_PATH = r"C:\Users\spenc\Documents\GitHub\Stitch_Punk\Assets\PaintedGround\Textures\Recreations\CaveArch.png"
PREVIEW_PATH = sys.argv[1] if len(sys.argv) > 1 else None
CENTER_X = 256.0
SPRING_Y = 385.0
OPENING_RADIUS_X = 150.0
OPENING_RADIUS_Y = 150.0
STONE_RGB = (105.0, 95.0, 88.0)
INK_BGR = (28, 26, 30)
CREVICE_BGR = (30, 26, 28)
OPENING_RGB = (22.0, 20.0, 24.0)
ARCH_BLOCK_COUNT = 7
ARCH_SAMPLES = 14


def arch_point(angle, extra_radius, wobble=0.0):
    radius_x = OPENING_RADIUS_X + extra_radius + wobble
    radius_y = OPENING_RADIUS_Y + extra_radius + wobble
    return (CENTER_X + radius_x * math.cos(angle), SPRING_Y - radius_y * math.sin(angle))


def build_arch_block(angle_start, angle_end, rng):
    thickness_start = rng.uniform(58, 90)
    thickness_end = rng.uniform(58, 90)
    angles = np.linspace(angle_start, angle_end, ARCH_SAMPLES)
    inner = [arch_point(angle, -6.0) for angle in angles]
    outer = []
    for sample_index, angle in enumerate(angles):
        mix = sample_index / (ARCH_SAMPLES - 1)
        outer.append(arch_point(angle, thickness_start * (1 - mix) + thickness_end * mix))
    return np.array(inner + outer[::-1], dtype=np.float32), min(thickness_start, thickness_end)


def build_leg_block(side_sign, top_y, bottom_y, rng):
    thickness = rng.uniform(62, 92)
    inner_x = CENTER_X + side_sign * (OPENING_RADIUS_X - 6.0)
    outer_x = CENTER_X + side_sign * (OPENING_RADIUS_X + thickness)
    lean = rng.uniform(-6, 6)
    polygon = [(inner_x, top_y), (outer_x + lean, top_y), (outer_x - lean, bottom_y), (inner_x, bottom_y)]
    return np.array(polygon, dtype=np.float32), thickness


def build_blocks(rng):
    blocks = []
    weights = rng.uniform(0.75, 1.4, ARCH_BLOCK_COUNT)
    boundaries = math.pi - np.concatenate([[0.0], np.cumsum(weights) / weights.sum()]) * math.pi
    overlap = 0.045
    for block_index in range(ARCH_BLOCK_COUNT):
        start = boundaries[block_index] + (overlap if block_index > 0 else 0.03)
        end = boundaries[block_index + 1] - (overlap if block_index < ARCH_BLOCK_COUNT - 1 else 0.03)
        blocks.append(build_arch_block(start, end, rng))
    for side_sign in (-1.0, 1.0):
        split_y = SPRING_Y + rng.uniform(55, 80)
        blocks.append(build_leg_block(side_sign, SPRING_Y - 20, split_y + 8, rng))
        blocks.append(build_leg_block(side_sign, split_y - 8, CARD_SIZE + 12, rng))
    return blocks


def rounded_mask_from_polygon(polygon, min_thickness, rng):
    raw_mask = np.zeros((CARD_SIZE, CARD_SIZE), np.uint8)
    cv2.fillPoly(raw_mask, [polygon.astype(np.int32)], 255)
    diameter = int(min_thickness * rng.uniform(0.6, 0.8)) | 1
    kernel = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (diameter, diameter))
    return cv2.morphologyEx(raw_mask, cv2.MORPH_OPEN, kernel)


def paint_stone(color_image, rounded, rng):
    rows = np.nonzero(rounded.any(axis=1))[0]
    if rows.size == 0:
        return
    tone = rng.uniform(0.92, 1.08)
    fill = np.array([STONE_RGB[2], STONE_RGB[1], STONE_RGB[0]], np.float32) * tone
    row_grid = np.arange(CARD_SIZE, dtype=np.float32)[:, None]
    along = np.clip((row_grid - rows[0]) / max(rows[-1] - rows[0], 1), 0.0, 1.0)
    shade = 1.0 + 0.08 * np.clip(1.0 - along * 4.0, 0.0, 1.0)
    layer = fill[None, None, :] * shade[:, :, None] * np.ones((1, CARD_SIZE, 1), np.float32)
    soft = cv2.GaussianBlur(rounded, (0, 0), 0.8).astype(np.float32)[:, :, None] / 255.0
    color_image[:] = (color_image * (1.0 - soft) + layer * soft).astype(np.uint8)
    contours, _hierarchy = cv2.findContours(rounded, cv2.RETR_EXTERNAL, cv2.CHAIN_APPROX_NONE)
    ink_width = int(rng.integers(3, 6))
    for contour in contours:
        cv2.polylines(color_image, [contour], True, INK_BGR, ink_width, cv2.LINE_AA)


def build_opening_polygon(rng):
    phase = rng.uniform(0, 6.28)
    points = [(CENTER_X - OPENING_RADIUS_X + 3, CARD_SIZE + 4)]
    for angle in np.linspace(math.pi, 0.0, 22):
        points.append(arch_point(angle, 0.0, 7.0 * math.sin(angle * 2.3 + phase)))
    points.append((CENTER_X + OPENING_RADIUS_X - 3, CARD_SIZE + 4))
    return np.array(points, dtype=np.float32)


def draw_opening(color_image, polygon):
    opening_mask = np.zeros((CARD_SIZE, CARD_SIZE), np.uint8)
    cv2.fillPoly(opening_mask, [polygon.astype(np.int32)], 255)
    top_y = SPRING_Y - OPENING_RADIUS_Y
    row_grid = np.arange(CARD_SIZE, dtype=np.float32)[:, None, None]
    gradient = 1.0 + 0.4 * np.clip((row_grid - top_y) / (CARD_SIZE - top_y), 0.0, 1.0)
    base = np.array([OPENING_RGB[2], OPENING_RGB[1], OPENING_RGB[0]], np.float32)
    layer = base[None, None, :] * gradient * np.ones((1, CARD_SIZE, 1), np.float32)
    color_image[opening_mask > 0] = layer.astype(np.uint8)[opening_mask > 0]
    cv2.polylines(color_image, [polygon.astype(np.int32)[1:-1]], False, INK_BGR, 5, cv2.LINE_AA)
    return opening_mask


def draw_rubble(color_image, mask_image, rng):
    for side_sign in (-1.0, 1.0):
        for stone_index in range(int(rng.integers(1, 3)) + 1):
            width = rng.uniform(34, 56)
            height = rng.uniform(22, 34)
            centre_x = CENTER_X + side_sign * (OPENING_RADIUS_X + 70 + stone_index * rng.uniform(50, 66) + rng.uniform(-8, 8))
            centre_y = CARD_SIZE - height * 0.5 + rng.uniform(-2, 6)
            stone = np.zeros((CARD_SIZE, CARD_SIZE), np.uint8)
            cv2.ellipse(stone, (int(centre_x), int(centre_y)), (int(width * 0.5), int(height * 0.5)), rng.uniform(-8, 8), 0, 360, 255, -1, cv2.LINE_AA)
            paint_stone(color_image, stone, rng)
            mask_image[stone > 0] = 255


def main():
    rng = np.random.default_rng(11)
    color_image = np.zeros((CARD_SIZE, CARD_SIZE, 3), np.uint8)
    mask_image = np.zeros((CARD_SIZE, CARD_SIZE), np.uint8)
    rounded_blocks = []
    for polygon, min_thickness in build_blocks(rng):
        rounded_blocks.append(rounded_mask_from_polygon(polygon, min_thickness, rng))
    union = np.zeros_like(mask_image)
    for rounded in rounded_blocks:
        union = np.maximum(union, cv2.dilate(rounded, cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (9, 9))))
    crevice = cv2.morphologyEx(union, cv2.MORPH_CLOSE, cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (25, 25)))
    color_image[crevice > 0] = CREVICE_BGR
    mask_image[crevice > 0] = 255
    for rounded in rounded_blocks:
        paint_stone(color_image, rounded, rng)
        mask_image[rounded > 0] = 255
    opening_polygon = build_opening_polygon(rng)
    opening_mask = draw_opening(color_image, opening_polygon)
    mask_image[opening_mask > 0] = 255
    draw_rubble(color_image, mask_image, rng)
    alpha = np.where(mask_image > 127, 255, 0).astype(np.uint8)
    color_image[alpha == 0] = 0
    cv2.imwrite(OUTPUT_PATH, np.dstack([color_image, alpha]))
    if PREVIEW_PATH:
        background = np.zeros_like(color_image)
        background[:] = (45, 60, 60)
        weight = (alpha / 255.0)[:, :, None]
        cv2.imwrite(PREVIEW_PATH, (color_image * weight + background * (1 - weight)).astype(np.uint8))


if __name__ == "__main__":
    main()
