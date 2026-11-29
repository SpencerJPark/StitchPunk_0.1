"""Placeholder cliff face strip atlas (greyscale), 2048x1024, tiles every 16 m along the wall.

Layout (v 0 = image bottom): foot 0.00-0.20, body 0.20-0.80, lip 0.80-1.00.
Usage: python cliff_face_atlas.py --style Rock --out CliffFace_Rock.png
"""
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
        count = int(rng.integers(12, 19))
        raw = 40.0 + rng.gamma(1.6, 70.0, count)
        widths = raw * WIDTH / raw.sum()
        if widths.min() < 40.0 or widths.max() > 300.0:
            continue
        if widths.std() / widths.mean() < 0.45:
            continue
        neighbour = np.roll(widths, -1)
        if (np.abs(widths - neighbour) / np.maximum(widths, neighbour)).min() < 0.15:
            continue
        return widths
    raise RuntimeError("no column width set satisfied the constraints")


def build_rock_body(rng):
    period = BODY_ROWS
    total_rows = 3 * period
    y_offsets = (0, period, 2 * period)
    widths = sample_column_widths(rng)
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
        base = rng.uniform(100.0, 140.0)
        amplitude = rng.uniform(40.0, 65.0)
        segment_count = int(rng.choice([2, 3])) if rng.random() < 0.45 else 1
        slope = rng.uniform(-0.3, 0.3)
        if segment_count > 1:
            spacing = period / segment_count
            break_rows = np.sort((rng.uniform(0.0, period) + np.arange(segment_count) * spacing
                                  + rng.uniform(-0.2, 0.2, segment_count) * spacing) % period)
            shifted_rows = (rows_all - slope * (columns_continuous - left)[None, :]) % period
            segment_index = np.searchsorted(break_rows, shifted_rows) % segment_count
            segment_offsets = rng.uniform(-12.0, 12.0, segment_count)
            value = base + segment_offsets[segment_index] + amplitude * bulge[None, :]
            for break_row in break_rows:
                x_points = left_wrapped + np.arange(0.04 * width, 0.96 * width + 1.0, 8.0)
                progress = (x_points - left_wrapped) / width
                center_y = break_row + slope * (x_points - left_wrapped) + 2.0 * np.sin(x_points * 0.07)
                half = np.clip(np.sin(math.pi * progress), 0.2, 1.0) * rng.uniform(1.5, 4.0)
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
        center_x = left_wrapped + 11.0 * wobble[noise_index]
        base_width = 3.0 + 15.0 * rng.random() ** 1.3
        crevice_width = np.clip(base_width * (0.7 + 0.3 * width_noise[noise_index]), 1.0, 18.0)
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
    for _ in range(int(rng.integers(12, 21))):
        start_x = rng.uniform(0.0, WIDTH)
        start_y = rng.uniform(period + 30.0, 2 * period - 120.0)
        length_px = rng.uniform(0.6, 2.5) * PIXELS_PER_METER
        walk_crack(fissure_layer, rng, start_x, start_y, length_px, rng.uniform(-25.0, 25.0), "vertical",
                   int(rng.integers(1, 3)), period + 12, 2 * period - 12)
    fissure_soft = cv2.GaussianBlur(np.clip(fissure_layer, 0.0, 1.0), (0, 0), 0.6)
    canvas = canvas * (1.0 - 0.9 * fissure_soft) + 26.0 * 0.9 * fissure_soft

    dab_layer = np.zeros((total_rows, WIDTH), dtype=np.float32)
    cluster_count = int(rng.integers(5, 8))
    cluster_x = rng.uniform(0.0, WIDTH, cluster_count)
    cluster_y = rng.uniform(0.0, period, cluster_count)
    edges_relative = column_starts
    for _ in range(int(rng.integers(30, 61))):
        cluster = int(rng.integers(0, cluster_count))
        query_x = cluster_x[cluster] + rng.normal(0.0, 160.0)
        relative = (query_x - column_shift) % WIDTH
        column = int(np.searchsorted(edges_relative, relative, side="right")) - 1
        column_left = column_shift + edges_relative[column]
        dab_x = column_left + 0.35 * widths[column] + rng.normal(0.0, 0.08 * widths[column])
        dab_y = (cluster_y[cluster] + rng.normal(0.0, 100.0)) % period
        radius = rng.uniform(6.0, 26.0)
        intensity = rng.uniform(0.9, 1.0)
        draw_ellipse_wrapped(dab_layer, dab_x % WIDTH, dab_y, (radius, radius * rng.uniform(0.6, 1.0)), 0.0, 360.0,
                             intensity, y_offsets)
    dab_soft = cv2.GaussianBlur(dab_layer, (0, 0), 1.6)
    canvas = canvas * (1.0 - dab_soft) + 240.0 * dab_soft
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


def build_rock():
    rng = np.random.default_rng(1109)
    body, widths = build_rock_body(rng)
    raw_mean = float(body.mean())
    body = body + (ROCK_BODY_TARGET - raw_mean)
    image = assemble_banded_image(body)
    image = apply_uneven_foot(image, rng, 95.0, int(rng.integers(14, 21)), int(rng.integers(8, 13)), 40)
    lip_image = 200.0 + 8.0 * periodic_noise(HEIGHT, WIDTH, 8.0, 6.0, rng)
    chips = (periodic_noise(HEIGHT, WIDTH, 5.0, 5.0, rng) > 2.3).astype(np.float32)
    lip_image = lip_image * (1.0 - 0.45 * chips)
    image = apply_ragged_lip(image, rng, lip_image)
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
STONE_INK_VALUE = 28.0
STONE_CREVICE_RATIO = 0.3


def sample_stone_block_widths(rng):
    for _ in range(20000):
        widths = []
        total = 0.0
        while total < WIDTH:
            widths.append(float(rng.uniform(60.0, 260.0)))
            total += widths[-1]
        scaled = np.array(widths) * WIDTH / total
        if scaled.min() >= 60.0 and scaled.max() <= 260.0:
            return scaled
    raise RuntimeError("no stone block width set satisfied the constraints")


def unit_periodic_noise(sigma, rng):
    field = periodic_noise(BODY_ROWS, WIDTH, sigma, sigma, rng).astype(np.float32)
    return field / (field.std() + 1e-9)


def build_stone_block_list(rng):
    heights = sample_course_heights(rng)
    starts = np.concatenate([[0.0], np.cumsum(heights)[:-1]])
    wander = [periodic_noise(1, WIDTH, rng.uniform(200.0, 400.0), 1.0, rng)[0] for _ in heights]
    wander = [line / (np.abs(line).max() + 1e-9) * rng.uniform(6.0, 14.0) for line in wander]
    blocks = []
    for bed_index, height in enumerate(heights):
        widths = sample_stone_block_widths(rng)
        left = rng.uniform(0.0, WIDTH)
        for width in widths:
            center_x = left + width / 2.0
            left += width
            top = starts[bed_index] + wander[bed_index][int(center_x) % WIDTH] + rng.uniform(-8.0, 8.0)
            bottom = starts[bed_index] + height + wander[(bed_index + 1) % len(heights)][int(center_x) % WIDTH] + rng.uniform(-8.0, 8.0)
            spans_two = rng.random() < 0.12 and bed_index + 1 < len(heights)
            if spans_two:
                bottom += heights[bed_index + 1]
            blocks.append(dict(center_x=center_x, width=width, top=top, bottom=bottom, spans_two=spans_two))
    blocks.sort(key=lambda block: block["spans_two"])
    return blocks


def paint_stone_block(canvas, block, lump, break_field, rng):
    gap = rng.uniform(4.0, 14.0)
    half_x = block["width"] / 2.0 - gap / 2.0
    half_y = (block["bottom"] - block["top"]) / 2.0 - gap / 2.0
    center_y = (block["top"] + block["bottom"]) / 2.0
    center_x = block["center_x"]
    radius = rng.uniform(0.25, 0.45) * 2.0 * min(half_x, half_y)
    angle = math.radians(rng.uniform(-6.0, 6.0))
    cos_a, sin_a = math.cos(angle), math.sin(angle)
    reach = int(math.hypot(half_x, half_y)) + int(gap) + 8
    rows = np.arange(int(center_y) - reach, int(center_y) + reach)
    columns = np.arange(int(center_x) - reach, int(center_x) + reach)
    grid = np.ix_(rows % BODY_ROWS, columns % WIDTH)
    offset_y = rows.astype(np.float32)[:, None] - center_y
    offset_x = columns.astype(np.float32)[None, :] - center_x
    local_x = cos_a * offset_x + sin_a * offset_y
    local_y = -sin_a * offset_x + cos_a * offset_y
    corner_x = np.abs(local_x) - (half_x - radius)
    corner_y = np.abs(local_y) - (half_y - radius)
    distance = (np.hypot(np.maximum(corner_x, 0.0), np.maximum(corner_y, 0.0))
                + np.minimum(np.maximum(corner_x, corner_y), 0.0) - radius + 2.6 * lump[grid])
    crevice_value = STONE_CREVICE_RATIO * STRATA_STONE_TARGET
    crevice_cover = np.clip(0.5 - (distance - gap * 0.5), 0.0, 1.0)
    canvas[grid] = canvas[grid] * (1.0 - crevice_cover) + crevice_value * crevice_cover
    base_value = STRATA_STONE_TARGET * (1.0 + rng.uniform(-0.09, 0.09))
    along_height = np.clip((local_y + half_y) / (2.0 * half_y + 1e-6), 0.0, 1.0)
    value = base_value * (1.0 + 0.08 * np.clip(1.0 - along_height * 4.0, 0.0, 1.0)) * np.ones_like(distance)
    for _ in range(int(rng.integers(0, 3))):
        chip_x = rng.uniform(-0.6, 0.6) * half_x
        chip_y = rng.uniform(-0.6, 0.6) * half_y
        chip_radius = rng.uniform(8.0, 18.0)
        chip_distance = np.hypot(local_x - chip_x, (local_y - chip_y) * 1.5)
        value = value * (1.0 - 0.06 * np.clip(1.0 - chip_distance / chip_radius, 0.0, 1.0))
    ink_width = rng.uniform(3.0, 5.0)
    ink_amount = np.clip(np.minimum(distance + ink_width + 0.5, 1.0) , 0.0, 1.0)
    broken = (break_field[grid] > 1.28).astype(np.float32)
    ink_amount = ink_amount * (1.0 - broken)
    value = value * (1.0 - ink_amount) + STONE_INK_VALUE * ink_amount
    cover = np.clip(0.5 - distance, 0.0, 1.0)
    canvas[grid] = canvas[grid] * (1.0 - cover) + value * cover


def build_strata():
    rng = np.random.default_rng(4207)
    lump = unit_periodic_noise(14.0, rng)
    break_field = unit_periodic_noise(10.0, rng)
    canvas = np.full((BODY_ROWS, WIDTH), STONE_CREVICE_RATIO * STRATA_STONE_TARGET, dtype=np.float32)
    for block in build_stone_block_list(rng):
        paint_stone_block(canvas, block, lump, break_field, rng)
    raw_mean = float(canvas.mean())
    body = canvas * (STRATA_STONE_TARGET / raw_mean)
    image = assemble_banded_image(body)
    image = apply_uneven_foot(image, rng, 85.0, int(rng.integers(12, 19)), int(rng.integers(6, 11)), 55)
    lip_image = 0.67 * 255.0 + 5.0 * periodic_noise(HEIGHT, WIDTH, 8.0, 5.0, rng)
    image = apply_ragged_lip(image, rng, lip_image)
    print("Strata stone raw body mean %.1f -> %.1f" % (raw_mean, STRATA_STONE_TARGET))
    return np.clip(image, 0, 255).astype(np.uint8)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--style", default="Rock", choices=sorted(list(STYLES) + ["Strata"]))
    parser.add_argument("--out", required=True)
    arguments = parser.parse_args()
    if arguments.style == "Strata":
        grey = build_strata()
    elif arguments.style == "Rock":
        grey = build_rock()
    else:
        grey = build(arguments.style)
    rgba = np.dstack([grey, grey, grey, np.full_like(grey, 255)])
    cv2.imwrite(arguments.out, cv2.cvtColor(rgba, cv2.COLOR_RGBA2BGRA))
    body_mean = float(grey[LIP_ROWS:BODY_END_ROW].mean())
    print("%s final body mean %.1f" % (arguments.style, body_mean))


if __name__ == "__main__":
    main()
