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
MOUTH_PREVIEW_SMALL_PATH = os.path.join(os.path.dirname(os.path.abspath(__file__)), "previews", "cave_mouth_preview_170.png")
MOUTH_PREVIEW_BACKGROUND_RGB = (80, 70, 58)
MOUTH_CENTER_X = 256.0
MOUTH_FLOOR_Y = 420.0
MOUTH_TOP_Y = 165.0
MOUTH_HALF_WIDTH = 176.0
DOME_VERTEX_COUNT = 15


def rgb_to_bgr(rgb):
    return (rgb[2], rgb[1], rgb[0])


MOUTH_CORE_BGR = rgb_to_bgr((10, 8, 7))
MOUTH_MID_DARK_BGR = rgb_to_bgr((22, 18, 14))
MOUTH_RIM_BGR = rgb_to_bgr((35, 28, 22))
MOUTH_RIM_ROCK_BGR = rgb_to_bgr((47, 39, 31))
MOUTH_FLOOR_LIP_BGR = rgb_to_bgr((84, 72, 57))
MOUTH_BACKING_BGR = rgb_to_bgr((55, 48, 40))
ROCK_LIT_RGB = (125.0, 110.0, 92.0)
ROCK_MID_RGB = (90.0, 80.0, 66.0)
ROCK_SHADOW_RGB = (55.0, 48.0, 40.0)
MOUTH_MOSS_BGR = rgb_to_bgr((55, 68, 36))
MOUTH_MOSS_LIT_BGR = rgb_to_bgr((98, 112, 58))
MOUTH_MOSS_INK_BGR = rgb_to_bgr((18, 24, 12))
MOUTH_INK_BGR = rgb_to_bgr((14, 12, 12))


def shift_mask(mask, shift_x, shift_y):
    matrix = np.float32([[1, 0, shift_x], [0, 1, shift_y]])
    return cv2.warpAffine(mask, matrix, (CARD_SIZE, CARD_SIZE))


def filled_mask(polygon):
    mask = np.zeros((CARD_SIZE, CARD_SIZE), np.uint8)
    cv2.fillPoly(mask, [np.round(polygon).astype(np.int32)], 255)
    return mask


def build_mouth_opening_polygon(rng):
    height = MOUTH_FLOOR_Y - MOUTH_TOP_Y
    left_width = MOUTH_HALF_WIDTH * rng.uniform(0.95, 1.05)
    right_width = MOUTH_HALF_WIDTH * rng.uniform(0.95, 1.05)
    notch_indices = set(rng.choice(np.arange(2, DOME_VERTEX_COUNT - 2), 3, replace=False).tolist())
    dome = []
    for vertex_index, angle in enumerate(np.linspace(math.pi, 0.0, DOME_VERTEX_COUNT)):
        across = math.cos(angle)
        up = math.sin(angle)
        jitter = 1.0
        if 0 < vertex_index < DOME_VERTEX_COUNT - 1:
            jitter = 1.0 + rng.uniform(-0.08, 0.08)
            if vertex_index in notch_indices:
                jitter *= 0.9
        half_width = left_width if across < 0 else right_width
        dome.append((MOUTH_CENTER_X + half_width * math.copysign(abs(across) ** 0.75, across) * jitter,
                     MOUTH_FLOOR_Y - height * (abs(up) ** 0.8) * jitter))
    floor_points = []
    for fraction in (0.25, 0.5, 0.75):
        floor_x = dome[-1][0] + (dome[0][0] - dome[-1][0]) * fraction
        floor_points.append((floor_x, MOUTH_FLOOR_Y + rng.uniform(-6, 6)))
    return np.array(dome + floor_points, dtype=np.float32)


def scaled_ragged_copy(polygon, pivot, scale, rng, jitter):
    pivot_array = np.array(pivot, np.float32)
    factors = rng.uniform(1.0 - jitter, 1.0 + jitter, (len(polygon), 1)).astype(np.float32)
    return pivot_array + (polygon - pivot_array) * scale * factors


def draw_mouth_interior(color_image, hole_mask, opening, rng):
    height = MOUTH_FLOOR_Y - MOUTH_TOP_Y
    color_image[hole_mask > 0] = MOUTH_RIM_BGR
    mid_polygon = scaled_ragged_copy(opening, (MOUTH_CENTER_X, MOUTH_TOP_Y + 0.5 * height), 0.84, rng, 0.05)
    cv2.fillPoly(color_image, [np.round(mid_polygon).astype(np.int32)], MOUTH_MID_DARK_BGR)
    silhouette_layer = color_image.copy()
    silhouette_pivot = np.array((MOUTH_CENTER_X, MOUTH_TOP_Y + 0.55 * height), np.float32)
    for dome_index in (2, 4, 6, 8, 10, 12):
        if rng.random() < 0.25:
            continue
        anchor = silhouette_pivot + (opening[dome_index] - silhouette_pivot) * rng.uniform(0.8, 0.9)
        radius_x = rng.uniform(26, 40)
        radius_y = rng.uniform(22, 34)
        count = int(rng.integers(6, 9))
        angles = np.linspace(0, 2 * math.pi, count, endpoint=False)
        outline = np.stack([anchor[0] + radius_x * rng.uniform(0.75, 1.1, count) * np.cos(angles),
                            anchor[1] + radius_y * rng.uniform(0.75, 1.1, count) * np.sin(angles)], axis=1)
        cv2.fillPoly(silhouette_layer, [np.round(outline).astype(np.int32)], MOUTH_RIM_ROCK_BGR)
        cv2.polylines(silhouette_layer, [np.round(outline).astype(np.int32)], True, MOUTH_MID_DARK_BGR, 2)
    inside = (hole_mask > 0)[:, :, None]
    color_image[:] = np.where(inside, silhouette_layer, color_image)
    core_polygon = scaled_ragged_copy(opening, (MOUTH_CENTER_X, MOUTH_TOP_Y + 0.3 * height), 0.6, rng, 0.08)
    cv2.fillPoly(color_image, [np.round(core_polygon).astype(np.int32)], MOUTH_CORE_BGR)
    lip_top = []
    for lip_x in np.linspace(MOUTH_CENTER_X - 190, MOUTH_CENTER_X + 190, 14):
        lip_top.append((lip_x, MOUTH_FLOOR_Y - rng.uniform(8, 17)))
    lip_polygon = np.array(lip_top + [(MOUTH_CENTER_X + 190, MOUTH_FLOOR_Y + 10), (MOUTH_CENTER_X - 190, MOUTH_FLOOR_Y + 10)], np.float32)
    lip_mask = cv2.bitwise_and(filled_mask(lip_polygon), hole_mask)
    color_image[lip_mask > 0] = MOUTH_FLOOR_LIP_BGR
    shadow_under_lip = cv2.bitwise_and(shift_mask(lip_mask, 0, -5), cv2.bitwise_not(lip_mask))
    color_image[cv2.bitwise_and(shadow_under_lip, hole_mask) > 0] = MOUTH_MID_DARK_BGR


def draw_framing_rock(color_image, center_x, center_y, radius_x, radius_y, rng):
    count = int(rng.integers(9, 13))
    angles = np.linspace(0, 2 * math.pi, count, endpoint=False) + rng.uniform(0, 0.5)
    radii = rng.uniform(0.82, 1.08, count)
    outline = np.stack([center_x + radius_x * radii * np.cos(angles), center_y + radius_y * radii * np.sin(angles)], axis=1)
    rounded = cv2.GaussianBlur(filled_mask(outline), (0, 0), 6.0)
    mask = np.where(rounded > 127, 255, 0).astype(np.uint8)
    lit_crescent = cv2.bitwise_and(mask, cv2.bitwise_not(shift_mask(mask, 0.12 * radius_x, 0.2 * radius_y)))
    shadow_crescent = cv2.bitwise_and(mask, cv2.bitwise_not(shift_mask(mask, -0.1 * radius_x, -0.18 * radius_y)))
    tone = rng.uniform(0.94, 1.06)
    color_image[mask > 0] = rgb_to_bgr(np.array(ROCK_MID_RGB) * tone)
    color_image[lit_crescent > 0] = rgb_to_bgr(np.array(ROCK_LIT_RGB) * tone)
    color_image[shadow_crescent > 0] = rgb_to_bgr(np.array(ROCK_SHADOW_RGB) * tone)
    contours, _hierarchy = cv2.findContours(mask, cv2.RETR_EXTERNAL, cv2.CHAIN_APPROX_NONE)
    cv2.polylines(color_image, contours, True, MOUTH_INK_BGR, int(rng.integers(3, 5)), cv2.LINE_8)
    return mask


def draw_moss_clump(color_image, moss_mask, anchor_x, anchor_y, rng):
    blobs = [(int(anchor_x + rng.uniform(-24, 24)), int(anchor_y + rng.uniform(-7, 5)), int(rng.uniform(8, 15)))
             for _blob in range(int(rng.integers(4, 7)))]
    for blob_x, blob_y, blob_radius in blobs:
        cv2.circle(color_image, (blob_x, blob_y), blob_radius + 3, MOUTH_MOSS_INK_BGR, -1, cv2.LINE_8)
        cv2.circle(moss_mask, (blob_x, blob_y), blob_radius + 3, 255, -1)
    for blob_x, blob_y, blob_radius in blobs:
        cv2.circle(color_image, (blob_x, blob_y), blob_radius, MOUTH_MOSS_BGR, -1, cv2.LINE_8)
    for blob_x, blob_y, blob_radius in blobs:
        cv2.ellipse(color_image, (blob_x - 1, blob_y - blob_radius // 3), (max(blob_radius * 2 // 3, 3), max(blob_radius // 2, 3)), 0, 190, 350, MOUTH_MOSS_LIT_BGR, -1, cv2.LINE_8)


def draw_hanging_strands(color_image, moss_mask, opening, rng):
    strand_count = 0
    for dome_index in range(3, 12):
        if rng.random() < 0.4:
            continue
        start_x = int(opening[dome_index][0] + rng.uniform(-6, 6))
        start_y = int(opening[dome_index][1] + 4)
        length = int(rng.uniform(16, 42))
        sway = int(rng.uniform(-6, 6))
        path = np.array([(start_x, start_y), (start_x + sway, start_y + length // 2), (start_x + sway // 2, start_y + length)], np.int32)
        cv2.polylines(color_image, [path], False, MOUTH_MOSS_INK_BGR, 6, cv2.LINE_8)
        cv2.polylines(moss_mask, [path], False, 255, 6, cv2.LINE_8)
        cv2.polylines(color_image, [path], False, MOUTH_MOSS_BGR, 3, cv2.LINE_8)
        cv2.circle(color_image, (path[-1][0], path[-1][1]), 4, MOUTH_MOSS_LIT_BGR, -1, cv2.LINE_8)
        strand_count += 1
    return strand_count


def build_mouth(rng):
    opening = build_mouth_opening_polygon(rng)
    hole_mask = filled_mask(opening)
    color_image = np.zeros((CARD_SIZE, CARD_SIZE, 3), np.uint8)
    moss_mask = np.zeros((CARD_SIZE, CARD_SIZE), np.uint8)
    rock_body_mask = np.zeros((CARD_SIZE, CARD_SIZE), np.uint8)
    alpha_mask = np.zeros((CARD_SIZE, CARD_SIZE), np.uint8)

    backing_mask = cv2.dilate(hole_mask, cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (21, 21)))
    color_image[backing_mask > 0] = MOUTH_BACKING_BGR
    alpha_mask |= backing_mask
    draw_mouth_interior(color_image, hole_mask, opening, rng)
    cv2.polylines(color_image, [np.round(opening).astype(np.int32)], True, MOUTH_INK_BGR, 4, cv2.LINE_8)

    pivot = np.array((MOUTH_CENTER_X, MOUTH_TOP_Y + 0.5 * (MOUTH_FLOOR_Y - MOUTH_TOP_Y)), np.float32)
    rock_specs = []
    for dome_index in (2, 4, 6, 8, 10, 12):
        radius_x = rng.uniform(36, 50)
        radius_y = radius_x * rng.uniform(0.75, 0.92)
        outward = opening[dome_index] - pivot
        outward /= np.linalg.norm(outward)
        centre = opening[dome_index] + outward * radius_y * 0.8
        rock_specs.append((centre[0], centre[1], radius_x, radius_y))
    for side_sign, dome_index in ((-1.0, 0), (1.0, DOME_VERTEX_COUNT - 1)):
        radius_x = rng.uniform(60, 72)
        radius_y = rng.uniform(46, 54)
        rock_specs.append((opening[dome_index][0] + side_sign * 14.0, MOUTH_FLOOR_Y - 18.0, radius_x, radius_y))
    mossy_rock_count = 0
    for center_x, center_y, radius_x, radius_y in rock_specs:
        mask = draw_framing_rock(color_image, center_x, center_y, radius_x, radius_y, rng)
        rock_body_mask |= cv2.erode(mask, np.ones((7, 7), np.uint8))
        alpha_mask |= cv2.dilate(mask, np.ones((3, 3), np.uint8))
        if center_y < MOUTH_FLOOR_Y - 120 and rng.random() < 0.9:
            draw_moss_clump(color_image, moss_mask, center_x + rng.uniform(-0.3, 0.3) * radius_x, center_y - radius_y * 0.8, rng)
            mossy_rock_count += 1
    strand_count = draw_hanging_strands(color_image, moss_mask, opening, rng)
    alpha_mask |= moss_mask
    alpha = np.where(alpha_mask > 127, 255, 0).astype(np.uint8)
    color_image[alpha == 0] = 0
    cv2.imwrite(MOUTH_OUTPUT_PATH, np.dstack([color_image, alpha]))

    background = np.zeros_like(color_image)
    background[:] = rgb_to_bgr(MOUTH_PREVIEW_BACKGROUND_RGB)
    weight = (alpha / 255.0)[:, :, None]
    preview = (color_image * weight + background * (1 - weight)).astype(np.uint8)
    os.makedirs(os.path.dirname(MOUTH_PREVIEW_PATH), exist_ok=True)
    cv2.imwrite(MOUTH_PREVIEW_PATH, preview)
    cv2.imwrite(MOUTH_PREVIEW_SMALL_PATH, cv2.resize(preview, (170, 170), interpolation=cv2.INTER_AREA))

    interior_pixels = (hole_mask > 0) & (rock_body_mask == 0) & (moss_mask == 0)
    rock_pixels = (rock_body_mask > 0) & (moss_mask == 0)
    interior_mean = color_image[interior_pixels].mean(axis=0)[::-1]
    rock_mean = color_image[rock_pixels].mean(axis=0)[::-1]
    print("CaveMouth written: rocks %d, mossy rocks %d, strands %d" % (len(rock_specs), mossy_rock_count, strand_count))
    print("opening interior mean rgb %s, frame rock mean rgb %s" % (np.round(interior_mean, 1), np.round(rock_mean, 1)))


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
