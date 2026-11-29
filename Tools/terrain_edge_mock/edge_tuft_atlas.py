"""Placeholder edge tuft atlases (RGBA), 1024x512, 4x2 cells of 256 px.

Top row hangs from the cell's top edge (rim tufts); bottom row rises from the bottom edge (foot tufts).
Flat 2-3 tones per element plus a dark ink outline. Deterministic.
Usage: python edge_tuft_atlas.py
"""
import math
import os
import numpy as np
import cv2

CELL = 256
SUPER = 4
BIG = CELL * SUPER
MARGIN = 10
INK = (28, 24, 26)
OUTPUT_DIRECTORY = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..",
                                "Assets", "PaintedGround", "Textures", "Tufts")

PALETTES = {
    "Snow": dict(seed=101, kind="drape", light=(235, 238, 245), base=(190, 202, 222), shadow=(128, 146, 182)),
    "FrostGrass": dict(seed=202, kind="blades", light=(182, 202, 212), base=(120, 148, 166), shadow=(76, 102, 124)),
    "ForestGrass": dict(seed=303, kind="blades", light=(126, 130, 70), base=(86, 94, 52), shadow=(54, 62, 38)),
    "Moss": dict(seed=404, kind="blades", light=(142, 162, 114), base=(104, 128, 92), shadow=(66, 88, 64)),
}


def shift_mask(mask, shift_x, shift_y):
    result = np.zeros_like(mask)
    height, width = mask.shape
    source_y = slice(max(0, -shift_y), min(height, height - shift_y))
    target_y = slice(max(0, shift_y), min(height, height + shift_y))
    source_x = slice(max(0, -shift_x), min(width, width - shift_x))
    target_x = slice(max(0, shift_x), min(width, width + shift_x))
    result[target_y, target_x] = mask[source_y, source_x]
    return result


def blade_polygon(base_x, base_width, length, lean, bend):
    left_edge, right_edge = [], []
    for step in range(25):
        along = step / 24.0
        centre_x = base_x + lean * along ** 1.6 + bend * math.sin(along * math.pi)
        half_width = 0.5 * base_width * (1.0 - along) ** 0.5
        row = -20.0 + (length + 20.0) * along
        left_edge.append((centre_x - half_width, row))
        right_edge.append((centre_x + half_width, row))
    return np.array(left_edge + right_edge[::-1], dtype=np.float32)


def lump_polygon(centre_x, centre_y, radius_x, radius_y, rng, reach_anchor=False):
    phase = rng.uniform(0, 6.28)
    wobble = rng.uniform(0.04, 0.09)
    points = [(centre_x + radius_x, -20.0), (centre_x - radius_x, -20.0)] if reach_anchor else []
    for step in range(41):
        angle = (step / 40.0 * math.pi) if reach_anchor else (step / 40.0 * 2.0 * math.pi)
        if reach_anchor:
            angle = math.pi - angle
        scale = 1.0 + wobble * math.sin(3.0 * angle + phase)
        points.append((centre_x + math.cos(angle) * radius_x * scale, centre_y + math.sin(angle) * radius_y * scale))
    return np.array(points, dtype=np.float32)


def base_mass_polygon(span_left, span_right, depth, rng):
    top = [(span_left, -20.0), (span_right, -20.0)]
    bottom = []
    columns = np.linspace(span_right, span_left, 12)
    for column in columns:
        bottom.append((column, depth * rng.uniform(0.55, 1.0)))
    return np.array(top + bottom, dtype=np.float32)


def build_element_list(palette, rng):
    span_width = rng.uniform(0.62, 0.9) * CELL
    span_left = rng.uniform(MARGIN, CELL - MARGIN - span_width)
    span_right = span_left + span_width
    span_left += 0.0
    elements = [base_mass_polygon(span_left + 4, span_right - 4, rng.uniform(0.12, 0.2) * CELL, rng)]
    if palette["kind"] == "lumps":
        count = int(rng.integers(4, 7))
        centres = np.linspace(span_left + 22, span_right - 22, count) + rng.uniform(-8, 8, count)
        for centre_x in centres:
            bottom = rng.uniform(0.3, 0.9) * CELL
            radius_y = float(np.clip(bottom * rng.uniform(0.4, 0.6), 22.0, 56.0))
            radius_x = rng.uniform(22.0, 38.0)
            elements.append(lump_polygon(centre_x, bottom - radius_y, radius_x, radius_y, rng, True))
            if rng.random() < 0.45:
                drip_radius = rng.uniform(6.0, 10.0)
                drip_bottom = min(bottom + rng.uniform(10.0, 26.0), CELL - MARGIN - 4)
                elements.append(lump_polygon(centre_x + rng.uniform(-8, 8), drip_bottom - drip_radius,
                                             drip_radius, drip_radius * 1.4, rng))
    else:
        count = int(rng.integers(7, 12))
        centres = np.linspace(span_left + 12, span_right - 12, count) + rng.uniform(-9, 9, count)
        for centre_x in centres:
            length = rng.uniform(0.3, 0.9) * CELL
            lean = rng.uniform(-26.0, 26.0)
            width = rng.uniform(24.0, 44.0)
            elements.append(blade_polygon(centre_x, width, min(length, CELL - MARGIN - 4), lean, rng.uniform(-8, 8)))
    return elements


def render_tuft(palette, rng, rising):
    colour = np.empty((BIG, BIG, 3), dtype=np.uint8)
    colour[:] = INK
    alpha = np.zeros((BIG, BIG), dtype=np.uint8)
    elements = build_element_list(palette, rng)
    order = [0] + list(rng.permutation(np.arange(1, len(elements))) + 0)
    band = int(0.13 * BIG)
    for index in order:
        polygon = elements[index] * SUPER
        if rising:
            polygon = polygon.copy()
            polygon[:, 1] = BIG - polygon[:, 1]
        points = polygon.astype(np.int32)
        element_mask = np.zeros((BIG, BIG), dtype=np.uint8)
        cv2.fillPoly(element_mask, [points], 1, lineType=cv2.LINE_AA)
        element_mask = (element_mask > 0).astype(np.uint8)
        if rising:
            shadow = element_mask & (1 - shift_mask(element_mask, -band, 0))
        else:
            shadow = element_mask & (1 - shift_mask(element_mask, 0, -band))
        lit = element_mask & (1 - shadow) & (1 - shift_mask(element_mask, band, band))
        for tone_mask, tone in ((element_mask, palette["base"]), (shadow, palette["shadow"]), (lit, palette["light"])):
            colour[tone_mask > 0] = tone
        cv2.polylines(colour, [points], True, INK, thickness=SUPER * 3, lineType=cv2.LINE_AA)
        cv2.fillPoly(alpha, [points], 255)
        cv2.polylines(alpha, [points], True, 255, thickness=SUPER * 3, lineType=cv2.LINE_AA)
    colour = cv2.resize(colour, (CELL, CELL), interpolation=cv2.INTER_AREA)
    alpha = cv2.resize(alpha, (CELL, CELL), interpolation=cv2.INTER_AREA)
    alpha[:, :MARGIN // 2] = 0
    alpha[:, -MARGIN // 2:] = 0
    return np.dstack([colour, alpha])


def mass_bottom_at(column, lumps):
    bottom = 0.0
    for centre_x, centre_y, radius_x, radius_y in lumps:
        if abs(column - centre_x) < radius_x:
            ratio = (column - centre_x) / radius_x
            bottom = max(bottom, centre_y + radius_y * math.sqrt(max(0.0, 1.0 - ratio * ratio)))
    return bottom


def build_drape_elements(rng):
    span_width = rng.uniform(0.7, 0.9) * CELL
    span_left = rng.uniform(MARGIN, CELL - MARGIN - span_width)
    span_right = span_left + span_width
    elements = [base_mass_polygon(span_left + 4, span_right - 4, rng.uniform(0.28, 0.4) * CELL, rng)]
    lumps = []
    count = int(rng.integers(3, 9))
    centres = np.linspace(span_left + 30, span_right - 30, count) + rng.uniform(-10, 10, count)
    for centre_x in centres:
        bottom = rng.uniform(0.4, 0.78) * CELL
        radius_y = float(rng.uniform(34.0, 64.0))
        radius_x = float(rng.uniform(34.0, 56.0))
        lumps.append((centre_x, bottom - radius_y, radius_x, radius_y))
        elements.append(lump_polygon(centre_x, bottom - radius_y, radius_x, radius_y, rng, True))
    for _ in range(int(rng.integers(2, 6))):
        drip_x = rng.uniform(span_left + 18, span_right - 18)
        local_bottom = mass_bottom_at(drip_x, lumps)
        if local_bottom <= 0.0:
            continue
        drip_bottom = min(local_bottom + rng.uniform(8.0, 46.0), CELL - MARGIN - 4)
        drip_top = local_bottom - 14.0
        drip_radius_y = 0.5 * (drip_bottom - drip_top)
        drip_radius_x = rng.uniform(7.0, 13.0)
        elements.append(lump_polygon(drip_x, drip_top + drip_radius_y, drip_radius_x, drip_radius_y, rng))
    return elements


def render_drape(palette, rng, rising):
    colour = np.zeros((BIG, BIG, 3), dtype=np.uint8)
    union = np.zeros((BIG, BIG), dtype=np.uint8)
    elements = build_drape_elements(rng)
    order = [0] + list(rng.permutation(np.arange(1, len(elements))) + 0)
    band = int(0.15 * BIG)
    for index in order:
        polygon = elements[index] * SUPER
        if rising:
            polygon = polygon.copy()
            polygon[:, 1] = BIG - polygon[:, 1]
        element_mask = np.zeros((BIG, BIG), dtype=np.uint8)
        cv2.fillPoly(element_mask, [polygon.astype(np.int32)], 1)
        if rising:
            shadow = element_mask & (1 - shift_mask(element_mask, -band, 0))
        else:
            shadow = element_mask & (1 - shift_mask(element_mask, 0, -band))
        colour[element_mask > 0] = palette["light"]
        colour[shadow > 0] = palette["base"]
        union |= element_mask
    thick = SUPER * 2
    free_edge = union & (1 - shift_mask(union, 0, thick if rising else -thick))
    free_edge[BIG - thick:, :] = 0 if not rising else free_edge[BIG - thick:, :]
    colour[free_edge > 0] = INK
    alpha = union * 255
    colour = cv2.resize(colour, (CELL, CELL), interpolation=cv2.INTER_AREA)
    alpha = cv2.resize(alpha.astype(np.uint8), (CELL, CELL), interpolation=cv2.INTER_AREA)
    alpha[:, :MARGIN // 2] = 0
    alpha[:, -MARGIN // 2:] = 0
    return np.dstack([colour, alpha])


def build_atlas(name):
    palette = PALETTES[name]
    rng = np.random.default_rng(palette["seed"])
    atlas = np.zeros((CELL * 2, CELL * 4, 4), dtype=np.uint8)
    for row in range(2):
        for column in range(4):
            atlas[row * CELL:(row + 1) * CELL, column * CELL:(column + 1) * CELL] = (render_drape if palette["kind"] == "drape" else render_tuft)(palette, rng, row == 1)
    return atlas


def main():
    os.makedirs(OUTPUT_DIRECTORY, exist_ok=True)
    for name in PALETTES:
        path = os.path.normpath(os.path.join(OUTPUT_DIRECTORY, "EdgeTufts_" + name + ".png"))
        rgba = build_atlas(name)
        cv2.imwrite(path, cv2.cvtColor(rgba, cv2.COLOR_RGBA2BGRA))
        print(path)


if __name__ == "__main__":
    main()
