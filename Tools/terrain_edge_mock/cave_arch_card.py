"""Cave mouth card for Movable Cliffs (Edges2 recreation): 512x512 alpha-clipped RGBA.

A round dark opening framed by lumpy rounded stone blocks that follow the arch radially,
so the silhouette is a dome in a rock wall rather than a gabled door.

Usage: python cave_arch_card.py [preview_path]
"""
import os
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


MOUTH_OUTPUT_PATH = r"C:\Users\spenc\Documents\GitHub\Stitch_Punk\Assets\PaintedGround\Textures\Recreations\CaveMouth.png"
MOUTH_PREVIEW_PATH = os.path.join(os.path.dirname(os.path.abspath(__file__)), "previews", "cave_mouth_preview.png")
MOUTH_CENTER = (256.0, 300.0)
MOUTH_RADIUS_X = 112.0
MOUTH_RADIUS_Y = 100.0
MOUTH_FLOOR_Y = 410
MOUTH_HALO_WIDTH = 62.0
MOUTH_CORE_BGR = (12, 12, 14)
MOUTH_WALL_BGR = (22, 28, 35)
MOUTH_HALO_BGR = (38, 44, 50)
MOUTH_MOSS_BGR = (36, 74, 62)
MOUTH_MOSS_LIT_BGR = (58, 124, 110)
MOUTH_MOSS_INK_BGR = (18, 36, 30)
MOUTH_INK_BGR = (10, 10, 12)


def build_mouth_mask(rng):
    phases = rng.uniform(0, 6.28, 4)
    angles = np.linspace(0.0, 2.0 * math.pi, 120, endpoint=False)
    lumps = (0.13 * np.sin(angles * 2 + phases[0]) + 0.09 * np.sin(angles * 3 + phases[1])
             + 0.06 * np.sin(angles * 5 + phases[2]) + 0.04 * np.sin(angles * 9 + phases[3]))
    # lumpy asymmetric top: only the upper half takes the full lumps, plus a shoulder on one side
    upper = np.clip(np.sin(angles), 0.0, 1.0)
    radius_scale = 1.0 + lumps * (0.5 + 0.5 * upper) + 0.06 * np.cos(angles - 0.6) * upper
    points = np.stack([MOUTH_CENTER[0] + MOUTH_RADIUS_X * radius_scale * np.cos(angles),
                       np.minimum(MOUTH_CENTER[1] - MOUTH_RADIUS_Y * radius_scale * np.sin(angles), MOUTH_FLOOR_Y + 5.0 * np.sin(angles * 4))], axis=1)
    mask = np.zeros((CARD_SIZE, CARD_SIZE), np.uint8)
    cv2.fillPoly(mask, [points.astype(np.int32)], 255)
    return mask, points


def draw_mouth_moss(color_image, mask_image, points, rng):
    clump_count = 0
    for point_index in range(0, len(points), 2):
        point_x, point_y = points[point_index]
        if point_y > MOUTH_FLOOR_Y - 25 or rng.random() < 0.4:
            continue
        base_x = int(point_x + rng.uniform(-6, 6))
        base_y = int(point_y + rng.uniform(-8, 4))
        blobs = [(base_x + int(rng.uniform(-16, 16)), base_y + int(rng.uniform(-10, 8)), int(rng.uniform(6, 15))) for _blob in range(int(rng.integers(3, 6)))]
        for blob_x, blob_y, blob_radius in blobs:
            cv2.circle(color_image, (blob_x, blob_y), blob_radius + 2, MOUTH_MOSS_INK_BGR, -1, cv2.LINE_AA)
        for blob_x, blob_y, blob_radius in blobs:
            cv2.circle(color_image, (blob_x, blob_y), blob_radius, MOUTH_MOSS_BGR, -1, cv2.LINE_AA)
        for blob_x, blob_y, blob_radius in blobs:
            if rng.random() < 0.7:
                cv2.ellipse(color_image, (blob_x - 1, blob_y - blob_radius // 2), (max(blob_radius // 2, 2), max(blob_radius // 3, 2)), 0, 180, 360, MOUTH_MOSS_LIT_BGR, -1, cv2.LINE_AA)
            cv2.circle(mask_image, (blob_x, blob_y), blob_radius + 2, 255, -1)
        offset_x, offset_y = base_x, base_y
        clump_count += 1
        if point_y < MOUTH_CENTER[1] - 40 and rng.random() < 0.55:
            length = int(rng.uniform(16, 42))
            strand_end = (offset_x + int(rng.uniform(-4, 4)), offset_y + length)
            cv2.line(color_image, (offset_x, offset_y), strand_end, MOUTH_MOSS_INK_BGR, 5, cv2.LINE_AA)
            cv2.line(color_image, (offset_x, offset_y), strand_end, MOUTH_MOSS_BGR, 3, cv2.LINE_AA)
            cv2.line(mask_image, (offset_x, offset_y), strand_end, 255, 5)
    return clump_count


def build_mouth(rng):
    hole_mask, points = build_mouth_mask(rng)
    color_image = np.zeros((CARD_SIZE, CARD_SIZE, 3), np.uint8)
    mask_image = np.zeros((CARD_SIZE, CARD_SIZE), np.uint8)
    distance_outside = cv2.distanceTransform(255 - hole_mask, cv2.DIST_L2, 5)
    distance_inside = cv2.distanceTransform(hole_mask, cv2.DIST_L2, 5)
    halo_probability = np.clip(1.0 - distance_outside / MOUTH_HALO_WIDTH, 0.0, 1.0) ** 1.4
    halo_pixels = (rng.random((CARD_SIZE, CARD_SIZE)) < halo_probability) & (distance_outside > 0)
    halo_tone = rng.uniform(0.85, 1.12, (CARD_SIZE, CARD_SIZE, 1))
    color_image[halo_pixels] = (np.array(MOUTH_HALO_BGR, np.float32) * halo_tone)[halo_pixels].astype(np.uint8)
    mask_image[halo_pixels] = 255
    core_mix = np.clip((distance_inside - 8.0) / 26.0, 0.0, 1.0)[:, :, None]
    hole_color = np.array(MOUTH_WALL_BGR, np.float32) * (1 - core_mix) + np.array(MOUTH_CORE_BGR, np.float32) * core_mix
    color_image[hole_mask > 0] = hole_color.astype(np.uint8)[hole_mask > 0]
    mask_image[hole_mask > 0] = 255
    contour_points = points.astype(np.int32)
    segment_index = 0
    while segment_index < len(contour_points):
        run = int(rng.integers(5, 14))
        segment = contour_points[segment_index:segment_index + run + 1]
        if len(segment) > 1:
            cv2.polylines(color_image, [segment], False, MOUTH_INK_BGR, 4, cv2.LINE_AA)
        segment_index += run + int(rng.integers(0, 3))
    clump_count = draw_mouth_moss(color_image, mask_image, points, rng)
    alpha = np.where(mask_image > 127, 255, 0).astype(np.uint8)
    color_image[alpha == 0] = 0
    cv2.imwrite(MOUTH_OUTPUT_PATH, np.dstack([color_image, alpha]))
    background = np.zeros_like(color_image)
    background[:] = (70, 80, 90)
    weight = (alpha / 255.0)[:, :, None]
    os.makedirs(os.path.dirname(MOUTH_PREVIEW_PATH), exist_ok=True)
    cv2.imwrite(MOUTH_PREVIEW_PATH, (color_image * weight + background * (1 - weight)).astype(np.uint8))
    print("CaveMouth written, moss clumps %d" % clump_count)


def main():
    build_mouth(np.random.default_rng(23))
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
