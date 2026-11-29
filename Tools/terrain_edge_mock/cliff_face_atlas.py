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


def build_strata():
    """Chunky outcrop: horizontal bedding bands, staggered masonry joints. Own RNG; other styles untouched."""
    rng = np.random.default_rng(4207)
    rows_3 = 3 * BODY_ROWS
    canvas = np.full((rows_3, WIDTH), 140.0, dtype=np.float32)
    grain = np.tile(periodic_noise(BODY_ROWS, WIDTH, 2.5, 2.5, rng), (3, 1))
    blotch = np.tile(periodic_noise(BODY_ROWS, WIDTH, 40.0, 14.0, rng), (3, 1))
    band_count = 5
    thickness = rng.uniform(0.6, 1.5, band_count)
    thickness = thickness / thickness.sum() * BODY_ROWS
    starts = np.concatenate([[0.0], np.cumsum(thickness)])
    band_grey = rng.uniform(0.45, 0.65, band_count) * 255.0
    wander = [np.clip(periodic_noise(1, WIDTH, 14.0, 1.0, rng)[0] * 1.8, -3.0, 3.0) for _ in range(band_count)]
    wander.append(wander[0])
    breaks = [periodic_noise(1, WIDTH, 10.0, 1.0, rng)[0] for _ in range(band_count)]
    breaks.append(breaks[0])
    joint_gap_noise = periodic_noise(1, BODY_ROWS, 12.0, 1.0, rng)[0]
    for repeat in range(3):
        for band in range(band_count):
            top = repeat * BODY_ROWS + starts[band] + wander[band]
            bottom = repeat * BODY_ROWS + starts[band + 1] + wander[band + 1]
            row_low = max(0, int(top.min()) - 1)
            row_high = min(rows_3, int(bottom.max()) + 2)
            rows = np.arange(row_low, row_high, dtype=np.float32)[:, None]
            block_count = int(rng.integers(4, 9))
            raw = rng.uniform(192.0, 512.0, block_count)
            raw = raw / raw.sum() * WIDTH
            edges = np.concatenate([[0.0], np.cumsum(raw)]) + rng.uniform(0, WIDTH)
            for block in range(block_count):
                left = edges[block]
                right = edges[block + 1]
                columns = np.arange(int(math.floor(left)), int(math.floor(right)) + 1)
                wrapped = columns % WIDTH
                from_top = rows - top[wrapped][None, :]
                from_bottom = bottom[wrapped][None, :] - rows
                inside = (from_top >= 0.0) & (from_bottom > 0.0)
                grey = band_grey[band] + rng.uniform(-7.0, 7.0)
                value = grey + 7.0 * grain[row_low:row_high][:, wrapped] + 5.0 * blotch[row_low:row_high][:, wrapped]
                chip_noise = np.abs(periodic_noise(1, WIDTH, 5.0, 1.0, rng)[0])[wrapped][None, :]
                highlight = np.clip(1.0 - from_top / (5.0 + 4.0 * chip_noise), 0.0, 1.0)
                shade = np.clip(1.0 - from_bottom / 11.0, 0.0, 1.0)
                value = value + 30.0 * highlight - 22.0 * shade
                phase = rng.uniform(0, 6.28)
                joint_x = left + 3.0 * np.sin(rows * 0.045 + phase)
                across = columns[None, :] - joint_x
                gap = (np.abs(joint_gap_noise[rows[:, 0].astype(int) % BODY_ROWS]) > 1.5)[:, None]
                joint = (np.abs(across) < 1.6) & (from_top > 4.0) & (from_bottom > 3.0) & (~gap)
                value = value - 14.0 * np.clip(1.0 - across / 9.0, 0.0, 1.0) * (across >= 0)
                value = np.where(joint, 40.0, value)
                top_ink = (from_top < 2.2) & (from_top >= 0.0) & (breaks[band][wrapped][None, :] < 1.25)
                bottom_ink = (from_bottom < 2.2) & (breaks[band + 1][wrapped][None, :] < 1.25)
                value = np.where(top_ink | bottom_ink, 38.0, value)
                if rng.random() < 0.45:
                    radius = rng.uniform(10.0, 22.0)
                    corner = (across < radius - 3.0 * np.sin(rows * 0.045 + phase)) & (from_top < radius) & (across >= -3.0)
                    outside = (across - radius) ** 2 + (from_top - radius) ** 2 > radius ** 2
                    value = np.where(corner & outside & inside, 70.0, value)
                target = canvas[row_low:row_high]
                target[:, wrapped] = np.where(inside, value, target[:, wrapped])
    body = canvas[BODY_ROWS:2 * BODY_ROWS]

    image = np.zeros((HEIGHT, WIDTH), dtype=np.float32)
    image[LIP_ROWS:BODY_END_ROW] = body
    image[:LIP_ROWS] = body[-LIP_ROWS:]
    image[BODY_END_ROW:] = body[:HEIGHT - BODY_END_ROW]

    row_values = np.arange(HEIGHT, dtype=np.float32)
    foot_mix = smoothstep(BODY_END_ROW, BODY_END_ROW + 40, row_values)[:, None]
    foot = 100.0 + 8.0 * periodic_noise(HEIGHT, WIDTH, 4.0, 4.0, rng)
    image = image * (1.0 - foot_mix) + foot * foot_mix
    foot_layer = np.ascontiguousarray(np.clip(image, 0, 255).astype(np.uint8))
    for _ in range(95):
        center_x = int(rng.integers(0, WIDTH))
        center_y = int(rng.integers(BODY_END_ROW + 30, HEIGHT - 6))
        axes = (int(rng.integers(8, 24)), int(rng.integers(6, 17)))
        angle = float(rng.uniform(-25, 25))
        fill = int(rng.integers(88, 122))
        for offset in (-WIDTH, 0, WIDTH):
            center = (center_x + offset, center_y)
            cv2.ellipse(foot_layer, center, axes, angle, 0, 360, 30, -1, cv2.LINE_AA)
            cv2.ellipse(foot_layer, center, (max(2, axes[0] - 2), max(2, axes[1] - 2)), angle, 0, 360, fill, -1, cv2.LINE_AA)
            cv2.ellipse(foot_layer, (center[0] - 2, center[1] - 3), (max(2, axes[0] // 2), max(1, axes[1] // 3)), angle,
                        180, 360, min(255, fill + 22), 2, cv2.LINE_AA)
    image = foot_layer.astype(np.float32)

    jag = periodic_noise(1, WIDTH, 5.0, 1.0, rng)[0] * 8.0 + periodic_noise(1, WIDTH, 45.0, 1.0, rng)[0] * 9.0
    edge_row = np.minimum(LIP_ROWS - 24 + jag, LIP_ROWS - 3)[None, :]
    rows_index = row_values[:, None]
    lip = 0.80 * 255.0 + 7.0 * periodic_noise(HEIGHT, WIDTH, 8.0, 5.0, rng)
    lip_mask = (rows_index < edge_row).astype(np.float32)
    pit_layer = np.zeros((HEIGHT, WIDTH), dtype=np.uint8)
    for _ in range(26):
        center_x = int(rng.integers(0, WIDTH))
        center_y = int(rng.integers(20, LIP_ROWS - 40))
        axes = (int(rng.integers(3, 8)), int(rng.integers(2, 5)))
        for offset in (-WIDTH, 0, WIDTH):
            cv2.ellipse(pit_layer, (center_x + offset, center_y), axes, 0, 0, 360, 255, -1, cv2.LINE_AA)
    pits = pit_layer.astype(np.float32) / 255.0
    lip = lip * (1.0 - 0.6 * pits)
    ink_edge = ((rows_index >= edge_row) & (rows_index < edge_row + 2.5)).astype(np.float32)
    image = image * (1.0 - lip_mask) + lip * lip_mask
    image = image * (1.0 - ink_edge) + 40.0 * ink_edge
    return np.clip(image, 0, 255).astype(np.uint8)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--style", default="Rock", choices=sorted(list(STYLES) + ["Strata"]))
    parser.add_argument("--out", required=True)
    arguments = parser.parse_args()
    grey = build_strata() if arguments.style == "Strata" else build(arguments.style)
    rgba = np.dstack([grey, grey, grey, np.full_like(grey, 255)])
    cv2.imwrite(arguments.out, cv2.cvtColor(rgba, cv2.COLOR_RGBA2BGRA))


if __name__ == "__main__":
    main()
