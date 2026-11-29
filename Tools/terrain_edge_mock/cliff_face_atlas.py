"""Placeholder cliff face strip atlas (greyscale), 2048x1024, tiles every 16 m along the wall.

Layout (v 0 = image bottom): foot 0.00-0.20, body 0.20-0.80, lip 0.80-1.00.
Plateau differs: one whole-face image, top-anchored (row 0 = the rim), 16 x 8 m at 128 px/m; alpha = 255 - 255*warmth.
Usage: python cliff_face_atlas.py --style Rock --out CliffFace_Rock.png
"""
import os
import argparse
import math
import numpy as np
import cv2

WIDTH, HEIGHT = 2048, 1024
LIP_ROWS = 205          # rows 0..204 from the top = v 0.80-1.00
BODY_END_ROW = 819      # rows 205..818 = body, 819.. = foot
BODY_ROWS = BODY_END_ROW - LIP_ROWS
PIXELS_PER_METER = 128.0

STYLES = {
    "Rock": dict(seed=11, body=150, streak=15, crack_count=9, crack_value=(25, 45), crack_kind="vertical",
                 lip=200, lip_edge="chipped", foot=95, pebbles=14),
    "DirtBank": dict(seed=23, body=140, streak=14, crack_count=4, crack_value=(55, 80), crack_kind="strata",
                     lip=212, lip_edge="grass", foot=105, pebbles=10),
    "Shore": dict(seed=37, body=185, streak=10, crack_count=3, crack_value=(90, 115), crack_kind="vertical",
                  lip=225, lip_edge="chipped", foot=60, pebbles=6),
}


def periodic_noise(rows, cols, sigma_x, sigma_y, rng):
    spectrum = np.fft.fft2(rng.standard_normal((rows, cols)))
    freq_y = np.fft.fftfreq(rows)[:, None]
    freq_x = np.fft.fftfreq(cols)[None, :]
    gain = np.exp(-2.0 * (math.pi ** 2) * ((freq_x * sigma_x) ** 2 + (freq_y * sigma_y) ** 2))
    field = np.real(np.fft.ifft2(spectrum * gain))
    return field / (field.std() + 1e-9)


def smoothstep(edge_low, edge_high, values):
    t = np.clip((values - edge_low) / (edge_high - edge_low), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def draw_wrapped_segment(mask, start, end, thickness):
    for offset in (-WIDTH, 0, WIDTH):
        p0 = (int(round((start[0] + offset) * 16)), int(round(start[1] * 16)))
        p1 = (int(round((end[0] + offset) * 16)), int(round(end[1] * 16)))
        cv2.line(mask, p0, p1, 1.0, thickness=thickness, lineType=cv2.LINE_AA, shift=4)


def walk_crack(mask, rng, start_x, start_y, length_px, lean_deg, kind, fork_count, row_low, row_high):
    base_heading = math.radians(90.0 + lean_deg) if kind == "vertical" else math.radians(rng.uniform(-10.0, 10.0))
    heading = base_heading
    x, y = start_x, start_y
    points = [(x, y)]
    travelled = 0.0
    while travelled < length_px:
        step = rng.uniform(10.0, 22.0)
        heading += math.radians(rng.normal(0.0, 12.0))
        heading += 0.25 * (base_heading - heading)
        next_x, next_y = x + math.cos(heading) * step, y + math.sin(heading) * step
        if next_y < row_low or next_y > row_high:
            break
        x, y = next_x, next_y
        points.append((x, y))
        travelled += step
    if len(points) < 2:
        return
    last = len(points) - 2
    for index in range(len(points) - 1):
        taper = 1.0 - abs(index / max(1, last) - 0.35)
        thickness = 1 + int(3 * taper * rng.uniform(0.6, 1.0))
        draw_wrapped_segment(mask, points[index], points[index + 1], max(1, min(4, thickness)))
    for _ in range(fork_count):
        fork_index = int(rng.integers(1, max(2, len(points) - 1)))
        fork_x, fork_y = points[min(fork_index, len(points) - 1)]
        side = rng.choice([-1.0, 1.0])
        fork_lean = lean_deg + side * rng.uniform(25.0, 50.0)
        walk_crack(mask, rng, fork_x, fork_y, length_px * rng.uniform(0.2, 0.4), fork_lean, kind, 0, row_low, row_high)


def apply_ink_hatching(image):
    # Own RNG so the shared stream (and the Rock/Shore output) is untouched.
    hatch_rng = np.random.default_rng(2301)
    hatch_mask = np.zeros((HEIGHT, WIDTH), dtype=np.float32)
    band_top, band_bottom = LIP_ROWS + 25, BODY_END_ROW - 25
    band_height = BODY_ROWS
    column = float(hatch_rng.uniform(0, 60))
    while column < WIDTH:
        group_width = hatch_rng.uniform(50.0, 130.0)
        if hatch_rng.random() < 0.4:
            column += group_width + hatch_rng.uniform(40.0, 120.0)  # missing group
            continue
        slant = hatch_rng.uniform(0.35, 0.6)
        group_top = hatch_rng.uniform(band_top, band_top + band_height * 0.35)
        stroke_x = column
        while stroke_x < column + group_width:
            length = band_height * hatch_rng.uniform(0.30, 0.70)
            start_y = float(np.clip(group_top + hatch_rng.uniform(-30.0, 60.0), band_top, band_bottom - length))
            end_x = stroke_x - slant * length
            draw_wrapped_segment(hatch_mask, (stroke_x, start_y), (end_x, start_y + length), 2)
            stroke_x += hatch_rng.uniform(14.0, 38.0)
        column += group_width + hatch_rng.uniform(50.0, 170.0)
    hatch_mask = np.clip(hatch_mask, 0.0, 1.0)
    return image * (1.0 - hatch_mask) + 22.0 * hatch_mask


def build(style_name):
    style = STYLES[style_name]
    rng = np.random.default_rng(style["seed"])

    # Body texture is periodic in both axes of the body band, so it tiles top-to-bottom.
    if style["crack_kind"] == "strata":
        streak = periodic_noise(BODY_ROWS, WIDTH, 120.0, 10.0, rng)
        rows = np.arange(BODY_ROWS)[:, None] / BODY_ROWS
        wobble = periodic_noise(BODY_ROWS, WIDTH, 200.0, 40.0, rng)
        bands = np.sin(2 * math.pi * (rows * 7.0 + 0.08 * wobble))
        body = style["body"] + style["streak"] * (0.6 * streak + 0.7 * bands)
    else:
        streak = periodic_noise(BODY_ROWS, WIDTH, 5.0, 90.0, rng)
        grain = periodic_noise(BODY_ROWS, WIDTH, 2.0, 2.0, rng)
        body = style["body"] + style["streak"] * streak * 0.8 + 3.0 * grain
    image = np.zeros((HEIGHT, WIDTH), dtype=np.float32)
    image[LIP_ROWS:BODY_END_ROW] = body
    image[:LIP_ROWS] = body[-LIP_ROWS:]
    image[BODY_END_ROW:] = body[:HEIGHT - BODY_END_ROW]

    # Cracks stay inside the body band with a margin from both band edges.
    mask = np.zeros((HEIGHT, WIDTH), dtype=np.float32)
    row_low, row_high = LIP_ROWS + 40, BODY_END_ROW - 40
    jitter = rng.uniform(0.5, 1.5, style["crack_count"])
    cumulative = np.cumsum(jitter)
    start_columns = (cumulative - 0.5 * jitter) / cumulative[-1] * WIDTH
    for column in start_columns:
        length_px = min(rng.uniform(0.5, 3.5) * PIXELS_PER_METER, (row_high - row_low) * 0.95)
        if style["crack_kind"] == "strata":
            start_y = rng.uniform(row_low + 20, row_high - 20)
            walk_crack(mask, rng, column, start_y, length_px * 0.7, 0.0, "strata", 1, row_low, row_high)
        else:
            start_y = rng.uniform(row_low, max(row_low + 1, row_high - length_px))
            walk_crack(mask, rng, column, start_y, length_px, rng.uniform(-20.0, 20.0), "vertical",
                       int(rng.integers(1, 3)), row_low, row_high)
    mask = np.clip(mask, 0.0, 1.0)
    crack_value = rng.uniform(style["crack_value"][0], style["crack_value"][1])
    image = image * (1.0 - mask) + crack_value * mask

    if style_name == "DirtBank":
        image = apply_ink_hatching(image)

    # Foot band: darker, soft gradient up into the body, pale pebbles.
    row_values = np.arange(HEIGHT, dtype=np.float32)
    foot_mix = smoothstep(BODY_END_ROW, BODY_END_ROW + 70, row_values)[:, None]
    foot = style["foot"] + 8.0 * periodic_noise(HEIGHT, WIDTH, 4.0, 4.0, rng)
    image = image * (1.0 - foot_mix) + foot * foot_mix
    pebble_layer = np.zeros((HEIGHT, WIDTH), dtype=np.float32)
    for _ in range(style["pebbles"]):
        center_x = int(rng.integers(0, WIDTH))
        center_y = int(rng.integers(BODY_END_ROW + 40, HEIGHT - 15))
        radius = int(rng.integers(2, 6))
        for offset in (-WIDTH, 0, WIDTH):
            cv2.circle(pebble_layer, (center_x + offset, center_y), radius, 1.0, -1, cv2.LINE_AA)
    image = image * (1.0 - pebble_layer) + (style["foot"] + 75.0) * pebble_layer

    # Lip band: lighter, lower edge cut by noise (chipped) or spiky (grass fringe).
    rows_index = row_values[:, None]
    if style["lip_edge"] == "grass":
        blade = np.abs(periodic_noise(1, WIDTH, 3.0, 1.0, rng)[0])
        edge_row = (LIP_ROWS - 3 - np.clip(blade * 20.0 - 4.0, 0.0, 40.0))[None, :]
    else:
        jag = periodic_noise(1, WIDTH, 6.0, 1.0, rng)[0] * 9.0 + periodic_noise(1, WIDTH, 40.0, 1.0, rng)[0] * 8.0
        edge_row = np.minimum(LIP_ROWS - 22 + jag, LIP_ROWS - 2)[None, :]
    lip = style["lip"] + 8.0 * periodic_noise(HEIGHT, WIDTH, 8.0, 6.0, rng)
    if style["lip_edge"] == "grass":
        lip = lip - 30.0 * np.clip(rows_index / LIP_ROWS - 0.3, 0.0, 1.0)
    else:
        chips = (periodic_noise(HEIGHT, WIDTH, 5.0, 5.0, rng) > 2.3).astype(np.float32)
        lip = lip * (1.0 - 0.45 * chips)
    lip_mask = (rows_index < edge_row).astype(np.float32)
    image = image * (1.0 - lip_mask) + lip * lip_mask

    return np.clip(image, 0, 255).astype(np.uint8)


ROCK_BODY_TARGET = 150.0
ROCK_MAIN_CRACK_COUNT = 14
STRATA_BODY_TARGET = 140.0
MORTAR_VALUE = 46.0


def draw_polygon_wrapped(layer, points, y_offsets):
    for x_offset in (-WIDTH, 0, WIDTH):
        for y_offset in y_offsets:
            shifted = points + np.array([x_offset, y_offset], dtype=np.float64)
            fixed = np.round(shifted * 16.0).astype(np.int32).reshape(-1, 1, 2)
            cv2.fillPoly(layer, [fixed], 1.0, lineType=cv2.LINE_AA, shift=4)


def draw_ellipse_wrapped(layer, center_x, center_y, axes, start_angle, end_angle, value, y_offsets=(0,)):
    axes_fixed = (max(1, int(axes[0])), max(1, int(axes[1])))
    for x_offset in (-WIDTH, 0, WIDTH):
        for y_offset in y_offsets:
            center = (int(round(center_x + x_offset)), int(round(center_y + y_offset)))
            cv2.ellipse(layer, center, axes_fixed, 0.0, start_angle, end_angle, value, -1, cv2.LINE_AA)


def sample_column_widths(rng):
    for _ in range(20000):
        count = int(rng.integers(40, 61))
        raw = 12.0 + rng.gamma(1.6, 18.0, count)
        for index in range(count):
            for _ in range(30):
                if abs(raw[index] - raw[index - 1]) / max(raw[index], raw[index - 1]) >= 0.18:
                    break
                raw[index] = 12.0 + rng.gamma(1.6, 18.0)
        widths = raw * WIDTH / raw.sum()
        if widths.min() < 12.0 or widths.max() > 110.0:
            continue
        if widths.std() / widths.mean() < 0.45:
            continue
        neighbour = np.roll(widths, -1)
        if (np.abs(widths - neighbour) / np.maximum(widths, neighbour)).min() < 0.15:
            continue
        return widths
    raise RuntimeError("no column width set satisfied the constraints")


def sample_uneven_column_widths(rng):
    # Irregular runs of narrow (0.5x), ordinary (1x) and broad (2.5x) columns.
    width_scale = {"narrow": 0.5, "ordinary": 1.0, "broad": 2.5}
    for _ in range(20000):
        raw = []
        while sum(raw) < 1.6 * WIDTH:
            kind = rng.choice(["narrow", "ordinary", "broad"], p=[0.38, 0.34, 0.28])
            for _ in range(int(rng.integers(1, 4))):
                raw.append(width_scale[kind] * rng.uniform(0.8, 1.25))
        raw = np.array(raw)
        count = int(rng.integers(26, 41))
        if len(raw) < count:
            continue
        raw = raw[:count]
        widths = raw * WIDTH / raw.sum()
        if widths.min() < 9.0 or widths.max() > 170.0:
            continue
        if widths.std() / widths.mean() < 0.5:
            continue
        return widths
    raise RuntimeError("no uneven column width set satisfied the constraints")


def walk_forked_crack(layer, rng, start_x, start_y, length_px, heading_degrees, row_low, row_high, fork_depth):
    heading = math.radians(heading_degrees)
    x_position, y_position = start_x, start_y
    points = [(x_position, y_position)]
    travelled = 0.0
    while travelled < length_px:
        step = rng.uniform(8.0, 16.0)
        heading += math.radians(rng.normal(0.0, 9.0))
        heading += 0.2 * (math.radians(heading_degrees) - heading)
        next_x, next_y = x_position + math.cos(heading) * step, y_position + math.sin(heading) * step
        if next_y < row_low or next_y > row_high:
            break
        x_position, y_position = next_x, next_y
        points.append((x_position, y_position))
        travelled += step
    if len(points) < 3:
        return
    segment_count = len(points) - 1
    maximum_thickness = 3 if fork_depth == 0 else 2
    for index in range(segment_count):
        remaining = 1.0 - index / segment_count
        thickness = max(1, int(round(1 + (maximum_thickness - 1) * min(1.0, remaining * 1.6))))
        draw_wrapped_segment(layer, points[index], points[index + 1], thickness)
    if fork_depth > 0:
        return
    for _ in range(int(rng.integers(1, 4))):
        fork_index = int(rng.integers(1, max(2, int(len(points) * 0.75))))
        fork_x, fork_y = points[min(fork_index, len(points) - 1)]
        side = float(rng.choice([-1.0, 1.0]))
        fork_heading = heading_degrees + side * rng.uniform(20.0, 45.0)
        walk_forked_crack(layer, rng, fork_x, fork_y, length_px * rng.uniform(0.2, 0.5), fork_heading,
                          row_low, row_high, 1)


def build_rock_body(rng):
    period = BODY_ROWS
    total_rows = 3 * period
    y_offsets = (0, period, 2 * period)
    widths = sample_uneven_column_widths(rng)
    column_starts = np.concatenate([[0.0], np.cumsum(widths)[:-1]])
    column_shift = float(rng.uniform(0.0, WIDTH))
    canvas = np.zeros((total_rows, WIDTH), dtype=np.float32)
    rows_all = np.arange(total_rows, dtype=np.float32)[:, None]
    crevice_layer = np.zeros((total_rows, WIDTH), dtype=np.float32)
    wobble = periodic_noise(1, period, 35.0, 1.0, rng)[0]
    width_noise = periodic_noise(1, period, 25.0, 1.0, rng)[0]

    for index in range(len(widths)):
        left = column_shift + column_starts[index]
        left_wrapped = left % WIDTH
        width = float(widths[index])
        columns_continuous = np.arange(int(math.floor(left)), int(math.floor(left + width)))
        wrapped = columns_continuous % WIDTH
        along = (columns_continuous - left) / width
        peak = 0.35 + rng.uniform(-0.08, 0.08)
        distance = np.where(along < peak, (along - peak) / peak, (along - peak) / (1.0 - peak))
        bulge = np.clip(1.0 - distance ** 2, 0.0, 1.0).astype(np.float32)
        base = rng.uniform(120.0, 140.0)
        amplitude = rng.choice([1.0, 3.0, 8.0, 16.0, 24.0]) * rng.uniform(0.8, 1.2)
        segment_count = int(rng.choice([2, 3])) if rng.random() < 0.45 else 1
        slope = rng.uniform(-0.3, 0.3)
        if segment_count > 1:
            spacing = period / segment_count
            break_rows = np.sort((rng.uniform(0.0, period) + np.arange(segment_count) * spacing
                                  + rng.uniform(-0.2, 0.2, segment_count) * spacing) % period)
            shifted_rows = (rows_all - slope * (columns_continuous - left)[None, :]) % period
            segment_index = np.searchsorted(break_rows, shifted_rows) % segment_count
            segment_offsets = rng.uniform(-6.0, 6.0, segment_count)
            value = base + segment_offsets[segment_index] + amplitude * bulge[None, :]
            for break_row in break_rows:
                x_points = left_wrapped + np.arange(0.04 * width, 0.96 * width + 1.0, 8.0)
                progress = (x_points - left_wrapped) / width
                center_y = break_row + slope * (x_points - left_wrapped) + 2.0 * np.sin(x_points * 0.07)
                half = np.clip(np.sin(math.pi * progress), 0.2, 1.0) * rng.uniform(0.8, 2.0)
                top_points = np.stack([x_points, center_y - half], axis=1)
                bottom_points = np.stack([x_points, center_y + half], axis=1)
                draw_polygon_wrapped(crevice_layer, np.concatenate([top_points, bottom_points[::-1]]), y_offsets)
        else:
            value = base + amplitude * bulge[None, :] + np.zeros((total_rows, 1), dtype=np.float32)
        canvas[:, wrapped] = value

        full_run = rng.random() < 0.45
        run_length = float(period) if full_run else rng.uniform(0.25, 0.8) * period
        run_start = 0.0 if full_run else rng.uniform(0.0, period)
        sample_rows = np.linspace(run_start, run_start + run_length, int(run_length / 6.0) + 2)
        noise_offset = int(rng.integers(0, period))
        noise_index = (sample_rows.astype(int) + noise_offset) % period
        center_x = left_wrapped + 2.5 * wobble[noise_index]
        base_width = rng.uniform(5.0, 7.0) if rng.random() < 0.12 else rng.uniform(1.0, 4.0)
        crevice_width = np.clip(base_width * (0.75 + 0.25 * width_noise[noise_index]), 1.0, 7.0)
        if full_run:
            taper = np.ones_like(sample_rows)
        else:
            from_end = np.minimum(sample_rows - run_start, run_start + run_length - sample_rows)
            taper = np.clip(from_end / 50.0, 0.15, 1.0)
        half_width = 0.5 * crevice_width * taper
        left_points = np.stack([center_x - half_width, sample_rows], axis=1)
        right_points = np.stack([center_x + half_width, sample_rows], axis=1)
        draw_polygon_wrapped(crevice_layer, np.concatenate([left_points, right_points[::-1]]), y_offsets)

    grain = np.tile(periodic_noise(period, WIDTH, 2.0, 2.0, rng), (3, 1))
    tone = np.tile(periodic_noise(period, WIDTH, 25.0, 70.0, rng), (3, 1))
    canvas = canvas + 6.0 * grain + 8.0 * tone

    crevice_layer = np.clip(crevice_layer, 0.0, 1.0)
    crevice_soft = cv2.GaussianBlur(crevice_layer, (0, 0), 1.1)
    occlusion = cv2.GaussianBlur(crevice_layer, (0, 0), 7.0)
    canvas = canvas - 42.0 * occlusion
    canvas = canvas * (1.0 - 0.94 * crevice_soft) + 24.0 * 0.94 * crevice_soft

    fissure_layer = np.zeros((total_rows, WIDTH), dtype=np.float32)
    for _ in range(ROCK_MAIN_CRACK_COUNT):
        start_x = rng.uniform(0.0, WIDTH)
        length_fraction = 0.15 + 0.70 * rng.beta(1.2, 2.2)
        length_px = length_fraction * period
        start_y = rng.uniform(period + 14.0, 2 * period - 14.0 - length_px)
        walk_forked_crack(fissure_layer, rng, start_x, start_y, length_px, 90.0 + rng.uniform(-18.0, 18.0),
                          period + 12, 2 * period - 12, 0)
    fissure_soft = cv2.GaussianBlur(np.clip(fissure_layer, 0.0, 1.0), (0, 0), 0.6)
    canvas = canvas * (1.0 - 0.9 * fissure_soft) + 26.0 * 0.9 * fissure_soft

    return canvas[period:2 * period], widths


def assemble_banded_image(body):
    image = np.zeros((HEIGHT, WIDTH), dtype=np.float32)
    image[LIP_ROWS:BODY_END_ROW] = body
    image[:LIP_ROWS] = body[-LIP_ROWS:]
    image[BODY_END_ROW:] = body[:HEIGHT - BODY_END_ROW]
    return image


def apply_uneven_foot(image, rng, foot_value, mound_count, pile_count, pebble_count):
    rows_index = np.arange(HEIGHT, dtype=np.float32)[:, None]
    baseline = 902.0 + 7.0 * periodic_noise(1, WIDTH, 30.0, 1.0, rng)[0]
    foot_mask = (rows_index >= baseline[None, :]).astype(np.float32)
    for _ in range(mound_count):
        center_x = rng.uniform(0.0, WIDTH)
        half_width = rng.uniform(20.0, 100.0)
        height = rng.uniform(18.0, 78.0)
        center_y = 903.0 + rng.uniform(0.0, 14.0)
        for lump in range(int(rng.integers(1, 4))):
            lump_scale = 1.0 if lump == 0 else rng.uniform(0.5, 0.8)
            lump_x = center_x + (rng.uniform(-0.5, 0.5) * half_width if lump > 0 else 0.0)
            draw_ellipse_wrapped(foot_mask, lump_x % WIDTH, center_y, (half_width * lump_scale, height * lump_scale),
                                 180.0, 360.0, 1.0)
    foot_mask = np.clip(foot_mask, 0.0, 1.0)
    foot_color = foot_value + 8.0 * periodic_noise(HEIGHT, WIDTH, 4.0, 4.0, rng)
    foot_color = foot_color - 22.0 * np.clip((rows_index - 860.0) / 160.0, 0.0, 1.0)
    rim = np.clip(foot_mask - np.roll(foot_mask, 4, axis=0), 0.0, 1.0)
    foot_color = foot_color + 22.0 * rim
    outline = np.clip(np.roll(foot_mask, -3, axis=0) - foot_mask, 0.0, 1.0)
    image = image * (1.0 - foot_mask) + foot_color * foot_mask
    image = image * (1.0 - 0.65 * outline) + 34.0 * 0.65 * outline

    snow_layer = np.zeros((HEIGHT, WIDTH), dtype=np.float32)
    for _ in range(pile_count):
        center_x = rng.uniform(0.0, WIDTH)
        half_width = rng.uniform(15.0, 60.0)
        height = rng.uniform(8.0, 40.0)
        center_y = 912.0 + rng.uniform(0.0, 55.0)
        draw_ellipse_wrapped(snow_layer, center_x, center_y, (half_width, height), 180.0, 360.0, 1.0)
        draw_ellipse_wrapped(snow_layer, center_x, center_y, (half_width, height * 0.3), 0.0, 180.0, 1.0)
    snow_layer = np.clip(snow_layer, 0.0, 1.0)
    snow_outline = np.clip(cv2.dilate(snow_layer, np.ones((5, 5), dtype=np.uint8)) - snow_layer, 0.0, 1.0)
    snow_color = 224.0 - 26.0 * np.clip((rows_index - 930.0) / 90.0, 0.0, 1.0)
    image = image * (1.0 - 0.6 * snow_outline) + 70.0 * 0.6 * snow_outline
    image = image * (1.0 - snow_layer) + snow_color * snow_layer

    pebble_canvas = np.ascontiguousarray(np.clip(image, 0, 255).astype(np.uint8))
    for _ in range(pebble_count):
        center_x = int(rng.integers(0, WIDTH))
        center_y = int(rng.integers(880, HEIGHT - 8))
        axes = (int(rng.integers(3, 10)), int(rng.integers(3, 8)))
        angle = float(rng.uniform(-25, 25))
        fill = int(rng.integers(85, 126))
        for x_offset in (-WIDTH, 0, WIDTH):
            center = (center_x + x_offset, center_y)
            cv2.ellipse(pebble_canvas, center, axes, angle, 0, 360, 30, -1, cv2.LINE_AA)
            cv2.ellipse(pebble_canvas, center, (max(2, axes[0] - 2), max(2, axes[1] - 2)), angle, 0, 360, fill, -1,
                        cv2.LINE_AA)
            cv2.ellipse(pebble_canvas, (center[0] - 2, center[1] - 2), (max(2, axes[0] // 2), max(1, axes[1] // 3)),
                        angle, 180, 360, min(255, fill + 25), 1, cv2.LINE_AA)
    return pebble_canvas.astype(np.float32)


def apply_gentle_foot_darkening(image, rng):
    # Multiplicative so the body's column crevices keep reading through the darkened band.
    band_depth = 0.4 * PIXELS_PER_METER + 0.8 * PIXELS_PER_METER * (
        0.5 + 0.5 * np.clip(periodic_noise(1, WIDTH, 90.0, 1.0, rng)[0] * 0.8, -1.0, 1.0))
    rows_from_bottom = (HEIGHT - 1 - np.arange(HEIGHT, dtype=np.float32))[:, None]
    ramp = np.clip(1.0 - rows_from_bottom / band_depth[None, :], 0.0, 1.0)
    ramp = ramp * ramp * (3.0 - 2.0 * ramp)
    darkened = image * (1.0 - 0.28 * ramp)

    pebble_canvas = np.ascontiguousarray(np.clip(darkened, 0, 255).astype(np.uint8))
    for _ in range(7):
        center_x = int(rng.integers(0, WIDTH))
        center_y = int(rng.integers(HEIGHT - 60, HEIGHT - 8))
        axes = (int(rng.integers(3, 7)), int(rng.integers(2, 5)))
        fill = int(rng.integers(120, 165))
        for x_offset in (-WIDTH, 0, WIDTH):
            center = (center_x + x_offset, center_y)
            cv2.ellipse(pebble_canvas, center, axes, 0.0, 0, 360, 40, -1, cv2.LINE_AA)
            cv2.ellipse(pebble_canvas, center, (max(1, axes[0] - 1), max(1, axes[1] - 1)), 0.0, 0, 360, fill, -1,
                        cv2.LINE_AA)
    return pebble_canvas.astype(np.float32)


def apply_ragged_lip(image, rng, lip_image):
    large = periodic_noise(1, WIDTH, 70.0, 1.0, rng)[0]
    medium = periodic_noise(1, WIDTH, 18.0, 1.0, rng)[0]
    small = periodic_noise(1, WIDTH, 4.0, 1.0, rng)[0]
    edge_row = np.clip(125.0 + 38.0 * large + 16.0 * medium + 5.0 * small, 52.0, 198.0)
    rows_index = np.arange(HEIGHT, dtype=np.float32)[:, None]
    lip_mask = (rows_index < edge_row[None, :]).astype(np.float32)
    bite_layer = np.zeros((HEIGHT, WIDTH), dtype=np.float32)
    overhang_layer = np.zeros((HEIGHT, WIDTH), dtype=np.float32)
    for _ in range(16):
        column = int(rng.integers(0, WIDTH))
        radius = rng.uniform(5.0, 22.0)
        draw_ellipse_wrapped(bite_layer, column, edge_row[column] - radius * 0.2, (radius * 1.4, radius * 0.8),
                             0.0, 360.0, 1.0)
    for _ in range(12):
        column = int(rng.integers(0, WIDTH))
        radius = rng.uniform(6.0, 20.0)
        draw_ellipse_wrapped(overhang_layer, column, edge_row[column] + radius * 0.4, (radius * 1.6, radius * 0.7),
                             0.0, 360.0, 1.0)
    lip_mask = np.clip(lip_mask * (1.0 - bite_layer) + overhang_layer, 0.0, 1.0)
    lip_mask[LIP_ROWS:] = 0.0
    lip_mask = cv2.GaussianBlur(lip_mask, (0, 0), 0.8)
    outline = np.clip(cv2.dilate(lip_mask, np.ones((5, 5), dtype=np.uint8)) - lip_mask, 0.0, 1.0)
    outline[LIP_ROWS:] = 0.0
    image = image * (1.0 - lip_mask) + lip_image * lip_mask
    image = image * (1.0 - 0.75 * outline) + 38.0 * 0.75 * outline
    print("lip edge row min %.0f max %.0f std %.1f" % (edge_row.min(), edge_row.max(), edge_row.std()))
    return image


ROCK_SOFT_FOLD_AMPLITUDE = 9.0
ROCK_SOFT_STRATA_AMPLITUDE = 0.0  # was 3.5; the shader mirrors the body vertically, so no horizontal banding (noise still drawn to keep the rng stream)
ROCK_SOFT_CRACK_COUNT = 7
ROCK_SOFT_CRACK_VALUE = 78.0
ROCK_SOFT_CRACK_STRENGTH = 0.75


def build_rock_soft_body(body_rng):
    # One dark mass: broad vertical folds with no hard column edges; cracks are few, thin and fade along their length.
    folds = periodic_noise(BODY_ROWS, WIDTH, 26.0, 300.0, body_rng)
    wide_folds = periodic_noise(BODY_ROWS, WIDTH, 70.0, 180.0, body_rng)
    strata = periodic_noise(BODY_ROWS, WIDTH, 120.0, 45.0, body_rng)
    cloud = periodic_noise(BODY_ROWS, WIDTH, 30.0, 30.0, body_rng)
    grain = periodic_noise(BODY_ROWS, WIDTH, 1.6, 1.6, body_rng)
    body = (ROCK_BODY_TARGET + ROCK_SOFT_FOLD_AMPLITUDE * (0.7 * folds + 0.5 * wide_folds)
            + ROCK_SOFT_STRATA_AMPLITUDE * strata + 3.0 * cloud + 1.5 * grain)

    period = BODY_ROWS
    crack_layer = np.zeros((3 * period, WIDTH), dtype=np.float32)
    for _ in range(ROCK_SOFT_CRACK_COUNT):
        length_px = (0.3 + 0.6 * body_rng.beta(1.3, 1.8)) * period
        start_y = body_rng.uniform(period + 14.0, 2 * period - 14.0 - length_px)
        walk_forked_crack(crack_layer, body_rng, body_rng.uniform(0.0, WIDTH), start_y, length_px,
                          90.0 + body_rng.uniform(-14.0, 14.0), period + 12, 2 * period - 12, 0)
    crack_alpha = cv2.GaussianBlur(np.clip(crack_layer[period:2 * period], 0.0, 1.0), (0, 0), 1.2)
    fade = smoothstep(-2.2, -0.2, periodic_noise(BODY_ROWS, WIDTH, 6.0, 90.0, body_rng))
    crack_alpha = crack_alpha * fade * ROCK_SOFT_CRACK_STRENGTH
    return body * (1.0 - crack_alpha) + ROCK_SOFT_CRACK_VALUE * crack_alpha


def build_rock():
    rng = np.random.default_rng(1109)
    build_rock_body(rng)  # kept only to advance the shared rng so the foot and lip stay identical
    body = build_rock_soft_body(np.random.default_rng(1811))
    widths = np.array([1.0])
    raw_mean = float(body.mean())
    body = body + (ROCK_BODY_TARGET - raw_mean)
    image = assemble_banded_image(body)
    # The old mound foot is still run so the shared rng stream (and therefore the lip) stays byte-identical.
    apply_uneven_foot(image, rng, 95.0, int(rng.integers(14, 21)), int(rng.integers(8, 13)), 40)
    image = apply_gentle_foot_darkening(image, np.random.default_rng(4471))
    lip_image = 200.0 + 8.0 * periodic_noise(HEIGHT, WIDTH, 8.0, 6.0, rng)
    chips = (periodic_noise(HEIGHT, WIDTH, 5.0, 5.0, rng) > 2.3).astype(np.float32)
    lip_image = lip_image * (1.0 - 0.45 * chips)
    image = apply_ragged_lip(image, rng, lip_image)
    print("Rock ink coverage %.2f %% (body < 60)" % (100.0 * float((body < 60.0).mean())))
    print("Rock raw body mean %.1f -> %.1f, columns %d, width min %.0f max %.0f CV %.3f"
          % (raw_mean, ROCK_BODY_TARGET, len(widths), widths.min(), widths.max(), widths.std() / widths.mean()))
    return np.clip(image, 0, 255).astype(np.uint8)


def sample_course_heights(rng):
    for _ in range(20000):
        count = int(rng.integers(4, 9))
        heights = rng.uniform(50.0, 180.0, count)
        heights = heights / heights.sum() * BODY_ROWS
        if heights.min() >= 50.0 and heights.max() <= 180.0 and heights.std() / heights.mean() >= 0.25:
            return heights
    raise RuntimeError("no course height set satisfied the constraints")


def sample_block_widths(rng):
    for _ in range(20000):
        widths = []
        total = 0.0
        while total < WIDTH:
            widths.append(float(rng.uniform(100.0, 380.0)))
            total += widths[-1]
        scaled = np.array(widths) * WIDTH / total
        if scaled.min() >= 100.0 and scaled.max() <= 380.0:
            return scaled
    raise RuntimeError("no block width set satisfied the constraints")


def build_course_lines(rng, heights):
    starts = np.concatenate([[0.0], np.cumsum(heights)[:-1]])
    lines = []
    fades = []
    for index in range(len(heights)):
        smooth = periodic_noise(1, WIDTH, rng.uniform(150.0, 300.0), 1.0, rng)[0]
        gradient = np.abs(np.gradient(smooth)).max()
        amplitude = min(0.052 / (gradient + 1e-9), 28.0)
        fine = periodic_noise(1, WIDTH, 9.0, 1.0, rng)[0] * 1.3
        lines.append(starts[index] + smooth * amplitude + fine)
        fades.append(smoothstep(-1.0, -0.45, periodic_noise(1, WIDTH, 80.0, 1.0, rng)[0]))
    lines.append(lines[0] + BODY_ROWS)
    fades.append(fades[0])
    return lines, fades


def build_course_blocks(rng):
    widths = sample_block_widths(rng)
    first_position = rng.uniform(0.0, WIDTH)
    positions = first_position + np.concatenate([[0.0], np.cumsum(widths)])
    slants = rng.uniform(-0.07, 0.07, len(widths))
    gaps = np.where(rng.random(len(widths)) < 0.12, 0.0, 1.2)
    slants = np.append(slants, slants[0])
    gaps = np.append(gaps, gaps[0])
    blocks = []
    for index in range(len(widths)):
        blocks.append(dict(top_shift=rng.uniform(-14.0, 14.0), bottom_shift=rng.uniform(-14.0, 14.0), left_position=positions[index], left_slant=slants[index], left_gap=gaps[index],
                           right_position=positions[index + 1], right_slant=slants[index + 1],
                           right_gap=gaps[index + 1], offset=rng.uniform(-18.0, 18.0), tilt=rng.uniform(-8.0, 8.0),
                           shadow_width=rng.uniform(4.0, 10.0), corner_radius=rng.uniform(9.0, 18.0)))
    return blocks


def paint_course_blocks(canvas, grain, blotch, course, repeat):
    total_rows = canvas.shape[0]
    top_line, bottom_line = course["top_line"], course["bottom_line"]
    fade_top, fade_bottom, middle_row = course["fade_top"], course["fade_bottom"], course["middle_row"]
    row_low = int(math.floor(top_line.min())) - 2
    row_high = int(math.ceil(bottom_line.max())) + 3
    rows_local = np.arange(row_low, row_high)
    rows_canvas = rows_local + repeat * BODY_ROWS
    valid = (rows_canvas >= 0) & (rows_canvas < total_rows)
    rows_local, rows_canvas = rows_local[valid], rows_canvas[valid]
    if rows_local.size == 0:
        return
    rows_column = rows_local.astype(np.float32)[:, None]
    for block in course["blocks"]:
        columns = np.arange(int(math.floor(block["left_position"])) - 14, int(math.ceil(block["right_position"])) + 15)
        wrapped = columns % WIDTH
        columns_row = columns.astype(np.float32)[None, :]
        left_edge = block["left_position"] + block["left_slant"] * (rows_column - middle_row)
        right_edge = block["right_position"] + block["right_slant"] * (rows_column - middle_row)
        across_left = columns_row - left_edge
        across_right = right_edge - columns_row
        from_top = rows_column - top_line[wrapped][None, :] - block["top_shift"]
        from_bottom = bottom_line[wrapped][None, :] + block["bottom_shift"] - rows_column
        fade_t = fade_top[wrapped][None, :]
        fade_b = fade_bottom[wrapped][None, :]
        inside = ((from_top >= 2.4 * fade_t) & (from_bottom > 2.4 * fade_b)
                  & (across_left >= block["left_gap"]) & (across_right > block["right_gap"]))
        far = np.float32(999.0)
        corner_x = np.minimum(np.where(block["left_gap"] > 0, across_left, far),
                              np.where(block["right_gap"] > 0, across_right, far))
        corner_y = np.minimum(np.where(fade_t > 0.5, from_top, far), np.where(fade_b > 0.5, from_bottom, far))
        radius = block["corner_radius"]
        clipped = (corner_x < radius) & (corner_y < radius) & (((radius - corner_x) ** 2 + (radius - corner_y) ** 2) > radius ** 2)
        inside = inside & ~clipped
        index_grid = np.ix_(rows_canvas, wrapped)
        height = from_top + from_bottom + 1e-3
        value = (STRATA_BLOCK_BASE + block["offset"] + 9.0 * grain[index_grid] + 11.0 * blotch[index_grid]
                 + block["tilt"] * (from_top / height - 0.5))
        top_light = smoothstep(0.0, 1.0, np.clip(1.0 - from_top / 8.0, 0.0, 1.0)) * fade_t
        bottom_shadow = smoothstep(0.0, 1.0, np.clip(1.0 - from_bottom / block["shadow_width"], 0.0, 1.0)) * fade_b
        left_weight = 0.6 if block["left_gap"] > 0 else 0.1
        right_weight = 0.6 if block["right_gap"] > 0 else 0.1
        left_light = smoothstep(0.0, 1.0, np.clip(1.0 - across_left / 4.0, 0.0, 1.0)) * left_weight
        right_shadow = smoothstep(0.0, 1.0, np.clip(1.0 - across_right / (0.7 * block["shadow_width"]), 0.0, 1.0)) * right_weight
        value = value + 30.0 * top_light + 14.0 * left_light - 28.0 * bottom_shadow - 16.0 * right_shadow
        canvas[index_grid] = np.where(inside, value, canvas[index_grid])


STRATA_BLOCK_BASE = 140.0


def build_strata_legacy():
    rng = np.random.default_rng(4207)
    period = BODY_ROWS
    total_rows = 3 * period
    y_offsets = (0, period, 2 * period)
    heights = sample_course_heights(rng)
    lines, fades = build_course_lines(rng, heights)
    courses = []
    for index in range(len(heights)):
        top_line, bottom_line = lines[index].astype(np.float32), lines[index + 1].astype(np.float32)
        courses.append(dict(top_line=top_line, bottom_line=bottom_line, fade_top=fades[index].astype(np.float32),
                            fade_bottom=fades[index + 1].astype(np.float32),
                            middle_row=float(0.5 * (top_line.mean() + bottom_line.mean())),
                            blocks=build_course_blocks(rng)))
    grain = np.tile(periodic_noise(period, WIDTH, 2.5, 2.5, rng), (3, 1)).astype(np.float32)
    blotch = np.tile(periodic_noise(period, WIDTH, 40.0, 14.0, rng), (3, 1)).astype(np.float32)
    canvas = np.full((total_rows, WIDTH), MORTAR_VALUE, dtype=np.float32)
    for repeat in range(3):
        for course in courses:
            paint_course_blocks(canvas, grain, blotch, course, repeat)

    chip_count = int(rng.integers(3, 7))
    for _ in range(chip_count):
        course = courses[int(rng.integers(0, len(courses)))]
        block = course["blocks"][int(rng.integers(0, len(course["blocks"])))]
        use_left = rng.random() < 0.5
        position = block["left_position"] if use_left else block["right_position"]
        slant = block["left_slant"] if use_left else block["right_slant"]
        corner_y = float(course["top_line"][int(position) % WIDTH])
        corner_x = position + slant * (corner_y - course["middle_row"])
        radius = rng.uniform(12.0, 30.0)
        side = 1.0 if use_left else -1.0
        draw_ellipse_wrapped(canvas, (corner_x + side * radius * 0.3) % WIDTH, corner_y + radius * 0.2,
                             (radius, radius), 0.0, 360.0, 44.0, y_offsets)
        draw_ellipse_wrapped(canvas, (corner_x + side * radius * 0.3) % WIDTH, corner_y + radius * 0.2 + 2.0,
                             (radius - 4.0, radius - 4.0), 0.0, 360.0, 78.0, y_offsets)
    for _ in range(int(rng.integers(2, 4))):
        course = courses[int(rng.integers(0, len(courses)))]
        recess_x = rng.uniform(0.0, WIDTH)
        top_y = float(course["top_line"][int(recess_x)])
        bottom_y = float(course["bottom_line"][int(recess_x)])
        axes_y = min(rng.uniform(14.0, 26.0), 0.3 * (bottom_y - top_y))
        axes_x = rng.uniform(30.0, 60.0)
        center_y = 0.5 * (top_y + bottom_y)
        draw_ellipse_wrapped(canvas, recess_x, center_y, (axes_x, axes_y), 0.0, 360.0, 42.0, y_offsets)
        draw_ellipse_wrapped(canvas, recess_x, center_y + 3.0, (axes_x - 5.0, max(2.0, axes_y - 5.0)), 0.0, 360.0,
                             66.0, y_offsets)

    crack_layer = np.zeros((total_rows, WIDTH), dtype=np.float32)
    for _ in range(22):
        walk_crack(crack_layer, rng, rng.uniform(0.0, WIDTH), rng.uniform(period + 30.0, 2 * period - 30.0),
                   rng.uniform(50.0, 160.0), rng.uniform(-30.0, 30.0), "vertical", 1, period + 12, 2 * period - 12)
    crack_soft = cv2.GaussianBlur(np.clip(crack_layer, 0.0, 1.0), (0, 0), 0.6)
    canvas = canvas * (1.0 - 0.7 * crack_soft) + 40.0 * 0.7 * crack_soft

    body = canvas[period:2 * period]
    raw_mean = float(body.mean())
    body = body + (STRATA_BODY_TARGET - raw_mean)
    image = assemble_banded_image(body)
    image = apply_uneven_foot(image, rng, 100.0, int(rng.integers(12, 19)), int(rng.integers(6, 11)), 55)
    lip_image = 0.80 * 255.0 + 7.0 * periodic_noise(HEIGHT, WIDTH, 8.0, 5.0, rng)
    pit_layer = np.zeros((HEIGHT, WIDTH), dtype=np.float32)
    for _ in range(26):
        draw_ellipse_wrapped(pit_layer, rng.integers(0, WIDTH), rng.integers(20, LIP_ROWS - 40),
                             (int(rng.integers(3, 8)), int(rng.integers(2, 5))), 0.0, 360.0, 1.0)
    lip_image = lip_image * (1.0 - 0.6 * pit_layer)
    image = apply_ragged_lip(image, rng, lip_image)
    heights_cv = heights.std() / heights.mean()
    print("Strata raw body mean %.1f -> %.1f, courses %d, height min %.0f max %.0f CV %.3f"
          % (raw_mean, STRATA_BODY_TARGET, len(heights), heights.min(), heights.max(), heights_cv))
    return np.clip(image, 0, 255).astype(np.uint8)


STRATA_STONE_TARGET = 118.0
STRATA_CONTRAST = 1.7
STRATA_CRACK_VALUE = 35.0
STRATA_TALL_FORM_COUNT = 5
STRATA_SHORT_FORM_COUNT = 2


def unit_periodic_noise(sigma, rng):
    field = periodic_noise(BODY_ROWS, WIDTH, sigma, sigma, rng).astype(np.float32)
    return field / (field.std() + 1e-9)


def sample_rock_form_seeds(rng):
    spacing = WIDTH / STRATA_TALL_FORM_COUNT
    offset = rng.uniform(0.0, WIDTH)
    seeds = []
    for index in range(STRATA_TALL_FORM_COUNT):
        seeds.append((offset + (index + 0.5) * spacing + rng.uniform(-0.2, 0.2) * spacing,
                      rng.uniform(0.0, 1.0) * BODY_ROWS, 0.62 + rng.uniform(-0.08, 0.1)))
    for _ in range(STRATA_SHORT_FORM_COUNT):
        seeds.append((rng.uniform(0.0, WIDTH), rng.uniform(0.0, 1.0) * BODY_ROWS, 1.0))
    return seeds


def distance_since_label_changed(labels):
    # Pixels counted down each column since the form label last changed; two passes make it wrap vertically.
    row_count = labels.shape[0]
    distance = np.zeros(labels.shape, dtype=np.float32)
    running = np.zeros(labels.shape[1], dtype=np.float32)
    for row in range(2 * row_count):
        current = row % row_count
        previous = (row - 1) % row_count
        running = np.where(labels[current] == labels[previous], running + 1.0, 0.0)
        if row >= row_count:
            distance[current] = running
    return distance


def draw_secondary_fractures(mask, rng, seed_x, seed_y, form_width):
    for _ in range(int(rng.integers(2, 4))):
        angled = rng.random() < 0.3
        lean = rng.uniform(-12.0, 12.0)
        if angled:
            lean += rng.uniform(25.0, 45.0) * rng.choice([-1.0, 1.0])
        heading = math.radians(90.0 + lean)
        length = rng.uniform(0.25, 0.7) * BODY_ROWS
        x = seed_x + rng.uniform(-0.35, 0.35) * form_width
        y = seed_y + rng.uniform(-0.45, 0.45) * BODY_ROWS
        travelled = 0.0
        while travelled < length:
            step = rng.uniform(12.0, 28.0)
            heading += math.radians(rng.normal(0.0, 6.0))
            next_x, next_y = x + math.cos(heading) * step, y + math.sin(heading) * step
            if next_y < 4.0 or next_y > BODY_ROWS - 4.0:
                break
            # Tapered: both ends fade out instead of ending in a blunt stroke.
            ramp = min(1.0, travelled / 60.0, (length - travelled) / 60.0)
            segment = np.zeros_like(mask)
            draw_wrapped_segment(segment, (x, y), (next_x, next_y), 1)
            np.maximum(mask, segment * max(0.35, ramp), out=mask)
            x, y = next_x, next_y
            travelled += step


def build_strata():
    rng = np.random.default_rng(4207)
    seeds = sample_rock_form_seeds(rng)
    rows = np.arange(BODY_ROWS, dtype=np.float32)[:, None]
    columns = np.arange(WIDTH, dtype=np.float32)[None, :]
    warp_x = 30.0 * unit_periodic_noise(45.0, rng) + 4.0 * unit_periodic_noise(7.0, rng)
    warp_y = 30.0 * unit_periodic_noise(45.0, rng) + 4.0 * unit_periodic_noise(7.0, rng)
    distances = np.empty((len(seeds), BODY_ROWS, WIDTH), dtype=np.float32)
    for index, (seed_x, seed_y, vertical_weight) in enumerate(seeds):
        delta_x = ((columns + warp_x - seed_x + WIDTH / 2.0) % WIDTH) - WIDTH / 2.0
        delta_y = ((rows + warp_y - seed_y + BODY_ROWS / 2.0) % BODY_ROWS) - BODY_ROWS / 2.0
        distances[index] = np.hypot(delta_x, delta_y * vertical_weight)
    labels = np.argmin(distances, axis=0).astype(np.int32)

    form_bases = np.array([rng.uniform(-10.0, 10.0) for _ in seeds], dtype=np.float32)
    lit_gains = np.array([rng.uniform(18.0, 28.0) for _ in seeds], dtype=np.float32)
    shade_gains = np.array([rng.uniform(15.0, 25.0) for _ in seeds], dtype=np.float32)

    # Per-column band heights keep the lit top faces irregular (0.3-0.9 m) instead of a uniform strip.
    column_wobble = periodic_noise(1, WIDTH, 30.0, 1.0, rng)[0]
    column_wobble = smoothstep(-1.5, 1.5, column_wobble)[None, :]
    edge_wobble = 0.85 + 0.15 * unit_periodic_noise(16.0, rng)
    lit_height = (0.3 + 0.6 * column_wobble) * PIXELS_PER_METER * edge_wobble
    distance_from_top = distance_since_label_changed(labels)
    top_lit = np.clip((lit_height - distance_from_top) / 3.0, 0.0, 1.0)

    distance_from_bottom = distance_since_label_changed(labels[::-1])[::-1]
    underside_height = (0.25 + 0.35 * (1.0 - column_wobble)) * PIXELS_PER_METER * edge_wobble
    underside = np.clip((underside_height - distance_from_bottom) / 3.0, 0.0, 1.0) * (1.0 - top_lit)

    side_distance = distance_since_label_changed(np.ascontiguousarray(labels.T)).T
    side_height = 28.0 * (0.7 + 0.3 * unit_periodic_noise(9.0, rng))
    side_lit = np.clip((side_height - side_distance) / 3.0, 0.0, 1.0) * (1.0 - top_lit) * (1.0 - underside)

    canvas = STRATA_STONE_TARGET + form_bases[labels]
    canvas = canvas + top_lit * lit_gains[labels] + 0.4 * side_lit * lit_gains[labels]
    canvas = canvas - underside * shade_gains[labels]
    mottling = periodic_noise(BODY_ROWS, WIDTH, 40.0, 12.0, rng).astype(np.float32)
    canvas = canvas + 4.0 * mottling

    fade_noise = unit_periodic_noise(40.0, rng)
    boundary = np.zeros((BODY_ROWS, WIDTH), dtype=np.float32)
    boundary[labels != np.roll(labels, 1, axis=0)] = 1.0
    boundary[labels != np.roll(labels, 1, axis=1)] = 1.0
    boundary_alpha = np.clip(cv2.GaussianBlur(boundary, (0, 0), 0.7) * 1.6, 0.0, 1.0)
    boundary_alpha = boundary_alpha * smoothstep(-0.9, 0.2, fade_noise)

    fracture_mask = np.zeros((BODY_ROWS, WIDTH), dtype=np.float32)
    for seed_x, seed_y, vertical_weight in seeds:
        draw_secondary_fractures(fracture_mask, rng, seed_x, seed_y, WIDTH / STRATA_TALL_FORM_COUNT)
    fracture_alpha = np.clip(cv2.GaussianBlur(fracture_mask, (0, 0), 0.6) * 1.5, 0.0, 1.0)

    occlusion = cv2.GaussianBlur(np.maximum(boundary_alpha, fracture_alpha), (0, 0), 4.0)
    canvas = canvas - 9.0 * occlusion
    crack_alpha = np.maximum(boundary_alpha, fracture_alpha) * 0.9
    canvas = canvas * (1.0 - crack_alpha) + STRATA_CRACK_VALUE * crack_alpha

    raw_mean = float(canvas.mean())
    body = canvas + (STRATA_STONE_TARGET - raw_mean)
    # The round 7 capture's open wall spread was half the reference's (.04-.07 vs .14 luminance), so lift form contrast.
    body = STRATA_STONE_TARGET + (body - STRATA_STONE_TARGET) * STRATA_CONTRAST
    print("Strata body std %.1f" % float(body.std()))
    image = assemble_banded_image(body)
    image = apply_uneven_foot(image, rng, 85.0, int(rng.integers(12, 19)), int(rng.integers(6, 11)), 55)
    lip_image = 0.67 * 255.0 + 5.0 * periodic_noise(HEIGHT, WIDTH, 8.0, 5.0, rng)
    image = apply_ragged_lip(image, rng, lip_image)
    print("Strata raw body mean %.1f -> %.1f, forms %d" % (raw_mean, STRATA_STONE_TARGET, len(seeds)))
    return np.clip(image, 0, 255).astype(np.uint8)


PLATEAU_SEED = 61
PLATEAU_WARM_FADE_START_ROW = 464
PLATEAU_WARM_END_ROW = 512
PLATEAU_INK_VALUE = 0.08
PLATEAU_MASS_COLUMNS = 8
PLATEAU_MASS_ROW_SPACING = 230.0
PLATEAU_VERTICAL_BIAS = 0.5
PLATEAU_WARM_MASS_CHANCE = 0.5
PLATEAU_TARGET_BODY_MEAN = 0.50
PLATEAU_LIP_VALUE = 0.58
PLATEAU_TONE_COMPRESSION = 0.25
PLATEAU_TONE_CEILING = 0.18
PLATEAU_WRAP_PAD = 24
PLATEAU_PREVIEW_DIRECTORY = os.path.join(os.path.dirname(os.path.abspath(__file__)), "previews")
PLATEAU_PREVIEW_PATH = os.path.join(PLATEAU_PREVIEW_DIRECTORY, "plateau_face_preview.png")
PLATEAU_SCREEN_PREVIEW_PATH = os.path.join(PLATEAU_PREVIEW_DIRECTORY, "plateau_face_screen_preview.png")
PLATEAU_SCREEN_PIXELS_PER_METER = 50.0


def filter_wrapped(image, operation):
    # cv2 filters do not wrap horizontally; pad with the opposite edge so the seam stays seamless.
    pad = PLATEAU_WRAP_PAD
    padded = np.concatenate([image[:, -pad:], image, image[:, :pad]], axis=1)
    return operation(padded)[:, pad:-pad]


def dilate_wrapped(mask, diameter):
    kernel = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (diameter, diameter))
    return filter_wrapped(mask, lambda padded: cv2.dilate(padded, kernel))


def blur_wrapped(image, sigma):
    return filter_wrapped(image, lambda padded: cv2.GaussianBlur(padded, (0, 0), sigma))


def sample_plateau_mass_seeds(rng):
    seeds = []
    row_count = int(math.ceil(HEIGHT / PLATEAU_MASS_ROW_SPACING)) + 1
    column_width = WIDTH / PLATEAU_MASS_COLUMNS
    for column in range(PLATEAU_MASS_COLUMNS):
        stagger = rng.uniform(0.0, PLATEAU_MASS_ROW_SPACING)
        for row in range(-1, row_count):
            seed_x = (column + rng.uniform(0.1, 0.9)) * column_width
            seed_y = row * PLATEAU_MASS_ROW_SPACING + stagger + rng.uniform(-0.2, 0.2) * PLATEAU_MASS_ROW_SPACING
            seeds.append((seed_x, seed_y))
    return np.array(seeds, np.float32)


def build_plateau_mass_labels(seeds):
    # Squashed vertical distance makes every fracture lean near-vertical; wrapped seed copies make the strip tile.
    grid_x, grid_y = np.meshgrid(np.arange(WIDTH, dtype=np.float32), np.arange(HEIGHT, dtype=np.float32))
    best_distance = np.full((HEIGHT, WIDTH), np.inf, np.float32)
    labels = np.zeros((HEIGHT, WIDTH), np.int32)
    relative_x = np.zeros((HEIGHT, WIDTH), np.float32)
    relative_y = np.zeros((HEIGHT, WIDTH), np.float32)
    for shift_x in (-WIDTH, 0, WIDTH):
        for seed_index, (seed_x, seed_y) in enumerate(seeds):
            delta_x = grid_x - (seed_x + shift_x)
            delta_y = grid_y - seed_y
            distance = delta_x * delta_x + (PLATEAU_VERTICAL_BIAS * delta_y) ** 2
            closer = distance < best_distance
            best_distance = np.where(closer, distance, best_distance)
            labels = np.where(closer, seed_index, labels)
            relative_x = np.where(closer, delta_x, relative_x)
            relative_y = np.where(closer, delta_y, relative_y)
    return labels, relative_x, relative_y


def shade_plateau_masses(labels, relative_x, relative_y, mass_count, rng):
    # One draw per mass keeps the rng stream (and the layout) unchanged; quantile map skews dark: 55% < 0.42, 15% > 0.58.
    quantile = rng.uniform(0.0, 1.0, mass_count)
    base_value = np.where(quantile < 0.55, 0.26 + quantile / 0.55 * 0.16,
                          np.where(quantile < 0.85, 0.42 + (quantile - 0.55) / 0.30 * 0.16, 0.58 + (quantile - 0.85) / 0.15 * 0.08)).astype(np.float32)
    lit_angle = np.radians(rng.uniform(205.0, 265.0, mass_count)).astype(np.float32)
    lit_offset = rng.uniform(25.0, 80.0, mass_count).astype(np.float32)
    shadow_angle = np.radians(rng.uniform(-35.0, 55.0, mass_count)).astype(np.float32)
    shadow_offset = rng.uniform(45.0, 95.0, mass_count).astype(np.float32)
    has_lit = rng.random(mass_count) < 0.9
    has_shadow = rng.random(mass_count) < 0.8
    lit_boost = rng.uniform(0.10, 0.16, mass_count).astype(np.float32)
    shadow_drop = rng.uniform(0.10, 0.16, mass_count).astype(np.float32)
    warm_mass = rng.random(mass_count) < PLATEAU_WARM_MASS_CHANCE

    lit_distance = relative_x * np.cos(lit_angle)[labels] + relative_y * np.sin(lit_angle)[labels]
    shadow_distance = relative_x * np.cos(shadow_angle)[labels] + relative_y * np.sin(shadow_angle)[labels]
    in_shadow = (shadow_distance > shadow_offset[labels]) & has_shadow[labels]
    in_lit = (lit_distance < -lit_offset[labels]) & has_lit[labels] & ~in_shadow
    facets = np.where(in_shadow, 2, np.where(in_lit, 1, 0)).astype(np.uint8)

    values = base_value[labels] + np.where(in_lit, lit_boost[labels], 0.0) - np.where(in_shadow, shadow_drop[labels], 0.0)
    warmth = (in_lit & warm_mass[labels]).astype(np.float32)
    return values.astype(np.float32), warmth, facets


def build_plateau_mass_ink(labels, facets, rng):
    mass_count = int(labels.max()) + 1
    keep_pair = rng.random((mass_count, mass_count)) < 0.88
    keep_pair = np.triu(keep_pair) | np.triu(keep_pair).T
    mass_edge = np.zeros(labels.shape, np.uint8)
    vertical_fracture_edge = np.zeros(labels.shape, bool)
    facet_edge = np.zeros(labels.shape, np.uint8)
    for axis in (0, 1):
        neighbour = np.roll(labels, -1, axis=axis)
        boundary = labels != neighbour
        if axis == 0:
            boundary[-1, :] = False
        else:
            vertical_fracture_edge |= boundary
        mass_edge[boundary & keep_pair[labels, neighbour]] = 255
        neighbour_facet = np.roll(facets, -1, axis=axis)
        facet_edge[(~boundary) & (facets != neighbour_facet)] = 255
    thin_ink = dilate_wrapped(mass_edge, 5)
    thick_ink = dilate_wrapped(mass_edge, 6)
    width_noise = periodic_noise(HEIGHT, WIDTH, 40.0, 40.0, rng)
    mass_ink = np.where(width_noise > 0.0, thick_ink, thin_ink)
    # Facet seams are mostly tone changes; only short stretches get a thin line.
    segment_gate = periodic_noise(HEIGHT, WIDTH, 22.0, 22.0, rng) > 0.9
    facet_ink = dilate_wrapped(facet_edge, 3) * segment_gate
    return np.maximum(mass_ink, facet_ink), vertical_fracture_edge


def build_plateau_overhang_occlusion(labels):
    # Darkening 14 px deep just under each mass's upper boundary, as if the mass above overhangs it.
    depth = 14
    upper_edge = labels != np.roll(labels, 1, axis=0)
    occlusion = np.zeros(labels.shape, np.float32)
    for offset in range(depth):
        same_mass = labels == np.roll(labels, offset, axis=0)
        occlusion = np.maximum(occlusion, np.roll(upper_edge, offset, axis=0) * same_mass * (1.0 - offset / depth))
    return blur_wrapped(occlusion, 2.0)


def draw_plateau_hairline_cracks(rng):
    mask = np.zeros((HEIGHT, WIDTH), np.uint8)
    for _crack in range(int(rng.integers(6, 11))):
        start_x = rng.uniform(0, WIDTH)
        start_y = rng.uniform(90, 470)
        length = rng.uniform(30, 90)
        lean = math.radians(rng.uniform(-25, 25))
        end_x = start_x + math.sin(lean) * length
        end_y = start_y + math.cos(lean) * length
        branches = [(start_x, start_y, end_x, end_y)]
        fork_at = rng.uniform(0.4, 0.7)
        fork_lean = lean + math.radians(rng.choice([-1, 1]) * rng.uniform(20, 40))
        fork_x = start_x + (end_x - start_x) * fork_at
        fork_y = start_y + (end_y - start_y) * fork_at
        fork_length = length * rng.uniform(0.3, 0.5)
        branches.append((fork_x, fork_y, fork_x + math.sin(fork_lean) * fork_length, fork_y + math.cos(fork_lean) * fork_length))
        thickness = int(rng.integers(2, 4))
        for x0, y0, x1, y1 in branches:
            for shift_x in (-WIDTH, 0, WIDTH):
                cv2.line(mask, (int(x0) + shift_x, int(y0)), (int(x1) + shift_x, int(y1)), 255, thickness, cv2.LINE_AA)
    return mask.astype(np.float32) / 255.0


def draw_plateau_wedge_crevices(vertical_fracture_edge, rng):
    mask = np.zeros((HEIGHT, WIDTH), np.uint8)
    value = np.zeros((HEIGHT, WIDTH), np.float32)
    candidate_rows, candidate_columns = np.nonzero(vertical_fracture_edge[100:430])
    for _wedge in range(int(rng.integers(6, 11))):
        pick = int(rng.integers(0, len(candidate_rows)))
        anchor_x = float(candidate_columns[pick])
        anchor_y = float(candidate_rows[pick] + 100)
        wide_width = rng.uniform(8, 20)
        length = rng.uniform(60, 190)
        direction = 1.0 if rng.random() < 0.5 else -1.0
        lean = math.radians(rng.uniform(-18, 18))
        apex_x = anchor_x + math.sin(lean) * length
        apex_y = anchor_y + direction * math.cos(lean) * length
        wedge = np.array([[anchor_x - wide_width / 2, anchor_y], [anchor_x + wide_width / 2, anchor_y], [apex_x, apex_y]])
        wedge_value = rng.uniform(0.06, 0.12)
        for shift_x in (-WIDTH, 0, WIDTH):
            points = np.round(wedge + np.array([shift_x, 0.0])).astype(np.int32)
            cv2.fillPoly(mask, [points], 255)
            cv2.fillPoly(value, [points], wedge_value)
    return mask.astype(np.float32) / 255.0, value


PLATEAU_SUB_ROWS = 600
PLATEAU_SUB_SPACING = 108.0
PLATEAU_SUB_VERTICAL_BIAS = 1.15


def build_plateau_chip_warp(rng):
    # Coarse wobble plus chip-scale (4-20 px) jitter so no outline stays a straight polygon side.
    warp_x = 8.0 * periodic_noise(HEIGHT, WIDTH, 30.0, 30.0, rng) + 4.5 * periodic_noise(HEIGHT, WIDTH, 9.0, 9.0, rng) + 1.2 * periodic_noise(HEIGHT, WIDTH, 3.0, 3.0, rng)
    warp_y = 8.0 * periodic_noise(HEIGHT, WIDTH, 30.0, 30.0, rng) + 4.5 * periodic_noise(HEIGHT, WIDTH, 9.0, 9.0, rng) + 1.2 * periodic_noise(HEIGHT, WIDTH, 3.0, 3.0, rng)
    return warp_x.astype(np.float32), warp_y.astype(np.float32)


def remap_wrapped(image, warp_x, warp_y, interpolation):
    grid_x, grid_y = np.meshgrid(np.arange(WIDTH, dtype=np.float32), np.arange(HEIGHT, dtype=np.float32))
    return cv2.remap(image, grid_x + warp_x, grid_y + warp_y, interpolation, borderMode=cv2.BORDER_WRAP)


def build_plateau_sub_labels(labels, warp_x, warp_y, rng):
    # Second-level voronoi (0.5-1.2 m cells) inside every mass; combined with the mass label into one compact id.
    rows = PLATEAU_SUB_ROWS
    spacing = PLATEAU_SUB_SPACING
    seeds = []
    column_count = int(round(WIDTH / spacing))
    row_count = int(math.ceil(rows / spacing)) + 2
    for column in range(column_count):
        for row in range(-1, row_count):
            seeds.append(((column + 0.5 + rng.uniform(-0.45, 0.45) + 0.5 * (row % 2)) * WIDTH / column_count,
                          (row + 0.5 + rng.uniform(-0.45, 0.45)) * spacing))
    grid_x, grid_y = np.meshgrid(np.arange(WIDTH, dtype=np.float32), np.arange(rows, dtype=np.float32))
    grid_x = grid_x + warp_x[:rows] * 1.3
    grid_y = grid_y + warp_y[:rows] * 1.3
    best_distance = np.full((rows, WIDTH), np.inf, np.float32)
    sub = np.zeros((rows, WIDTH), np.int32)
    for shift_x in (-WIDTH, 0, WIDTH):
        for seed_index, (seed_x, seed_y) in enumerate(seeds):
            distance = (grid_x - (seed_x + shift_x)) ** 2 + (PLATEAU_SUB_VERTICAL_BIAS * (grid_y - seed_y)) ** 2
            closer = distance < best_distance
            best_distance = np.where(closer, distance, best_distance)
            sub = np.where(closer, seed_index, sub)
    sub_full = np.zeros(labels.shape, np.int32)
    sub_full[:rows] = sub
    sub_full[rows:] = sub[-1:]
    combined = labels.astype(np.int64) * 4096 + sub_full
    _unique, compact = np.unique(combined, return_inverse=True)
    return compact.reshape(labels.shape).astype(np.int32)


def build_plateau_sub_ink(sub_labels, rng):
    count = int(sub_labels.max()) + 1
    keep = rng.random(count) < 0.75
    edge = np.zeros(sub_labels.shape, np.uint8)
    for axis in (0, 1):
        neighbour = np.roll(sub_labels, -1, axis=axis)
        boundary = (sub_labels != neighbour) & (keep[sub_labels] | keep[neighbour])
        if axis == 0:
            boundary[-1, :] = False
        edge[boundary] = 255
    return dilate_wrapped(edge, 3)


def apply_plateau_ledges(values, rng):
    # Thin lit top line over a fading dark undercut, slightly tilted and broken into segments.
    for _ledge in range(int(rng.integers(4, 7))):
        start_x = rng.uniform(0, WIDTH)
        base_y = rng.uniform(110, 440)
        tilt = rng.uniform(-0.08, 0.08)
        segment_start = 0.0
        total_length = rng.uniform(128, 512)
        while segment_start < total_length:
            segment_length = rng.uniform(60, 200)
            if rng.random() < 0.75:
                lit_thickness = int(rng.integers(3, 5))
                shadow_depth = int(rng.integers(6, 15))
                shadow_strength = rng.uniform(0.08, 0.15)
                fade = (1.0 - np.arange(shadow_depth, dtype=np.float32) / shadow_depth) * shadow_strength
                for offset in range(int(min(segment_length, total_length - segment_start))):
                    along = segment_start + offset
                    column = int(start_x + along) % WIDTH
                    top = int(base_y + tilt * along + 3.0 * math.sin(along / 17.0))
                    values[top:top + lit_thickness, column] += 0.16
                    values[top + lit_thickness:top + lit_thickness + shadow_depth, column] -= fade[:max(0, min(shadow_depth, HEIGHT - top - lit_thickness))]
            segment_start += segment_length + rng.uniform(20, 90)
    return values


def build_plateau_lip(rng):
    # One continuous band; ragged lobed bottom edge, short cracks rising from it, gentle tone drift.
    bottoms = (56.0 + 12.0 * periodic_noise(2, WIDTH, 45.0, 45.0, rng)[0] + 7.0 * periodic_noise(2, WIDTH, 14.0, 14.0, rng)[0]
               + 3.0 * periodic_noise(2, WIDTH, 5.0, 5.0, rng)[0]).astype(np.float32)
    bottoms = np.clip(bottoms, 38.0, 77.0)
    rows = np.arange(HEIGHT, dtype=np.float32)[:, None]
    lip_mask = rows < bottoms[None, :]
    tone = PLATEAU_LIP_VALUE + 0.035 * periodic_noise(2, WIDTH, 70.0, 70.0, rng)[0] + 0.015 * periodic_noise(2, WIDTH, 12.0, 12.0, rng)[0]
    tone = np.clip(tone, PLATEAU_LIP_VALUE - 0.05, PLATEAU_LIP_VALUE + 0.05)
    lip_image = tone[None, :] * (1.0 - 0.06 * np.clip(rows / bottoms[None, :], 0.0, 1.0))
    lip_image = lip_image + 0.012 * periodic_noise(HEIGHT, WIDTH, 2.0, 2.0, rng)
    crack_mask = np.zeros((HEIGHT, WIDTH), np.uint8)
    cursor = float(rng.uniform(0, 80))
    while cursor < WIDTH:
        column = int(cursor)
        bottom = float(bottoms[column])
        crack_height = bottom * rng.uniform(0.33, 0.66)
        lean = rng.uniform(-0.35, 0.35)
        for shift_x in (-WIDTH, 0, WIDTH):
            cv2.line(crack_mask, (column + shift_x, int(bottom)), (int(column + shift_x + lean * crack_height), int(bottom - crack_height)), 255, 3, cv2.LINE_AA)
        cursor += rng.uniform(64, 192)
    crack_alpha = blur_wrapped(crack_mask, 0.6).astype(np.float32) / 255.0
    lip_image = lip_image * (1.0 - crack_alpha) + PLATEAU_INK_VALUE * crack_alpha
    outline = (lip_mask & ~np.roll(lip_mask, -1, axis=0)) | (lip_mask & ~np.roll(lip_mask, -1, axis=1)) | (lip_mask & ~np.roll(lip_mask, 1, axis=1))
    outline = dilate_wrapped(outline.astype(np.uint8) * 255, 6)
    # Ragged dark undercut directly under the lip so it reads as overhanging the face.
    band_depth = np.clip(14.0 + 5.0 * periodic_noise(2, WIDTH, 1.0, 1.0, rng)[0] * 1.0, 8.0, 20.0)
    below = rows - bottoms[None, :]
    shadow_alpha = np.where((below >= 0) & (below < band_depth[None, :]), 1.0 - 0.6 * below / band_depth[None, :], 0.0).astype(np.float32)
    shadow_value = rng.uniform(0.25, 0.35, WIDTH).astype(np.float32)[None, :]
    return lip_mask, lip_image, outline, shadow_alpha, shadow_value


def write_plateau_previews(grey):
    os.makedirs(PLATEAU_PREVIEW_DIRECTORY, exist_ok=True)
    top = grey[:PLATEAU_WARM_END_ROW]
    cv2.imwrite(PLATEAU_PREVIEW_PATH, cv2.resize(top, (WIDTH // 2, PLATEAU_WARM_END_ROW // 2), interpolation=cv2.INTER_AREA))
    scale = PLATEAU_SCREEN_PIXELS_PER_METER / PIXELS_PER_METER
    screen = cv2.resize(top, (int(WIDTH * scale), int(PLATEAU_WARM_END_ROW * scale)), interpolation=cv2.INTER_AREA)
    cv2.imwrite(PLATEAU_SCREEN_PREVIEW_PATH, screen)
    body = screen[int(77 * scale):].astype(np.float32) / 255.0
    return float(np.percentile(body, 90) - np.percentile(body, 10))


def build_plateau():
    rng = np.random.default_rng(PLATEAU_SEED)
    seeds = sample_plateau_mass_seeds(rng)
    labels, relative_x, relative_y = build_plateau_mass_labels(seeds)
    values, warmth, facets = shade_plateau_masses(labels, relative_x, relative_y, len(seeds), rng)
    detail_rng = np.random.default_rng(PLATEAU_SEED + 1)
    warp_x, warp_y = build_plateau_chip_warp(detail_rng)
    values = remap_wrapped(values, warp_x, warp_y, cv2.INTER_LINEAR)
    warmth = remap_wrapped(warmth, warp_x, warp_y, cv2.INTER_LINEAR)
    facets = remap_wrapped(facets, warp_x, warp_y, cv2.INTER_NEAREST)
    labels = remap_wrapped(labels, warp_x, warp_y, cv2.INTER_NEAREST)
    sub_labels = build_plateau_sub_labels(labels, warp_x, warp_y, detail_rng)
    sub_count = int(sub_labels.max()) + 1
    sub_tone = detail_rng.uniform(0.05, 0.10, sub_count) * np.where(detail_rng.random(sub_count) < 0.5, -1.0, 1.0)
    values = values + sub_tone[sub_labels].astype(np.float32)
    values = values + 0.015 * periodic_noise(HEIGHT, WIDTH, 1.3, 1.3, rng) + 0.025 * periodic_noise(HEIGHT, WIDTH, 40.0, 40.0, rng) + 0.02 * periodic_noise(HEIGHT, WIDTH, 6.0, 14.0, rng)

    meters_below_rim = np.arange(HEIGHT, dtype=np.float32) / PIXELS_PER_METER
    darkening = np.interp(meters_below_rim, [0.0, 1.4, 4.0, 6.0, 8.0], [1.0, 1.0, 0.65, 0.5, 0.5]).astype(np.float32)
    values = values * darkening[:, None]
    values = values - 0.08 * build_plateau_overhang_occlusion(labels) - 0.06 * build_plateau_overhang_occlusion(sub_labels)
    body_rows = slice(77, 512)
    values = values * (PLATEAU_TARGET_BODY_MEAN / float(values[body_rows].mean()))
    # Soft rock: squeeze mass tone toward the body mean; ink, ledges and crevices are added after and stay dark.
    values = PLATEAU_TARGET_BODY_MEAN + (values - PLATEAU_TARGET_BODY_MEAN) * PLATEAU_TONE_COMPRESSION
    values = np.minimum(values, PLATEAU_TARGET_BODY_MEAN + PLATEAU_TONE_CEILING)

    mass_ink, vertical_fracture_edge = build_plateau_mass_ink(labels, facets, rng)
    crack_alpha = blur_wrapped(draw_plateau_hairline_cracks(rng), 0.6)
    crevice_alpha, crevice_value = draw_plateau_wedge_crevices(vertical_fracture_edge, rng)
    values = values - 0.08 * blur_wrapped(crevice_alpha, 6.0) * (1.0 - crevice_alpha)
    ink_alpha = np.maximum(blur_wrapped(mass_ink, 0.7).astype(np.float32) / 255.0, crack_alpha)
    values = values * (1.0 - crevice_alpha) + crevice_value * crevice_alpha
    sub_ink_alpha = blur_wrapped(build_plateau_sub_ink(sub_labels, detail_rng), 0.7).astype(np.float32) / 255.0
    ink_alpha = np.maximum(ink_alpha, 0.5 * sub_ink_alpha)
    values = values * (1.0 - ink_alpha) + PLATEAU_INK_VALUE * ink_alpha
    values = apply_plateau_ledges(values, detail_rng)

    lip_mask, lip_image, lip_outline, lip_shadow_alpha, lip_shadow_value = build_plateau_lip(detail_rng)
    values = values * (1.0 - lip_shadow_alpha) + lip_shadow_value * lip_shadow_alpha
    values = np.where(lip_mask, lip_image, values)
    lip_outline_alpha = blur_wrapped(lip_outline, 0.7).astype(np.float32) / 255.0
    values = values * (1.0 - lip_outline_alpha) + PLATEAU_INK_VALUE * lip_outline_alpha

    row_fade = np.clip((PLATEAU_WARM_END_ROW - np.arange(HEIGHT, dtype=np.float32)) / (PLATEAU_WARM_END_ROW - PLATEAU_WARM_FADE_START_ROW), 0.0, 1.0)
    warmth = blur_wrapped(warmth, 1.2) * (1.0 - ink_alpha) * (1.0 - lip_mask) * row_fade[:, None]
    grey = np.clip(values * 255.0, 0, 255).astype(np.uint8)
    alpha = (255 - np.round(255.0 * np.clip(warmth, 0.0, 1.0))).astype(np.uint8)

    spread = write_plateau_previews(grey)
    print("Plateau mean rows 77-512 %.3f, screen p90-p10 %.3f, rows 0-60 %.3f, warm area %.3f" % (
        grey[77:512].mean() / 255.0, spread, grey[:60].mean() / 255.0, (1.0 - alpha[:512] / 255.0).mean()))
    return grey, alpha


PLATEAU_BLOCK_SEED = 73
PLATEAU_BLOCK_WARM_CHANCE = 0.14


def sample_plateau_block_course_heights(rng):
    heights = []
    total = 0.0
    while total < HEIGHT:
        heights.append(float(rng.uniform(77.0, 205.0)))
        total += heights[-1]
    return np.array(heights)


def build_plateau_block_layout(rng):
    heights = sample_plateau_block_course_heights(rng)
    column_index = np.arange(WIDTH, dtype=np.float32)
    row_index = np.arange(HEIGHT, dtype=np.float32)[:, None]
    course_tops = np.concatenate([[0.0], np.cumsum(heights)])
    boundaries = []
    for course in range(len(course_tops)):
        wobble = periodic_noise(1, WIDTH, rng.uniform(60.0, 160.0), 1.0, rng)[0] * 2.5
        boundaries.append(course_tops[course] + wobble)
    boundaries[0] = np.full(WIDTH, -4.0, dtype=np.float64)
    boundary_stack = np.array(boundaries, dtype=np.float32)
    course_of_pixel = np.zeros((HEIGHT, WIDTH), dtype=np.int32)
    for course in range(1, len(boundaries)):
        course_of_pixel += (row_index >= boundary_stack[course][None, :]).astype(np.int32)
    course_of_pixel = np.clip(course_of_pixel - 1, 0, len(heights) - 1)
    labels = np.zeros((HEIGHT, WIDTH), dtype=np.int32)
    blocks = []
    for course in range(len(heights)):
        widths = sample_block_widths(rng)
        start = rng.uniform(0.0, WIDTH)
        edges = start + np.concatenate([[0.0], np.cumsum(widths)])
        slants = rng.uniform(-0.05, 0.05, len(widths) + 1)
        slants[-1] = slants[0]
        middle_row = course_tops[course] + heights[course] * 0.5
        for index in range(len(widths)):
            blocks.append(dict(course=course, x0=float(edges[index]), x1=float(edges[index + 1]),
                               y0=float(course_tops[course]), y1=float(course_tops[course + 1])))
            left = edges[index] + slants[index] * (row_index - middle_row)
            right = edges[index + 1] + slants[index + 1] * (row_index - middle_row)
            position = np.mod(column_index[None, :] - left, WIDTH)
            width_here = np.mod(right - left, WIDTH)
            inside = (position < width_here) & (course_of_pixel == course)
            labels = np.where(inside, course * 100 + index + 1, labels)
    return labels, course_of_pixel, boundary_stack, blocks, heights


def draw_plateau_block_hatching_and_cracks(blocks, rng):
    mask = np.zeros((HEIGHT, WIDTH), np.float32)
    for block in blocks:
        width = block["x1"] - block["x0"]
        height = block["y1"] - block["y0"]
        for edge in ("bottom", "right"):
            for _ in range(int(rng.integers(1, 3))):
                angle = math.radians(rng.uniform(35.0, 55.0))
                length_base = rng.uniform(5.0, 15.0)
                if edge == "bottom":
                    anchor_x = block["x0"] + rng.uniform(0.1, 0.9) * width
                    anchor_y = block["y1"] - rng.uniform(8.0, 26.0)
                    step = (rng.uniform(3.0, 4.5), 0.0)
                else:
                    anchor_x = block["x1"] - rng.uniform(8.0, 26.0)
                    anchor_y = block["y0"] + rng.uniform(0.15, 0.9) * height
                    step = (0.0, rng.uniform(3.0, 4.5))
                for stroke in range(int(rng.integers(3, 8))):
                    start_x = anchor_x + step[0] * stroke
                    start_y = anchor_y + step[1] * stroke
                    length = length_base * rng.uniform(0.7, 1.15)
                    end = (start_x + length * math.cos(angle), start_y - length * math.sin(angle))
                    draw_wrapped_segment(mask, (start_x, start_y), end, 1)
        for _ in range(int(rng.integers(0, 3))):
            cursor_x = block["x0"] + rng.uniform(0.1, 0.9) * width
            cursor_y = block["y0"] + rng.uniform(0.15, 0.85) * height
            heading = rng.uniform(0.0, 2.0 * math.pi)
            for _ in range(int(rng.integers(2, 4))):
                next_x = cursor_x + math.cos(heading) * rng.uniform(8.0, 16.0)
                next_y = cursor_y + math.sin(heading) * rng.uniform(8.0, 16.0)
                draw_wrapped_segment(mask, (cursor_x, cursor_y), (next_x, next_y), 1)
                cursor_x, cursor_y, heading = next_x, next_y, heading + rng.uniform(-0.7, 0.7)
    return mask


def build_plateau_blocks():
    rng = np.random.default_rng(PLATEAU_BLOCK_SEED)
    labels, course_of_pixel, boundary_stack, blocks, heights = build_plateau_block_layout(rng)
    label_count = int(labels.max()) + 1
    base_tone = rng.uniform(0.42, 0.54, label_count)
    stepped = rng.random(label_count) < 0.35
    base_tone = base_tone + np.where(stepped, rng.choice([-0.04, 0.04], label_count), 0.0)
    value = base_tone[labels].astype(np.float32)
    row_index = np.arange(HEIGHT, dtype=np.float32)[:, None]
    column_grid = np.broadcast_to(np.arange(WIDTH)[None, :], (HEIGHT, WIDTH))
    top_edge = boundary_stack[course_of_pixel, column_grid]
    bottom_edge = boundary_stack[course_of_pixel + 1, column_grid]
    from_top = row_index - top_edge
    from_bottom = bottom_edge - row_index
    value = value + 0.05 * smoothstep(0.0, 1.0, np.clip(1.0 - from_top / 10.0, 0.0, 1.0))
    value = value - 0.07 * smoothstep(0.0, 1.0, np.clip(1.0 - from_bottom / 14.0, 0.0, 1.0))
    value = value + 0.010 * periodic_noise(HEIGHT, WIDTH, 1.2, 1.2, rng) + 0.015 * periodic_noise(HEIGHT, WIDTH, 30.0, 30.0, rng)
    value = np.clip(value, 0.38, 0.60).astype(np.float32)

    edge_mask = np.zeros((HEIGHT, WIDTH), np.uint8)
    for shift_axis, shift_amount in ((1, 1), (1, -1), (0, 1), (0, -1)):
        edge_mask |= (labels != np.roll(labels, shift_amount, axis=shift_axis)).astype(np.uint8)
    edge_mask[0, :] = 1
    thick = dilate_wrapped(edge_mask, 4)
    thin = dilate_wrapped(edge_mask, 2)
    thickness_pick = periodic_noise(HEIGHT, WIDTH, 40.0, 40.0, rng) > 0.0
    ink = np.where(thickness_pick, thick, thin).astype(np.float32)
    breaks = smoothstep(-1.9, -1.5, periodic_noise(HEIGHT, WIDTH, 14.0, 14.0, rng))
    ink = ink * breaks
    detail = draw_plateau_block_hatching_and_cracks(blocks, rng)
    ink_alpha = np.maximum(blur_wrapped(ink, 0.6), 0.85 * blur_wrapped(detail, 0.5))
    ink_alpha = np.clip(ink_alpha, 0.0, 1.0)
    value = value * (1.0 - ink_alpha) + PLATEAU_INK_VALUE * ink_alpha

    warm_blocks = (rng.random(label_count) < PLATEAU_BLOCK_WARM_CHANCE).astype(np.float32) * 0.45
    warmth = blur_wrapped(warm_blocks[labels], 1.2) * (1.0 - ink_alpha)
    grey = np.clip(value * 255.0, 0, 255).astype(np.uint8)
    alpha = (255 - np.round(255.0 * np.clip(warmth, 0.0, 1.0))).astype(np.uint8)
    print("PlateauBlocks mean %.3f, ink fraction (alpha>0.3) %.3f, courses %d, blocks %d, warm area %.3f" % (
        grey.mean() / 255.0, float((ink_alpha > 0.3).mean()), len(heights), len(blocks), (1.0 - alpha / 255.0).mean()))
    return grey, alpha


PLATEAU_STACKED_SEED = 91
PLATEAU_STACKED_TARGET_BODY_MEAN = 0.42
PLATEAU_STACKED_INK_VALUE = 0.12
PLATEAU_STACKED_MERGE_CHANCE = 0.25
PLATEAU_STACKED_WARM_CHANCE = 0.25
PLATEAU_STACKED_PREVIEW_PATH = os.path.join(PLATEAU_PREVIEW_DIRECTORY, "CliffFace_PlateauStacked_preview.png")


def build_plateau_stacked_labels(rng):
    column_index = np.arange(WIDTH, dtype=np.float32)
    row_index = np.arange(HEIGHT, dtype=np.float32)[:, None]
    tops = [0.0]
    while tops[-1] < HEIGHT + 200:
        tops.append(tops[-1] + float(rng.uniform(77.0, 230.0)))
    boundaries = []
    for top in tops:
        wobble = periodic_noise(1, WIDTH, rng.uniform(90.0, 220.0), 1.0, rng)[0] * 11.0
        boundaries.append(top + wobble)
    boundaries[0] = np.full(WIDTH, -4.0, dtype=np.float64)
    boundary_stack = np.array(boundaries, dtype=np.float32)
    course_of_pixel = np.zeros((HEIGHT, WIDTH), dtype=np.int32)
    for course in range(1, len(boundaries)):
        course_of_pixel += (row_index >= boundary_stack[course][None, :]).astype(np.int32)
    course_of_pixel = np.clip(course_of_pixel - 1, 0, len(tops) - 2)
    labels = np.zeros((HEIGHT, WIDTH), dtype=np.int32)
    spans_per_course = []
    next_label = 1
    for course in range(len(tops) - 1):
        start = rng.uniform(0.0, WIDTH)
        edges = [start]
        while edges[-1] - start < WIDTH:
            edges.append(edges[-1] + float(rng.uniform(154.0, 448.0)))
        edges[-1] = start + WIDTH
        edges = np.array(edges)
        slants = rng.uniform(-0.12, 0.12, len(edges))
        slants[-1] = slants[0]
        middle_row = (tops[course] + tops[course + 1]) * 0.5
        spans = []
        for index in range(len(edges) - 1):
            left = edges[index] + slants[index] * (row_index - middle_row)
            right = edges[index + 1] + slants[index + 1] * (row_index - middle_row)
            position = np.mod(column_index[None, :] - left, WIDTH)
            width_here = np.mod(right - left, WIDTH)
            inside = (position < width_here) & (course_of_pixel == course)
            labels = np.where(inside, next_label, labels)
            spans.append((float(edges[index]), float(edges[index + 1]), next_label))
            next_label += 1
        spans_per_course.append(spans)
    parent = list(range(next_label))
    for course in range(1, len(spans_per_course)):
        for x0, x1, label in spans_per_course[course]:
            if rng.random() >= PLATEAU_STACKED_MERGE_CHANCE:
                continue
            center = ((x0 + x1) * 0.5) % WIDTH
            for above_x0, above_x1, above_label in spans_per_course[course - 1]:
                if ((center - above_x0) % WIDTH) < (above_x1 - above_x0):
                    parent[label] = parent[above_label]
                    break
    lookup = np.array([parent[index] for index in range(next_label)], dtype=np.int32)
    return lookup[labels]


def shift_rows_wrapped_free(image, shift):
    shifted = np.roll(image, shift, axis=0)
    if shift > 0:
        shifted[:shift] = 0
    return shifted


def build_plateau_stacked():
    rng = np.random.default_rng(PLATEAU_STACKED_SEED)
    labels = build_plateau_stacked_labels(rng)
    grid_x, grid_y = np.meshgrid(np.arange(WIDTH, dtype=np.float32), np.arange(HEIGHT, dtype=np.float32))
    warp_x = grid_x + 34.0 * periodic_noise(HEIGHT, WIDTH, 45.0, 45.0, rng).astype(np.float32) + 3.0 * periodic_noise(HEIGHT, WIDTH, 14.0, 14.0, rng).astype(np.float32)
    warp_y = grid_y + 26.0 * periodic_noise(HEIGHT, WIDTH, 55.0, 35.0, rng).astype(np.float32) + 3.0 * periodic_noise(HEIGHT, WIDTH, 14.0, 14.0, rng).astype(np.float32)
    labels = cv2.remap(labels.astype(np.float32), warp_x, warp_y, cv2.INTER_NEAREST, borderMode=cv2.BORDER_WRAP).astype(np.int32)
    label_count = int(labels.max()) + 1
    row_grid = np.broadcast_to(np.arange(HEIGHT, dtype=np.float32)[:, None], (HEIGHT, WIDTH))
    row_min = np.full(label_count, 1e9, dtype=np.float32)
    row_max = np.full(label_count, -1e9, dtype=np.float32)
    np.minimum.at(row_min, labels.ravel(), row_grid.ravel())
    np.maximum.at(row_max, labels.ravel(), row_grid.ravel())
    mass_height = np.maximum(row_max - row_min, 8.0)
    relative_y = (row_grid - row_min[labels]) / mass_height[labels]

    tone = 0.56 + rng.uniform(-0.10, 0.10, label_count)
    value = tone[labels].astype(np.float32)
    lit_top = 1.0 - smoothstep(0.22, 0.38, relative_y)
    value = value + 0.08 * lit_top
    undercut_depth_fraction = rng.uniform(0.09, 0.14, label_count).astype(np.float32)
    undercut_wobble = 0.035 * periodic_noise(HEIGHT, WIDTH, 40.0, 14.0, rng).astype(np.float32)
    undercut_start = 1.0 - undercut_depth_fraction[labels] + undercut_wobble
    undercut_amount = smoothstep(0.0, 0.03, relative_y - undercut_start)
    undercut_value = (tone[labels] * 0.55 / 0.56).astype(np.float32)
    value = value * (1.0 - undercut_amount) + undercut_value * undercut_amount

    any_edge = ((labels != np.roll(labels, 1, axis=1)) | (labels != np.roll(labels, 1, axis=0))).astype(np.uint8)
    any_edge[0, :] = 1
    right_edge = (labels != np.roll(labels, -1, axis=1)).astype(np.uint8)
    wrap_pad = 16
    padded_any_edge = np.concatenate([any_edge[:, -wrap_pad:], any_edge, any_edge[:, :wrap_pad]], axis=1)
    padded_right_edge = np.concatenate([right_edge[:, -wrap_pad:], right_edge, right_edge[:, :wrap_pad]], axis=1)
    distance_to_edge = cv2.distanceTransform((1 - padded_any_edge).astype(np.uint8), cv2.DIST_L2, 5)[:, wrap_pad:-wrap_pad]
    distance_to_right_edge = cv2.distanceTransform((1 - padded_right_edge).astype(np.uint8), cv2.DIST_L2, 5)[:, wrap_pad:-wrap_pad]
    # Big rounded masses: shade falls off toward every mass edge, leaving broad dark recesses between masses.
    crevice_amount = 1.0 - smoothstep(0.0, 44.0, distance_to_edge)
    dome = smoothstep(0.0, 70.0, distance_to_edge)
    value = value * (0.80 + 0.26 * dome)
    value = value * (1.0 - 0.50 * crevice_amount ** 1.6)
    value = blur_wrapped(value.astype(np.float32), 3.0)
    left_side_amount = 1.0 - smoothstep(0.0, 20.0, distance_to_right_edge)
    value = value * (1.0 - 0.12 * left_side_amount)

    value = value + 0.012 * periodic_noise(HEIGHT, WIDTH, 1.5, 1.5, rng) + 0.02 * periodic_noise(HEIGHT, WIDTH, 22.0, 16.0, rng)
    depth = 1.0 - 0.38 * smoothstep(0.0, 1.0, np.clip(row_grid / (7.0 * PIXELS_PER_METER), 0.0, 1.0))
    value = value * depth

    crevice = dilate_wrapped(any_edge, 3).astype(np.float32)
    gap_noise = periodic_noise(HEIGHT, WIDTH, 60.0, 60.0, rng)
    gap_threshold = float(np.quantile(gap_noise[any_edge > 0], 0.62))
    breaks = (gap_noise > gap_threshold + 0.3).astype(np.float32)
    ink = crevice * breaks
    crack_mask = np.zeros((HEIGHT, WIDTH), np.float32)
    for _ in range(int(rng.integers(6, 11))):
        walk_crack(crack_mask, rng, rng.uniform(0.0, WIDTH), rng.uniform(20.0, 500.0),
                   rng.uniform(1.0, 4.0) * PIXELS_PER_METER, rng.uniform(-8.0, 8.0), "vertical", 1, 4.0, 900.0)
    crack_mask = dilate_wrapped((crack_mask > 0.1).astype(np.uint8), 2).astype(np.float32)
    hatch_mask = np.zeros((HEIGHT, WIDTH), np.float32)
    hatch_rng = np.random.default_rng(PLATEAU_STACKED_SEED + 7)
    for _ in range(320):
        hatch_x = int(hatch_rng.integers(0, WIDTH))
        hatch_y = int(hatch_rng.integers(90, HEIGHT - 20))
        if crevice_amount[hatch_y, hatch_x] < 0.6 or hatch_rng.random() < 0.55:
            continue
        for stroke in range(int(hatch_rng.integers(3, 6))):
            stroke_x = hatch_x + stroke * 11.0
            draw_wrapped_segment(hatch_mask, (stroke_x, hatch_y), (stroke_x - 26.0, hatch_y + 52.0), 2)
    ink_alpha = np.clip(np.maximum(0.8 * blur_wrapped(ink, 0.8), np.maximum(0.8 * blur_wrapped(crack_mask, 0.6), 0.45 * blur_wrapped(np.clip(hatch_mask, 0.0, 1.0), 0.5))), 0.0, 1.0)
    ink_contribution = float((PLATEAU_STACKED_INK_VALUE * ink_alpha).mean())
    open_value_mean = float((np.clip(value, 0.0, 1.0) * (1.0 - ink_alpha)).mean())
    value = np.clip(value, 0.0, 1.0) * ((PLATEAU_STACKED_TARGET_BODY_MEAN - ink_contribution) / open_value_mean)
    value = value * (1.0 - ink_alpha) + PLATEAU_STACKED_INK_VALUE * ink_alpha
    value = np.clip(value, 0.0, 1.0)

    warm_masses = (rng.random(label_count) < PLATEAU_STACKED_WARM_CHANCE).astype(np.float32) * 0.45
    warmth = blur_wrapped(warm_masses[labels], 1.2) * (1.0 - ink_alpha)
    grey = np.clip(value * 255.0, 0, 255).astype(np.uint8)
    alpha = (255 - np.round(255.0 * np.clip(warmth, 0.0, 1.0))).astype(np.uint8)
    os.makedirs(PLATEAU_PREVIEW_DIRECTORY, exist_ok=True)
    cv2.imwrite(PLATEAU_STACKED_PREVIEW_PATH, cv2.resize(grey, (WIDTH // 2, HEIGHT // 2), interpolation=cv2.INTER_AREA))
    print("PlateauStacked whole-image mean %.3f; body mean rows 77-512 %.3f, ink fraction (alpha>0.3) %.3f, masses %d, warm area %.3f" % (
        grey.mean() / 255.0, grey[77:512].mean() / 255.0, float((ink_alpha > 0.3).mean()), len(np.unique(labels)), (1.0 - alpha / 255.0).mean()))
    return grey, alpha


PLATEAU_SOFT_SEED = 207
PLATEAU_SOFT_RECESS_RATIO = 0.6
PLATEAU_SOFT_BASE_VALUE = 0.60
PLATEAU_SOFT_FOLD_SIGMA_X = 26.0
PLATEAU_SOFT_FOLD_SIGMA_Y = 300.0
PLATEAU_SOFT_WIDE_FOLD_SIGMA_X = 70.0
PLATEAU_SOFT_WIDE_FOLD_SIGMA_Y = 180.0
PLATEAU_SOFT_FOLD_AMPLITUDE = 0.035
PLATEAU_SOFT_WIDE_FOLD_WEIGHT = 0.5
PLATEAU_SOFT_FOLD_WEIGHT = 0.7
PLATEAU_SOFT_MOTTLE_AMPLITUDE = 0.02
PLATEAU_SOFT_GRAIN_AMPLITUDE = 0.008
PLATEAU_SOFT_RECESS_STREAK_SIGMA_X = 14.0
PLATEAU_SOFT_RECESS_STREAK_SIGMA_Y = 260.0
PLATEAU_SOFT_RECESS_STRENGTH = 0.25
PLATEAU_SOFT_VERTICAL_DRIFT = 0.06
PLATEAU_SOFT_CRACK_COUNT_MIN = 4
PLATEAU_SOFT_CRACK_COUNT_MAX = 8
PLATEAU_SOFT_CRACK_LEAN_LIMIT_DEGREES = 10.0
PLATEAU_SOFT_WARM_SIGMA_X = 60.0
PLATEAU_SOFT_WARM_SIGMA_Y = 240.0


def build_plateau_soft_body(rng):
    # One calm mass: tall thin noise only, so the value varies across columns and barely down rows (no ledges, no strata).
    row_grid = np.broadcast_to(np.arange(HEIGHT, dtype=np.float32)[:, None], (HEIGHT, WIDTH))
    folds = periodic_noise(HEIGHT, WIDTH, PLATEAU_SOFT_FOLD_SIGMA_X, PLATEAU_SOFT_FOLD_SIGMA_Y, rng).astype(np.float32)
    wide_folds = periodic_noise(HEIGHT, WIDTH, PLATEAU_SOFT_WIDE_FOLD_SIGMA_X, PLATEAU_SOFT_WIDE_FOLD_SIGMA_Y, rng).astype(np.float32)
    value = PLATEAU_SOFT_BASE_VALUE + PLATEAU_SOFT_FOLD_AMPLITUDE * (PLATEAU_SOFT_FOLD_WEIGHT * folds + PLATEAU_SOFT_WIDE_FOLD_WEIGHT * wide_folds)
    value = value + PLATEAU_SOFT_MOTTLE_AMPLITUDE * periodic_noise(HEIGHT, WIDTH, 30.0, 30.0, rng)
    value = value + PLATEAU_SOFT_GRAIN_AMPLITUDE * periodic_noise(HEIGHT, WIDTH, 1.5, 1.5, rng)
    recess_streaks = periodic_noise(HEIGHT, WIDTH, PLATEAU_SOFT_RECESS_STREAK_SIGMA_X, PLATEAU_SOFT_RECESS_STREAK_SIGMA_Y, rng).astype(np.float32)
    recess = smoothstep(0.3, 1.2, recess_streaks)
    value = value * (1.0 - (1.0 - PLATEAU_SOFT_RECESS_RATIO) * PLATEAU_SOFT_RECESS_STRENGTH * recess)
    value = value * (1.0 - PLATEAU_SOFT_VERTICAL_DRIFT * smoothstep(0.0, 1.0, np.clip(row_grid / (HEIGHT - 1), 0.0, 1.0)))
    value = blur_wrapped(value.astype(np.float32), 2.0)

    crack_mask = np.zeros((HEIGHT, WIDTH), np.float32)
    for _ in range(int(rng.integers(PLATEAU_SOFT_CRACK_COUNT_MIN, PLATEAU_SOFT_CRACK_COUNT_MAX + 1))):
        walk_crack(crack_mask, rng, rng.uniform(0.0, WIDTH), rng.uniform(20.0, 600.0),
                   rng.uniform(1.0, 3.0) * PIXELS_PER_METER,
                   rng.uniform(-PLATEAU_SOFT_CRACK_LEAN_LIMIT_DEGREES, PLATEAU_SOFT_CRACK_LEAN_LIMIT_DEGREES), "vertical", 1, 4.0, 900.0)
    crack_alpha = 0.7 * blur_wrapped((crack_mask > 0.1).astype(np.float32), 0.7)

    ink_alpha = np.clip(crack_alpha, 0.0, 1.0)
    ink_value = 0.15
    ink_contribution = float((ink_value * ink_alpha).mean())
    open_mean = float((np.clip(value, 0.0, 1.0) * (1.0 - ink_alpha)).mean())
    value = np.clip(value, 0.0, 1.0) * ((PLATEAU_STACKED_TARGET_BODY_MEAN - ink_contribution) / open_mean)
    value = value * (1.0 - ink_alpha) + ink_value * ink_alpha
    return np.clip(value, 0.0, 1.0), ink_alpha


def build_plateau_soft():
    rng = np.random.default_rng(PLATEAU_SOFT_SEED)
    value, ink_alpha = build_plateau_soft_body(rng)
    warm_field = periodic_noise(HEIGHT, WIDTH, PLATEAU_SOFT_WARM_SIGMA_X, PLATEAU_SOFT_WARM_SIGMA_Y, rng)
    warmth = smoothstep(0.4, 1.4, warm_field) * 0.40 * (1.0 - ink_alpha)
    grey = np.clip(value * 255.0, 0, 255).astype(np.uint8)
    alpha = (255 - np.round(255.0 * np.clip(warmth, 0.0, 1.0))).astype(np.uint8)
    print("PlateauSoft mean %.3f warm area %.3f" % (grey.mean() / 255.0, (1.0 - alpha / 255.0).mean()))
    return grey, alpha


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--style", default="Rock", choices=sorted(list(STYLES) + ["Strata", "Plateau", "PlateauStacked", "PlateauBlocks", "PlateauLegacy"]))
    parser.add_argument("--out", required=True)
    arguments = parser.parse_args()
    alpha = None
    if arguments.style == "Plateau":
        grey, alpha = build_plateau_soft()
    elif arguments.style == "PlateauStacked":
        grey, alpha = build_plateau_stacked()
    elif arguments.style == "PlateauBlocks":
        grey, alpha = build_plateau_blocks()
    elif arguments.style == "PlateauLegacy":
        grey, alpha = build_plateau()
    elif arguments.style == "Strata":
        grey = build_strata()
    elif arguments.style == "Rock":
        grey = build_rock()
    else:
        grey = build(arguments.style)
    if alpha is None:
        alpha = np.full_like(grey, 255)
    rgba = np.dstack([grey, grey, grey, alpha])
    cv2.imwrite(arguments.out, cv2.cvtColor(rgba, cv2.COLOR_RGBA2BGRA))
    body_mean = float(grey[LIP_ROWS:BODY_END_ROW].mean())
    print("%s final body mean %.1f" % (arguments.style, body_mean))


if __name__ == "__main__":
    main()
