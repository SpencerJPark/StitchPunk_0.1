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
# Farmland follows Tasks/References/Farm.png: muted ochre wheat, olive crop rows, brown ploughed earth.
WHEAT_BASE_COLOUR = (172, 146, 74)
WHEAT_LIGHT_STALK_COLOUR = (196, 172, 96)
WHEAT_FURROW_COLOUR = (128, 104, 52)
CROP_BASE_COLOUR = (118, 132, 64)
CROP_LIGHT_LEAF_COLOUR = (146, 156, 82)
CROP_FURROW_COLOUR = (84, 98, 48)
PLOUGHED_BASE_COLOUR = (112, 88, 58)
PLOUGHED_RIDGE_COLOUR = (136, 110, 74)
PLOUGHED_FURROW_COLOUR = (80, 62, 42)
# Rows run along the texture's X, which is world X: the generator lays every field on the world axes so the rows line up with it.
ROWS_PER_TEXTURE = 10
ROW_WAVES_PER_TEXTURE = 3


def furrow_rows(rng, line_half_width, wobble_pixels):
    """Alpha of evenly spaced rows along X with a slow wobble; whole rows and whole waves per texture keep it seamless."""
    size = fills.SIZE
    rows_y, columns_x = np.mgrid[0:size, 0:size].astype(np.float64)
    phase = rng.uniform(0.0, 2.0 * np.pi)
    wobble = wobble_pixels * np.sin(columns_x / size * 2.0 * np.pi * ROW_WAVES_PER_TEXTURE + phase)
    period = size / ROWS_PER_TEXTURE
    distance = np.abs(((rows_y + wobble) % period) - period * 0.5)
    return np.clip(1.0 - (distance - line_half_width) / 3.0, 0.0, 1.0)


def build_meadow(rng):
    rgb = fills.base_with_variation(rng, MEADOW_BASE_COLOUR, 0.07, (180, 60))
    light_blades = fills.scatter_strokes(rng, 2600, 10, 22, np.pi * 0.5, 0.5, 2, 0.25)
    dark_blades = fills.scatter_strokes(rng, 1700, 8, 18, np.pi * 0.5, 0.6, 2, 0.25)
    rgb = fills.composite(rgb, np.clip(dark_blades, 0.0, 1.0) * 0.55, MEADOW_DARK_BLADE_COLOUR)
    rgb = fills.composite(rgb, np.clip(light_blades, 0.0, 1.0) * 0.6, MEADOW_LIGHT_BLADE_COLOUR)
    return rgb


def build_wheat(rng):
    rgb = fills.base_with_variation(rng, WHEAT_BASE_COLOUR, 0.05, (200, 70))
    stalks = fills.scatter_strokes(rng, 4200, 8, 18, np.pi * 0.5, 0.35, 2, 0.2)
    rgb = fills.composite(rgb, np.clip(stalks, 0.0, 1.0) * 0.5, WHEAT_LIGHT_STALK_COLOUR)
    rgb = fills.composite(rgb, furrow_rows(rng, 7.0, 5.0) * 0.6, WHEAT_FURROW_COLOUR)
    return rgb


def build_crop_rows(rng):
    rgb = fills.base_with_variation(rng, CROP_BASE_COLOUR, 0.05, (190, 64))
    leaves = fills.scatter_strokes(rng, 3000, 6, 14, np.pi * 0.5, 0.6, 2, 0.25)
    rgb = fills.composite(rgb, np.clip(leaves, 0.0, 1.0) * 0.5, CROP_LIGHT_LEAF_COLOUR)
    # Turned a quarter from the wheat's rows, so neighbouring fields are not all combed the same way.
    rgb = fills.composite(rgb, furrow_rows(rng, 9.0, 4.0).T * 0.65, CROP_FURROW_COLOUR)
    return rgb


def build_ploughed(rng):
    rgb = fills.base_with_variation(rng, PLOUGHED_BASE_COLOUR, 0.06, (170, 50))
    clods = fills.scatter_strokes(rng, 1800, 4, 10, 0.0, 0.8, 2, 0.3)
    rgb = fills.composite(rgb, np.clip(clods, 0.0, 1.0) * 0.4, PLOUGHED_RIDGE_COLOUR)
    rgb = fills.composite(rgb, furrow_rows(rng, 12.0, 3.0) * 0.7, PLOUGHED_FURROW_COLOUR)
    return rgb


BIOME_FILLS = (("Fill_Meadow", build_meadow, 4101), ("Fill_Wheat", build_wheat, 4102),
               ("Fill_CropRows", build_crop_rows, 4103), ("Fill_Ploughed", build_ploughed, 4104))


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
