"""Quiet, seamless 512 px placeholder ground fills for the edge recreation scenes (MC-L8). The owner repaints these later.

Run: python Tools/terrain_edge_mock/ground_fill_placeholders.py
"""
import os

import numpy as np
from PIL import Image

SIZE = 512
MAX_SPREAD = 0.12
OUTPUT_FOLDER = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "PaintedGround", "Textures", "Recreations")

# name, base sRGB colour, mark kind, seed
FILLS = [
    ("Fill_Snow", (152, 152, 165), "dab", 11),
    ("Fill_BlueGround", (71, 86, 101), "dab", 12),
    ("Fill_ForestFloor", (84, 75, 55), "tick", 13),
    ("Fill_DarkBank", (36, 41, 40), "tick", 14),
    ("Fill_Sand", (127, 130, 127), "pebble", 15),
    ("Fill_Shelf", (78, 81, 83), "pebble", 16),
    ("Fill_Needles", (48, 37, 32), "streak", 17),
]


def luminance(rgb):
    return 0.2126 * rgb[..., 0] + 0.7152 * rgb[..., 1] + 0.0722 * rgb[..., 2]


def soft_blobs(rng, blob_size):
    """Wrapped low-pass noise in -1..1 whose features are roughly blob_size pixels."""
    noise = rng.standard_normal((SIZE, SIZE))
    frequency_y = np.fft.fftfreq(SIZE)[:, None]
    frequency_x = np.fft.fftfreq(SIZE)[None, :]
    sigma = 1.0 / (2.0 * np.pi * blob_size / 2.5)
    gaussian = np.exp(-(frequency_x ** 2 + frequency_y ** 2) / (2.0 * sigma ** 2))
    field = np.real(np.fft.ifft2(np.fft.fft2(noise) * gaussian))
    return field / np.abs(field).max()


def stamp_mark(mask, kind, rng):
    centre_y = int(rng.integers(0, SIZE))
    centre_x = int(rng.integers(0, SIZE))
    if kind == "dab":
        radius = int(rng.integers(7, 16))
        offsets_y, offsets_x = np.mgrid[-radius:radius + 1, -radius:radius + 1]
        inside = offsets_y ** 2 + offsets_x ** 2 <= radius ** 2
        points_y, points_x = offsets_y[inside], offsets_x[inside]
    elif kind == "pebble":
        radius = int(rng.integers(1, 3))
        offsets_y, offsets_x = np.mgrid[-radius:radius + 1, -radius:radius + 1]
        inside = offsets_y ** 2 + offsets_x ** 2 <= radius ** 2
        points_y, points_x = offsets_y[inside], offsets_x[inside]
    else:
        if kind == "tick":
            length, angle, thickness = int(rng.integers(8, 15)), np.pi / 2 + rng.normal(0, 0.35), 1
        else:
            length, angle, thickness = int(rng.integers(60, 121)), rng.normal(0, 0.25), 1
        steps = np.arange(length)
        line_y = np.round(steps * np.sin(angle)).astype(int)
        line_x = np.round(steps * np.cos(angle)).astype(int)
        thick = np.arange(-thickness + 1, 1)
        points_y = (line_y[:, None] + thick[None, :]).ravel()
        points_x = np.repeat(line_x, len(thick))
    mask[(centre_y + points_y) % SIZE, (centre_x + points_x) % SIZE] = rng.choice([-1.0, 1.0])


def build_fill(base_colour, kind, seed):
    rng = np.random.default_rng(seed)
    base = np.array(base_colour, dtype=np.float64) / 255.0
    shape_field = (soft_blobs(rng, 220) + soft_blobs(rng, 140) * 0.8 + soft_blobs(rng, 100) * 0.5) / 2.3
    gain = 1.0 + 0.06 * shape_field

    marks = np.zeros((SIZE, SIZE))
    target_coverage = float(rng.uniform(0.04, 0.08))
    attempts = 0
    while np.count_nonzero(marks) / marks.size < target_coverage and attempts < 20000:
        stamp_mark(marks, kind, rng)
        attempts += 1
    gain = gain * (1.0 + 0.045 * marks)

    rgb = np.clip(base[None, None, :] * gain[..., None], 0.0, 1.0)
    lum = luminance(rgb)
    low, high = np.percentile(lum, [0.5, 99.5])
    spread_relative = (high - low) / lum.mean()
    if spread_relative > MAX_SPREAD:
        mean_rgb = rgb.mean(axis=(0, 1))
        rgb = mean_rgb + (rgb - mean_rgb) * (MAX_SPREAD / spread_relative)
        lum = luminance(rgb)
        low, high = np.percentile(lum, [0.5, 99.5])
        spread_relative = (high - low) / lum.mean()
    return rgb, spread_relative, np.count_nonzero(marks) / marks.size


def main():
    os.makedirs(OUTPUT_FOLDER, exist_ok=True)
    for name, base_colour, kind, seed in FILLS:
        rgb, spread, coverage = build_fill(base_colour, kind, seed)
        pixels = np.round(rgb * 255.0).astype(np.uint8)
        Image.fromarray(pixels, "RGB").save(os.path.join(OUTPUT_FOLDER, name + ".png"))
        print("%s  mean L %.3f  spread (p0.5-p99.5 / mean) %.1f%%  mark coverage %.1f%%" % (name, luminance(rgb).mean(), spread * 100.0, coverage * 100.0))


if __name__ == "__main__":
    main()
