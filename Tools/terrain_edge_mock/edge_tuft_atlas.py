"""Placeholder edge tuft atlases (RGBA), 1024x512, 4x2 cells of 256 px.

Top row hangs from the cell's top edge (rim tufts); bottom row rises from the bottom edge (foot tufts).
Flat 2-3 tones per element plus a dark ink outline. Deterministic.
Usage: python edge_tuft_atlas.py
"""
import math
import os
import sys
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
    "ForestGrass": dict(seed=303, kind="blades", cap=True, light=(126, 130, 70), base=(86, 94, 52), shadow=(54, 62, 38)),
    "Moss": dict(seed=404, kind="blades", light=(142, 162, 114), base=(104, 128, 92), shadow=(66, 88, 64)),
    "MossCap": dict(seed=606, kind="blades", cap=True, drape_moss=True, light=(96, 108, 70), base=(62, 74, 50), shadow=(36, 44, 32)),
    "SnowPiles": dict(seed=505, kind="piles", light=(235, 238, 245), base=(190, 202, 222), shadow=(128, 146, 182)),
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


SNOW_VARIANTS = [(0.34, 0.8), (0.78, 1.2), (0.5, 0.95), (0.62, 1.05)]
PILE_HEIGHT_FRACTIONS = [0.28, 0.5, 0.75, 0.95]
PILE_BLADE_COLOUR = (120, 148, 166)
PILE_BLADE_OUTLINE = (76, 102, 124)


def flip_for_rising(centre_y, rising):
    return CELL - centre_y if rising else centre_y


def smooth_noise(rng, grid_size, amplitude):
    coarse = rng.uniform(-1.0, 1.0, (grid_size, grid_size)).astype(np.float32)
    return cv2.resize(coarse, (BIG, BIG), interpolation=cv2.INTER_CUBIC) * amplitude


def build_union_mask(smudges, rising, rng):
    mask = np.zeros((BIG, BIG), dtype=np.uint8)
    for centre_x, centre_y, radius_x, radius_y in smudges:
        centre = (int(round(centre_x * SUPER)), int(round(flip_for_rising(centre_y, rising) * SUPER)))
        axes = (max(1, int(radius_x * SUPER)), max(1, int(radius_y * SUPER)))
        cv2.ellipse(mask, centre, axes, 0, 0, 360, 255, -1, cv2.LINE_AA)
    mask_float = mask.astype(np.float32) / 255.0
    grid_x, grid_y = np.meshgrid(np.arange(BIG, dtype=np.float32), np.arange(BIG, dtype=np.float32))
    displace_x = smooth_noise(rng, 14, 5.0 * SUPER) + smooth_noise(rng, 40, 1.0 * SUPER)
    displace_y = smooth_noise(rng, 14, 5.0 * SUPER) + smooth_noise(rng, 40, 1.0 * SUPER)
    displaced = cv2.remap(mask_float, grid_x + displace_x, grid_y + displace_y, cv2.INTER_LINEAR, borderMode=cv2.BORDER_REPLICATE)
    return cv2.GaussianBlur(displaced, (0, 0), 1.6 * SUPER)


def shade_union_body(soft_mask, palette, rng):
    pad = 64 * SUPER
    padded = cv2.copyMakeBorder(soft_mask, pad, pad, 0, 0, cv2.BORDER_REPLICATE)
    binary = (padded > 0.5).astype(np.uint8)
    distance = cv2.distanceTransform(binary, cv2.DIST_L2, 5)
    blurred = cv2.GaussianBlur(padded, (0, 0), 10 * SUPER)
    gradient_x = cv2.Sobel(blurred, cv2.CV_32F, 1, 0, ksize=3) / 8.0
    gradient_y = cv2.Sobel(blurred, cv2.CV_32F, 0, 1, ksize=3) / 8.0
    facing_light = (gradient_x + gradient_y) * (0.7071 * 2.5 * 10 * SUPER)
    facing_light = np.clip(facing_light, -1.0, 1.0)  # outward normal = -gradient, light from top-left
    edge_proximity = np.clip(1.0 - distance / (26.0 * SUPER), 0.0, 1.0)
    shadow_amount = np.clip(-facing_light, 0.0, 1.0) * edge_proximity ** 0.8
    # lit = outward normal points toward the light; gradient points inward, so lit is the negative of facing_light
    highlight_amount = np.clip(facing_light, 0.0, 1.0)
    highlight_amount = highlight_amount * (1.0 - 0.5 * edge_proximity)
    shadow_amount = cv2.GaussianBlur(shadow_amount.astype(np.float32), (0, 0), 3 * SUPER)
    highlight_amount = cv2.GaussianBlur(highlight_amount.astype(np.float32), (0, 0), 4 * SUPER)
    base = np.array(palette["base"], dtype=np.float32)
    light = np.array(palette["light"], dtype=np.float32)
    shadow = np.array(palette["shadow"], dtype=np.float32)
    colour = base + (light - base) * 0.62
    colour = colour[None, None, :] + (light - colour)[None, None, :] * highlight_amount[..., None] * 0.9
    colour = colour + (shadow[None, None, :] - colour) * np.clip(shadow_amount * 0.95, 0.0, 1.0)[..., None]
    swirl_layer = np.zeros(padded.shape, dtype=np.float32)
    candidate_rows, candidate_columns = np.nonzero(distance > 24.0 * SUPER)
    if len(candidate_rows) > 0:
        for _ in range(int(rng.integers(1, 4))):
            pick = int(rng.integers(0, len(candidate_rows)))
            radius = int(min(distance[candidate_rows[pick], candidate_columns[pick]] * rng.uniform(0.5, 0.8), 34 * SUPER))
            start_angle = float(rng.uniform(150, 240))
            cv2.ellipse(swirl_layer, (int(candidate_columns[pick]), int(candidate_rows[pick])), (radius, int(radius * 0.7)), 0,
                        start_angle, start_angle + float(rng.uniform(70, 120)), 1.0, 2 * SUPER, cv2.LINE_AA)
    swirl_layer = cv2.GaussianBlur(swirl_layer, (0, 0), 1.5 * SUPER) * (padded > 0.5)
    swirl_colour = base * 0.9 + shadow * 0.1
    colour = colour + (swirl_colour[None, None, :] - colour) * np.clip(swirl_layer * 0.7, 0.0, 1.0)[..., None]
    bottom_edge = (binary > 0) & ~(shift_mask(binary, 0, -3 * SUPER) > 0)
    outline = cv2.GaussianBlur(bottom_edge.astype(np.float32), (0, 0), 1.2 * SUPER)
    outline_colour = shadow * 0.62
    colour = colour + (outline_colour[None, None, :] - colour) * np.clip(outline * 1.6, 0.0, 0.8)[..., None]
    return colour[pad:-pad]


def draw_pile_blades(colour, alpha, soft_mask, palette, rng, rising):
    if not rising:
        return
    columns = np.nonzero(soft_mask.max(axis=0) > 0.5)[0]
    if len(columns) == 0:
        return
    for _ in range(int(rng.integers(6, 16))):
        column = int(rng.choice(columns))
        top_row = int(np.argmax(soft_mask[:, column] > 0.5))
        if top_row < 20 * SUPER:
            continue
        length = rng.uniform(10.0, 24.0)
        blade = blade_polygon(column / SUPER, rng.uniform(5.0, 8.0), length - 20.0, rng.uniform(-6.0, 6.0), rng.uniform(-2.0, 2.0))
        blade[:, 1] = top_row / SUPER + 6.0 - (blade[:, 1] + 20.0)
        points = (blade * SUPER).astype(np.int32)
        blade_colour = tuple(float(value) for value in np.array(palette["light"]) * 0.8 + np.array(palette["base"]) * 0.2)
        cv2.fillPoly(colour, [points], blade_colour, lineType=cv2.LINE_AA)
        cv2.polylines(colour, [points], True, tuple(float(value) for value in np.array(palette["shadow"]) * 0.8 + 40), thickness=SUPER // 2 + 1, lineType=cv2.LINE_AA)
        cv2.fillPoly(alpha, [points], 1.0, lineType=cv2.LINE_AA)


def finish_card(colour, alpha):
    colour = cv2.resize(colour, (CELL, CELL), interpolation=cv2.INTER_AREA)
    alpha = cv2.resize(alpha, (CELL, CELL), interpolation=cv2.INTER_AREA)
    alpha[:, :MARGIN // 2] = 0
    alpha[:, -MARGIN // 2:] = 0
    return np.dstack([colour, alpha])


def render_smudge_card(palette, smudges, rising, rng, with_blades=False):
    soft_mask = build_union_mask(smudges, rising, rng)
    colour = shade_union_body(soft_mask, palette, rng).astype(np.float32)
    alpha = np.clip((soft_mask - 0.3) / 0.4, 0.0, 1.0).astype(np.float32)
    if with_blades:
        draw_pile_blades(colour, alpha, soft_mask, palette, rng, rising)
    return finish_card(np.clip(colour, 0, 255).astype(np.uint8), (alpha * 255.0).astype(np.uint8))


def build_snow_smudges(rng, column):
    length_fraction, heaviness = SNOW_VARIANTS[column]
    span_width = rng.uniform(0.74, 0.9) * CELL
    span_left = rng.uniform(MARGIN, CELL - MARGIN - span_width)
    span_right = span_left + span_width
    phases = rng.uniform(0.0, 6.28, 2)
    frequencies = rng.uniform(1.4, 2.6, 2) * 2.0 * math.pi / span_width

    def thickness_at(position_x):
        wave = 0.6 * math.sin(position_x * frequencies[0] + phases[0]) + 0.4 * math.sin(position_x * frequencies[1] + phases[1])
        return float(np.clip((0.5 + 0.5 * wave - 0.2) / 0.8, 0.0, 1.0))

    smudges = []
    position_x = span_left + 14
    while position_x < span_right - 14:
        thickness = thickness_at(position_x)
        if thickness > 0.04:
            radius_x = rng.uniform(26.0, 44.0) * heaviness * (0.55 + 0.6 * thickness)
            radius_y = radius_x * rng.uniform(0.7, 1.0)
            smudges.append((position_x, radius_y * rng.uniform(0.1, 0.5) - 8.0, radius_x, radius_y))
        position_x += rng.uniform(20.0, 32.0)
    hanging = []
    for _ in range(int(rng.integers(5, 9) * heaviness)):
        position_x = rng.uniform(span_left + 16, span_right - 16)
        thickness = thickness_at(position_x)
        if thickness < 0.12:
            continue
        radius_x = rng.uniform(22.0, 42.0) * heaviness * (0.55 + 0.5 * thickness)
        radius_y = radius_x * rng.uniform(0.75, 1.1)
        bottom = min(length_fraction * CELL * thickness * rng.uniform(0.6, 1.0) + 34.0, CELL - MARGIN - 12)
        chain_radius = radius_x * rng.uniform(0.7, 0.9)
        for chain_centre_y in np.arange(chain_radius * 0.3, bottom - radius_y, chain_radius * 0.9):
            smudges.append((position_x + rng.uniform(-6.0, 6.0), float(chain_centre_y), chain_radius * rng.uniform(1.0, 1.2), chain_radius * 0.9))
        hanging.append((position_x, bottom - radius_y, radius_x, radius_y))
        for _ in range(int(rng.integers(1, 3))):
            small_radius = radius_x * rng.uniform(0.35, 0.55)
            small_bottom = bottom + rng.uniform(-4.0, 12.0)
            hanging.append((position_x + rng.uniform(-0.7, 0.7) * radius_x, small_bottom - small_radius * 1.1,
                            small_radius, small_radius * 1.1))
    hanging.sort(key=lambda lump: lump[1])
    smudges += hanging
    for _ in range(int(rng.integers(2, 6))):
        position_x = rng.uniform(span_left + 18, span_right - 18)
        local_bottom = mass_bottom_at(position_x, smudges)
        if local_bottom <= 0.0 or thickness_at(position_x) < 0.35:
            continue
        drip_top = local_bottom - 14.0
        drip_bottom = min(local_bottom + rng.uniform(8.0, 40.0) * (0.4 + length_fraction), CELL - MARGIN - 6)
        drip_radius_y = 0.5 * (drip_bottom - drip_top)
        smudges.append((position_x, drip_top + drip_radius_y, rng.uniform(9.0, 14.0), drip_radius_y))
    return smudges


def build_pile_smudges_and_blades(rng, column, rising):
    height_fraction = PILE_HEIGHT_FRACTIONS[column]
    if not rising:
        height_fraction = 0.18 + 0.22 * height_fraction
    height = height_fraction * (CELL - MARGIN)
    width = rng.uniform(0.78, 0.92) * CELL
    middle = CELL * 0.5 + rng.uniform(-10.0, 10.0)

    def top_at(position_x):
        unit = (position_x - middle) / (width * 0.5)
        return height * max(0.0, 1.0 - unit * unit) ** 0.55

    smudges = []
    for position_x in np.linspace(middle - width * 0.5 + 26, middle + width * 0.5 - 26, int(rng.integers(5, 8))):
        radius_y = min(max(14.0, top_at(position_x) * rng.uniform(0.6, 0.9)), 46.0)
        smudges.append((float(position_x), 0.0, rng.uniform(38.0, 56.0), radius_y))
    for level in (0.15, 0.4, 0.65, 0.85):
        position_x = middle - width * 0.5 + 20
        while position_x < middle + width * 0.5 - 20:
            top = top_at(position_x)
            level_radius = rng.uniform(20.0, 32.0) * (0.7 + 0.5 * height_fraction)
            if top * level > level_radius * 0.5:
                smudges.append((position_x, top * level - level_radius * 0.5, level_radius * 1.4, level_radius))
            position_x += rng.uniform(22.0, 34.0)
    tops = []
    position_x = middle - width * 0.5 + 16
    while position_x < middle + width * 0.5 - 16:
        top = top_at(position_x) + rng.uniform(-4.0, 4.0)
        if top > 10.0:
            radius_y = rng.uniform(15.0, 30.0) * (0.5 + 0.5 * height_fraction)
            radius_y = min(radius_y, top * 0.8)
            tops.append((position_x, top - radius_y, radius_y * rng.uniform(1.0, 1.5), radius_y))
        position_x += rng.uniform(16.0, 26.0)
    tops.sort(key=lambda lump: -lump[1])
    smudges += tops
    blades = []
    if rising and height_fraction < 0.7 and rng.random() < 0.75:
        for _ in range(int(rng.integers(2, 5))):
            position_x = middle + rng.uniform(-0.3, 0.3) * width
            blade = blade_polygon(position_x, rng.uniform(7.0, 12.0), rng.uniform(34.0, 70.0), rng.uniform(-14.0, 14.0), rng.uniform(-6.0, 6.0))
            blade[:, 1] += top_at(position_x) * 0.7 + 20.0
            blades.append(blade)
    return smudges, blades


DAB_COOL = (170, 184, 210)
DAB_SWIRL = (140, 156, 190)
DAB_OUTLINE = (120, 138, 170)
PILE_TOP = (230, 234, 244)
DRAPE_TOP = (238, 241, 248)
PILE_EMPTY_FRACTIONS = [0.62, 0.45, 0.33, 0.5]


def paint_soft_dab(colour, alpha, centre_x, centre_y, radius, top_colour):
    # Softness lives in the colour (cooler toward the lower edge and the outer 20 %), never in the alpha.
    left = max(0, int(centre_x - radius - 3))
    right = min(BIG, int(centre_x + radius + 4))
    top = max(0, int(centre_y - radius - 3))
    bottom = min(BIG, int(centre_y + radius + 4))
    if right <= left or bottom <= top:
        return
    offset_x = np.arange(left, right, dtype=np.float32)[None, :] - centre_x
    offset_y = np.arange(top, bottom, dtype=np.float32)[:, None] - centre_y
    distance = np.sqrt(offset_x * offset_x + offset_y * offset_y)
    coverage = np.clip((radius - distance) / (1.2 * SUPER) + 0.5, 0.0, 1.0)
    lower_edge = np.clip(0.5 + 0.5 * offset_y / radius, 0.0, 1.0) ** 1.4
    outer_rim = np.clip((distance / radius - 0.8) / 0.2, 0.0, 1.0)
    coolness = np.clip(lower_edge * 0.85 + outer_rim * 0.6, 0.0, 1.0)
    top_array = np.array(top_colour, dtype=np.float32)
    cool_array = np.array(DAB_COOL, dtype=np.float32)
    painted = top_array + (cool_array - top_array) * coolness[..., None]
    region = colour[top:bottom, left:right]
    weight = coverage[..., None]
    region[:] = region * (1.0 - weight) + painted * weight
    alpha[top:bottom, left:right] = np.maximum(alpha[top:bottom, left:right], coverage)


def draw_swirl_on_dab(swirl_layer, centre_x, centre_y, radius, rng):
    turns = rng.uniform(1.0, 1.6) * 2.0 * math.pi
    start_angle = rng.uniform(0.0, 2.0 * math.pi)
    steps = np.linspace(0.0, turns, 40)
    spiral_radius = radius * (0.1 + 0.42 * steps / turns)
    points = np.stack([centre_x + spiral_radius * np.cos(start_angle + steps),
                       centre_y + spiral_radius * np.sin(start_angle + steps) * 0.85], axis=1)
    cv2.polylines(swirl_layer, [(points).astype(np.int32)], False, 1.0, thickness=int(1.4 * SUPER), lineType=cv2.LINE_AA)


def render_dab_card(dabs, rising, top_colour, rng):
    # dabs: (centre_x, distance_from_anchor, radius) in cell pixels; the anchor is the cell top, or the cell bottom when rising.
    colour = np.empty((BIG, BIG, 3), dtype=np.float32)
    colour[:] = np.array(DAB_COOL, dtype=np.float32)
    alpha = np.zeros((BIG, BIG), dtype=np.float32)
    swirl_layer = np.zeros((BIG, BIG), dtype=np.float32)
    for centre_x, anchor_distance, radius in dabs:
        centre_y = flip_for_rising(anchor_distance, rising)
        pixel_x, pixel_y, pixel_radius = centre_x * SUPER, centre_y * SUPER, radius * SUPER
        paint_soft_dab(colour, alpha, pixel_x, pixel_y, pixel_radius, top_colour)
        if radius > 18.0 and rng.random() < 0.2:
            draw_swirl_on_dab(swirl_layer, pixel_x, pixel_y, pixel_radius, rng)
    swirl_layer = cv2.GaussianBlur(swirl_layer, (0, 0), 0.8 * SUPER) * (alpha > 0.9)
    swirl_array = np.array(DAB_SWIRL, dtype=np.float32)
    colour = colour + (swirl_array - colour) * np.clip(swirl_layer * 0.45, 0.0, 1.0)[..., None]
    solid = (alpha > 0.5).astype(np.uint8)
    eroded = cv2.erode(solid, cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (int(3.0 * SUPER) | 1, int(3.0 * SUPER) | 1)))
    ring = cv2.GaussianBlur((solid - eroded).astype(np.float32), (0, 0), 0.6 * SUPER)
    outline_array = np.array(DAB_OUTLINE, dtype=np.float32)
    colour = colour + (outline_array - colour) * np.clip(ring * 0.9, 0.0, 0.6)[..., None]
    return finish_card(np.clip(colour, 0, 255).astype(np.uint8), (np.clip(alpha, 0.0, 1.0) * 255.0).astype(np.uint8))


SNOW_HANG_FRACTIONS = [0.85, 0.7, 0.55, 0.45]
SNOW_COVERAGE_TARGETS = [0.52, 0.46, 0.40, 0.36]
PILE_COVERAGE_TARGETS = [0.42, 0.36, 0.40, 0.32]
PILE_MOUND_COUNTS = [1, 1, 1, 2]


def build_snow_clump_dabs(rng, column, hang_scale=1.0):
    dabs = []
    band_x = 0.0
    while band_x < CELL + 10.0:
        radius = float(rng.uniform(18.0, 27.0))
        dabs.append((band_x, radius - float(rng.uniform(-3.0, 9.0)), radius))
        band_x += radius * float(rng.uniform(0.8, 1.15))
    gap_count = int(rng.integers(0, 3))
    gaps = [float(rng.uniform(0.05, 0.2)) * CELL for _ in range(gap_count)]
    segment_weights = rng.uniform(0.6, 1.4, gap_count + 1)
    segment_widths = (CELL - sum(gaps)) * segment_weights / segment_weights.sum()
    hang_fraction = float(np.clip(SNOW_HANG_FRACTIONS[column] * hang_scale, 0.45, 0.85))
    cursor = 0.0
    for index in range(gap_count + 1):
        segment_left = cursor
        segment_right = cursor + float(segment_widths[index])
        segment_hang = hang_fraction * CELL * float(rng.uniform(0.75, 1.0))
        wave_frequency = float(rng.uniform(0.02, 0.05))
        wave_phase = float(rng.uniform(0.0, 6.28))
        scallop_x = segment_left + 8.0
        while scallop_x < segment_right - 6.0:
            radius = float(rng.uniform(14.0, 26.0))
            unit = (scallop_x - segment_left) / max(1.0, segment_right - segment_left)
            taper = 1.0 - 0.45 * (abs(unit - 0.5) * 2.0) ** 3
            bottom = segment_hang * taper * (0.78 + 0.22 * math.sin(scallop_x * wave_frequency + wave_phase)) * float(rng.uniform(0.88, 1.0))
            bottom = max(bottom, 48.0)
            stack_distance = 30.0
            while stack_distance < bottom - radius:
                dabs.append((scallop_x, stack_distance, radius))
                stack_distance += radius * 0.9
            dabs.append((scallop_x, bottom - radius, radius))
            scallop_x += radius * float(rng.uniform(0.9, 1.3))
        cursor = segment_right + (gaps[index] if index < gap_count else 0.0)
    return dabs


def build_pile_cluster_dabs(rng, column, rising, height_scale=1.0):
    mound_count = PILE_MOUND_COUNTS[column]
    usable = CELL - 2 * MARGIN
    empty_fraction = float(rng.uniform(0.1, 0.3))
    if mound_count == 1:
        widths = [usable * (1.0 - empty_fraction)]
        gap_weights = rng.uniform(0.3, 1.0, 2)
    else:
        share = float(rng.uniform(0.55, 0.7))
        widths = [usable * (1.0 - empty_fraction) * share, usable * (1.0 - empty_fraction) * (1.0 - share)]
        gap_weights = rng.uniform(0.2, 1.0, 3)
    free = usable - sum(widths)
    gap_unit = free / gap_weights.sum()
    cursor = MARGIN + gap_weights[0] * gap_unit
    dabs = []
    for index, width in enumerate(widths):
        mound_height = min(width / float(rng.uniform(2.0, 2.4)) * height_scale, width / 1.75)
        if index > 0 and mound_count == 2:
            mound_height *= float(rng.uniform(0.6, 0.85))
        centre = cursor + width * 0.5
        step_x = cursor + 8.0
        while step_x < cursor + width - 6.0:
            unit = (step_x - centre) / (width * 0.5)
            profile = mound_height * max(0.0, 1.0 - abs(unit) ** 4.0) ** 0.8 * float(rng.uniform(0.85, 1.0))
            profile = max(profile, 10.0)
            radius = float(np.clip(0.5 * profile + 6.0, 12.0, 40.0)) * float(rng.uniform(0.85, 1.1))
            dabs.append((step_x, max(profile - radius, radius * 0.3), radius))
            dabs.append((step_x + float(rng.uniform(-6.0, 6.0)), radius * float(rng.uniform(0.3, 0.9)), radius))
            stack_distance = radius * 1.2
            while stack_distance < profile - radius:
                dabs.append((step_x, stack_distance, radius))
                stack_distance += radius * 0.9
            step_x += radius * float(rng.uniform(0.7, 1.0))
        cursor += width + gap_weights[index + 1] * gap_unit
    dabs.sort(key=lambda dab: -dab[2])
    return dabs


def render_calibrated_dab_card(build_dabs, targets_column, rising, top_colour, rng, seed_rng, target):
    # Same geometry seed every attempt; only the size scale changes until alpha coverage lands near the target.
    geometry_seed = int(seed_rng.integers(0, 2 ** 31))
    scale = 1.0
    card = None
    for _ in range(7):
        card = render_dab_card(build_dabs(np.random.default_rng(geometry_seed), scale), rising, top_colour, np.random.default_rng(geometry_seed + 1))
        coverage = float((card[..., 3] > 127).mean())
        if abs(coverage - target) < 0.025:
            break
        scale *= float(np.clip(target / max(coverage, 0.02), 0.6, 1.6)) ** 0.8
    return card


OVERHANG_LIT = (232, 236, 246)
OVERHANG_MID = (198, 208, 228)
OVERHANG_UNDERSIDE = (140, 156, 192)
OVERHANG_RIM = (116, 134, 172)
OVERHANG_HANG_FRACTIONS = [0.85, 0.5, 0.68, 0.38]


def smooth_noise_row(rng, length, knot_spacing):
    knots = rng.uniform(0.0, 1.0, length // knot_spacing + 3).astype(np.float32)
    return cv2.resize(knots[None, :], (length, 1), interpolation=cv2.INTER_CUBIC)[0]


def build_overhang_profile(rng, column, rising):
    # Depth in cell pixels of the mass below its anchor edge, per BIG column: a union of rounded lobes of uneven size and reach.
    envelope = 0.3 + 0.7 * smooth_noise_row(rng, CELL, 70)
    gap_centre = float(rng.uniform(50.0, CELL - 50.0))
    gap_half_width = float(rng.uniform(16.0, 30.0))
    column_positions = np.arange(CELL, dtype=np.float32)
    gap_pull = np.clip(np.abs(column_positions - gap_centre) / gap_half_width, 0.0, 1.0) ** 1.5
    envelope = envelope * (0.04 + 0.96 * gap_pull)
    # Thin toward both card ends so adjacent cards meet in slivers instead of vertical walls.
    end_distance = np.minimum(column_positions, CELL - 1 - column_positions)
    envelope = envelope * (0.12 + 0.88 * np.clip(end_distance / 40.0, 0.0, 1.0) ** 1.3)
    hang = OVERHANG_HANG_FRACTIONS[column] * CELL * (0.6 if rising else 1.0)
    profile = np.full(BIG, 7.0 * SUPER, dtype=np.float32)
    fine_positions = np.arange(BIG, dtype=np.float32) / SUPER
    lobe_x = -8.0
    while lobe_x < CELL + 8.0:
        radius = float(rng.uniform(11.0, 30.0))
        sample = int(np.clip(lobe_x, 0, CELL - 1))
        bottom = max(radius * 0.9, hang * float(envelope[sample]) * float(rng.uniform(0.6, 1.0)))
        horizontal = np.clip((fine_positions - lobe_x) / radius, -1.0, 1.0)
        lobe_depth = (bottom - radius * 0.95 + radius * 0.95 * np.sqrt(1.0 - horizontal * horizontal)) * SUPER
        lobe_depth[np.abs(horizontal) >= 1.0] = 0.0
        profile = np.maximum(profile, lobe_depth)
        lobe_x += radius * float(rng.uniform(0.7, 1.2))
    return profile, gap_centre


def shade_overhang(mask, rising, rng):
    padded = np.vstack([np.ones((SUPER * 4, BIG), dtype=np.uint8), mask])
    inner_distance = cv2.distanceTransform(padded, cv2.DIST_L2, 5)[SUPER * 4:]
    wobble = cv2.resize(rng.uniform(-1.0, 1.0, (9, 9)).astype(np.float32), (BIG, BIG), interpolation=cv2.INTER_CUBIC)
    shade = np.clip(inner_distance / (40.0 * SUPER) + wobble * 0.12, 0.0, 1.0)
    lit = np.array(OVERHANG_LIT, dtype=np.float32)
    mid = np.array(OVERHANG_MID, dtype=np.float32)
    underside = np.array(OVERHANG_UNDERSIDE if not rising else (162, 176, 206), dtype=np.float32)
    lower = np.clip(shade / 0.4, 0.0, 1.0)[..., None]
    upper = np.clip((shade - 0.4) / 0.6, 0.0, 1.0)[..., None]
    colour = np.where(shade[..., None] < 0.4, underside + (mid - underside) * lower, mid + (lit - mid) * upper)
    colour = cv2.GaussianBlur(colour.astype(np.float32), (0, 0), 1.6 * SUPER)
    # Faint broken rim only on the lowest edge, so no continuous ink line forms.
    rim_band = ((inner_distance > 0.0) & (inner_distance < 1.6 * SUPER)).astype(np.float32)
    broken = (cv2.resize(rng.uniform(0.0, 1.0, (3, 14)).astype(np.float32), (BIG, BIG), interpolation=cv2.INTER_CUBIC) > 0.55).astype(np.float32)
    rim_weight = cv2.GaussianBlur(rim_band * broken, (0, 0), 0.5 * SUPER) * 0.45
    rim = np.array(OVERHANG_RIM, dtype=np.float32)
    return colour + (rim - colour) * rim_weight[..., None]


def render_snow_drape(palette, rng, rising, column):
    profile, gap_centre = build_overhang_profile(rng, column, rising)
    rows = np.arange(BIG, dtype=np.float32)[:, None]
    mask = (rows < profile[None, :]).astype(np.uint8)
    crumb_count = int(rng.integers(2, 5)) if column % 2 == 0 else int(rng.integers(0, 2))
    for _ in range(crumb_count):
        crumb_x = int(rng.uniform(20.0, CELL - 20.0) * SUPER)
        crumb_radius = int(rng.uniform(3.5, 8.0) * SUPER)
        crumb_y = int(profile[crumb_x] + rng.uniform(8.0, 26.0) * SUPER)
        cv2.circle(mask, (crumb_x, crumb_y), crumb_radius, 1, thickness=-1, lineType=cv2.LINE_AA)
    mask[int(CELL * 0.97 * SUPER):] = 0
    colour = shade_overhang(mask, rising, rng)
    alpha = mask.astype(np.float32)
    if rising:
        colour = colour[::-1]
        alpha = alpha[::-1]
    return finish_card(np.clip(colour, 0, 255).astype(np.uint8), (alpha * 255.0).astype(np.uint8))


def render_snow_pile(palette, rng, rising, column):
    return render_calibrated_dab_card(lambda geometry_rng, scale: build_pile_cluster_dabs(geometry_rng, column, rising, scale), column, rising, PILE_TOP, rng, rng, PILE_COVERAGE_TARGETS[column])


def draw_inked_element(colour, alpha, polygon, palette, rising, band):
    points = (polygon * SUPER).astype(np.int32)
    if rising:
        points = points.copy()
        points[:, 1] = BIG - points[:, 1]
    element_mask = np.zeros((BIG, BIG), dtype=np.uint8)
    cv2.fillPoly(element_mask, [points], 1, lineType=cv2.LINE_AA)
    element_mask = (element_mask > 0).astype(np.uint8)
    shadow = element_mask & (1 - shift_mask(element_mask, 0, -band))
    lit = element_mask & (1 - shadow) & (1 - shift_mask(element_mask, band, band))
    for tone_mask, tone in ((element_mask, palette["base"]), (shadow, palette["shadow"]), (lit, palette["light"])):
        colour[tone_mask > 0] = tone
    cv2.polylines(colour, [points], True, INK, thickness=SUPER * 3, lineType=cv2.LINE_AA)
    cv2.fillPoly(alpha, [points], 255)
    cv2.polylines(alpha, [points], True, 255, thickness=SUPER * 3, lineType=cv2.LINE_AA)


def render_grass_cap(palette, rng):
    underside_palette = dict(base=palette["shadow"], shadow=(36, 42, 26), light=palette["base"])
    colour = np.empty((BIG, BIG, 3), dtype=np.uint8)
    colour[:] = INK
    alpha = np.zeros((BIG, BIG), dtype=np.uint8)
    span_width = rng.uniform(0.8, 0.92) * CELL
    span_left = rng.uniform(MARGIN, CELL - MARGIN - span_width)
    span_right = span_left + span_width
    back_layer = [base_mass_polygon(span_left + 4, span_right - 4, 0.1 * CELL, rng)]
    front_layer = []
    clump_count = int(rng.integers(4, 7))
    clump_centres = np.linspace(span_left + 20, span_right - 20, clump_count) + rng.uniform(-8, 8, clump_count)
    for clump_centre in clump_centres:
        clump_length = rng.uniform(0.3, 0.8) * CELL
        for _ in range(int(rng.integers(3, 6))):
            blade_x = clump_centre + rng.uniform(-16.0, 16.0)
            lean = (blade_x - clump_centre) * 1.5 + rng.uniform(-8.0, 8.0)
            is_back = rng.random() < 0.45
            length = min(clump_length * rng.uniform(0.7, 1.05) * (1.15 if is_back else 1.0), CELL - MARGIN - 4)
            blade = blade_polygon(blade_x, rng.uniform(20.0, 34.0), length, lean, rng.uniform(-6.0, 6.0))
            (back_layer if is_back else front_layer).append(blade)
    band = int(0.13 * BIG)
    for polygon in back_layer:
        draw_inked_element(colour, alpha, polygon, underside_palette, False, band)
    for polygon in front_layer:
        draw_inked_element(colour, alpha, polygon, palette, False, band)
    return finish_card(colour, alpha)



def render_moss_drape_cap(palette, rng):
    # heavy moss drape: a deep base mass plus rounded lobes hanging from the top edge, with blade clumps (and gaps) below the lobes
    underside_palette = dict(base=palette["shadow"], shadow=(24, 30, 22), light=palette["base"])
    colour = np.empty((BIG, BIG, 3), dtype=np.uint8)
    colour[:] = INK
    alpha = np.zeros((BIG, BIG), dtype=np.uint8)
    span_width = rng.uniform(0.86, 0.95) * CELL
    span_left = rng.uniform(MARGIN, CELL - MARGIN - span_width)
    span_right = span_left + span_width
    band = int(0.13 * BIG)
    draw_inked_element(colour, alpha, base_mass_polygon(span_left + 2, span_right - 2, 0.3 * CELL, rng), underside_palette, False, band)
    lobe_count = int(rng.integers(3, 7))
    lobe_centres = np.linspace(span_left + 26, span_right - 26, lobe_count) + rng.uniform(-6, 6, lobe_count)
    lobe_specs = []
    for lobe_centre in lobe_centres:
        lobe_bottom = rng.uniform(0.35, 0.6) * CELL
        lobe_specs.append((lobe_centre, lobe_bottom, rng.uniform(26.0, 38.0), lobe_bottom * rng.uniform(0.55, 0.7)))
    for lobe_centre, lobe_bottom, _, _ in lobe_specs:
        if rng.random() < 0.45:
            continue  # gap: no blades under this lobe
        for _ in range(int(rng.integers(1, 4))):
            blade_x = lobe_centre + rng.uniform(-14.0, 14.0)
            lean = (blade_x - lobe_centre) * 1.2 + rng.uniform(-5.0, 5.0)
            length = min(lobe_bottom + rng.uniform(0.08, 0.24) * CELL, CELL - MARGIN - 4)
            draw_inked_element(colour, alpha, blade_polygon(blade_x, rng.uniform(14.0, 22.0), length, lean, rng.uniform(-4.0, 4.0)),
                               palette, False, band)
    for lobe_centre, lobe_bottom, radius_x, radius_y in lobe_specs:
        draw_inked_element(colour, alpha, lump_polygon(lobe_centre, lobe_bottom - radius_y, radius_x, radius_y, rng, True),
                           palette, False, band)
    return finish_card(colour, alpha)


def render_card(palette, rng, rising, column):
    if palette["kind"] == "drape":
        return render_snow_drape(palette, rng, rising, column)
    if palette["kind"] == "piles":
        return render_snow_pile(palette, rng, rising, column)
    if palette.get("cap") and not rising:
        render_tuft(palette, rng, rising)  # consumed and discarded so the rising half keeps its original RNG stream
        cap_rng = np.random.default_rng(palette["seed"] + 1000 + column)
        if palette.get("drape_moss"):
            return render_moss_drape_cap(palette, cap_rng)
        return render_grass_cap(palette, cap_rng)
    return render_tuft(palette, rng, rising)


def build_atlas(name):
    palette = PALETTES[name]
    rng = np.random.default_rng(palette["seed"])
    atlas = np.zeros((CELL * 2, CELL * 4, 4), dtype=np.uint8)
    for row in range(2):
        for column in range(4):
            atlas[row * CELL:(row + 1) * CELL, column * CELL:(column + 1) * CELL] = render_card(palette, rng, row == 1, column)
    return atlas


PREVIEW_DIRECTORY = os.path.join(os.path.dirname(os.path.abspath(__file__)), "previews")


def report_and_preview(name, rgba):
    for row in range(2):
        for column in range(4):
            cell = rgba[row * CELL:(row + 1) * CELL, column * CELL:(column + 1) * CELL]
            opaque = cell[..., 3] > 127
            mean_colour = cell[..., :3][opaque].mean(axis=0).round(1).tolist() if opaque.any() else None
            print(name, "row", row, "col", column, "coverage", round(float(opaque.mean()), 3), "mean opaque rgb", mean_colour)
    alpha = rgba[..., 3:4].astype(np.float32) / 255.0
    background = np.array((40, 50, 75), dtype=np.float32)
    composite = rgba[..., :3].astype(np.float32) * alpha + background * (1.0 - alpha)
    preview = cv2.resize(composite.astype(np.uint8), None, fx=1.5, fy=1.5, interpolation=cv2.INTER_NEAREST)
    os.makedirs(PREVIEW_DIRECTORY, exist_ok=True)
    cv2.imwrite(PREVIEW_DIRECTORY + "/tufts_preview_" + name + ".png", cv2.cvtColor(preview, cv2.COLOR_RGB2BGR))


def write_snow_tufts_preview(rgba):
    # Atlas at full size plus a strip of 6 rim cards at their in-game scale (40 px tall), over the cliff-night backdrop.
    background = np.array((55, 62, 85), dtype=np.float32)
    alpha = rgba[..., 3:4].astype(np.float32) / 255.0
    composite = (rgba[..., :3].astype(np.float32) * alpha + background * (1.0 - alpha)).astype(np.uint8)
    strip_cards = [rgba[0:CELL, column * CELL:(column + 1) * CELL] for column in (0, 1, 2, 3, 0, 2)]
    strip = np.zeros((40, 6 * 40, 3), dtype=np.uint8)
    strip[:] = background.astype(np.uint8)
    for index, card in enumerate(strip_cards):
        small = cv2.resize(card, (40, 40), interpolation=cv2.INTER_AREA).astype(np.float32)
        small_alpha = small[..., 3:4] / 255.0
        strip[:, index * 40:(index + 1) * 40] = (small[..., :3] * small_alpha + background * (1.0 - small_alpha)).astype(np.uint8)
    strip = cv2.resize(strip, None, fx=4, fy=4, interpolation=cv2.INTER_NEAREST)
    canvas = np.zeros((composite.shape[0] + strip.shape[0] + 8, composite.shape[1], 3), dtype=np.uint8)
    canvas[:] = background.astype(np.uint8)
    canvas[:composite.shape[0]] = composite
    canvas[composite.shape[0] + 8:, :strip.shape[1]] = strip
    os.makedirs(PREVIEW_DIRECTORY, exist_ok=True)
    cv2.imwrite(os.path.join(PREVIEW_DIRECTORY, "snow_tufts_preview.png"), cv2.cvtColor(canvas, cv2.COLOR_RGB2BGR))


def main():
    os.makedirs(OUTPUT_DIRECTORY, exist_ok=True)
    names = sys.argv[1:] or list(PALETTES)
    for name in names:
        path = os.path.normpath(os.path.join(OUTPUT_DIRECTORY, "EdgeTufts_" + name + ".png"))
        rgba = build_atlas(name)
        cv2.imwrite(path, cv2.cvtColor(rgba, cv2.COLOR_RGBA2BGRA))
        print(path)
        if name in ("Snow", "SnowPiles"):
            report_and_preview(name, rgba)
        if name == "Snow":
            write_snow_tufts_preview(rgba)


if __name__ == "__main__":
    main()
