"""Placeholder ground fills for the first biomes (Grassland meadow, Farmland wheat). The owner repaints these later.

Same conventions as ground_fill_placeholders.py (seamless 1024 px, one texture per ~12 m of ground), and it borrows that
script's drawing helpers so the two sets read as one hand.

Run: python Tools/terrain_edge_mock/biome_fill_placeholders.py
"""
import os

import numpy as np
from PIL import Image

import ground_fill_placeholders as fills

OUTPUT_FOLDER = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "Textures", "Terrain", "Biomes")
PREVIEW_FOLDER = fills.DEFAULT_PREVIEW_FOLDER

MEADOW_BASE_COLOUR = (104, 128, 66)
MEADOW_LIGHT_BLADE_COLOUR = (136, 156, 84)
MEADOW_DARK_BLADE_COLOUR = (78, 100, 54)
WHEAT_BASE_COLOUR = (188, 152, 70)
WHEAT_LIGHT_STALK_COLOUR = (216, 184, 98)
WHEAT_FURROW_COLOUR = (140, 106, 50)
# Furrows run one way across the whole field, so a wheat patch reads as planted rather than as dry grass.
WHEAT_FURROW_ANGLE_RADIANS = 0.35


def build_meadow(rng):
    rgb = fills.base_with_variation(rng, MEADOW_BASE_COLOUR, 0.07, (180, 60))
    light_blades = fills.scatter_strokes(rng, 2600, 10, 22, np.pi * 0.5, 0.5, 2, 0.25)
    dark_blades = fills.scatter_strokes(rng, 1700, 8, 18, np.pi * 0.5, 0.6, 2, 0.25)
    rgb = fills.composite(rgb, np.clip(dark_blades, 0.0, 1.0) * 0.55, MEADOW_DARK_BLADE_COLOUR)
    rgb = fills.composite(rgb, np.clip(light_blades, 0.0, 1.0) * 0.6, MEADOW_LIGHT_BLADE_COLOUR)
    return rgb


def build_wheat(rng):
    rgb = fills.base_with_variation(rng, WHEAT_BASE_COLOUR, 0.06, (200, 70))
    furrows = fills.scatter_strokes(rng, 520, 120, 260, WHEAT_FURROW_ANGLE_RADIANS, 0.03, 3, 0.04)
    stalks = fills.scatter_strokes(rng, 4200, 8, 18, WHEAT_FURROW_ANGLE_RADIANS + np.pi * 0.5, 0.35, 2, 0.2)
    rgb = fills.composite(rgb, np.clip(furrows, 0.0, 1.0) * 0.45, WHEAT_FURROW_COLOUR)
    rgb = fills.composite(rgb, np.clip(stalks, 0.0, 1.0) * 0.6, WHEAT_LIGHT_STALK_COLOUR)
    return rgb


BIOME_FILLS = (("Fill_Meadow", build_meadow, 4101), ("Fill_Wheat", build_wheat, 4102))


def main():
    os.makedirs(OUTPUT_FOLDER, exist_ok=True)
    os.makedirs(PREVIEW_FOLDER, exist_ok=True)
    for name, builder, seed in BIOME_FILLS:
        pixels = np.round(np.clip(builder(np.random.default_rng(seed)), 0.0, 255.0)).astype(np.uint8)
        Image.fromarray(pixels, "RGB").save(os.path.join(OUTPUT_FOLDER, name + ".png"))
        Image.fromarray(np.tile(pixels, (2, 2, 1)), "RGB").save(os.path.join(PREVIEW_FOLDER, name + "_2x2.png"))
        mean_srgb = pixels.reshape(-1, 3).mean(axis=0)
        print("%s  mean sRGB (%.0f,%.0f,%.0f)" % (name, mean_srgb[0], mean_srgb[1], mean_srgb[2]))


if __name__ == "__main__":
    main()
