"""Procedural tileable greyscale fills for the painted-ground edge bands (slab on top of a wall, talus at its foot).

Run: python Tools/terrain_edge_mock/edge_band_fills.py [--out-folder Assets/PaintedGround/Textures/EdgeBands]
Writes EdgeBand_Slab.png and EdgeBand_Talus.png, 1024x1024, mean value near 0.5, seamless (distances wrap modulo the size).
"""
import argparse
import os

import numpy
from PIL import Image

TEXTURE_SIZE = 1024
RANDOM_SEED = 20261129


def wrapped_voronoi(cell_count: int, rng: numpy.random.Generator):
    """Returns (nearest index, nearest distance, second-nearest distance) per pixel with toroidal wrap."""
    seed_points = rng.uniform(0, TEXTURE_SIZE, size=(cell_count, 2))
    coordinate = numpy.arange(TEXTURE_SIZE, dtype=numpy.float32)
    grid_y, grid_x = numpy.meshgrid(coordinate, coordinate, indexing="ij")
    nearest_distance = numpy.full((TEXTURE_SIZE, TEXTURE_SIZE), 1e9, dtype=numpy.float32)
    second_distance = numpy.full((TEXTURE_SIZE, TEXTURE_SIZE), 1e9, dtype=numpy.float32)
    nearest_index = numpy.zeros((TEXTURE_SIZE, TEXTURE_SIZE), dtype=numpy.int32)
    for seed_index in range(cell_count):
        delta_x = numpy.abs(grid_x - seed_points[seed_index, 0])
        delta_y = numpy.abs(grid_y - seed_points[seed_index, 1])
        delta_x = numpy.minimum(delta_x, TEXTURE_SIZE - delta_x)
        delta_y = numpy.minimum(delta_y, TEXTURE_SIZE - delta_y)
        distance = numpy.sqrt(delta_x * delta_x + delta_y * delta_y)
        closer = distance < nearest_distance
        second_distance = numpy.where(closer, nearest_distance, numpy.minimum(second_distance, distance))
        nearest_index = numpy.where(closer, seed_index, nearest_index)
        nearest_distance = numpy.where(closer, distance, nearest_distance)
    return nearest_index, nearest_distance, second_distance, seed_points


def tileable_noise(grain_cells: int, rng: numpy.random.Generator):
    lattice = rng.random((grain_cells, grain_cells)).astype(numpy.float32)
    # Upsample the small lattice with wrap-around bilinear interpolation so it tiles.
    scale = TEXTURE_SIZE / grain_cells
    coordinate = numpy.arange(TEXTURE_SIZE) / scale
    index_low = numpy.floor(coordinate).astype(int) % grain_cells
    index_high = (index_low + 1) % grain_cells
    blend = (coordinate - numpy.floor(coordinate)).astype(numpy.float32)
    rows = lattice[index_low] * (1 - blend)[:, None] + lattice[index_high] * blend[:, None]
    result = rows[:, index_low] * (1 - blend)[None, :] + rows[:, index_high] * blend[None, :]
    return result


def normalise_mean(image: numpy.ndarray, target_mean: float = 0.5) -> numpy.ndarray:
    return numpy.clip(image + (target_mean - image.mean()), 0.0, 1.0)


def build_slab(rng: numpy.random.Generator) -> numpy.ndarray:
    nearest_index, nearest_distance, second_distance, seed_points = wrapped_voronoi(40, rng)
    slab_tones = rng.uniform(0.42, 0.62, size=len(seed_points)).astype(numpy.float32)
    image = slab_tones[nearest_index] + (tileable_noise(256, rng) - 0.5) * 0.04
    border_distance = (second_distance - nearest_distance) * 0.5
    border_width = rng.uniform(2.0, 4.0)
    crack_mask = border_distance < (border_width * 0.5)
    # About a quarter of the border length is broken: low-frequency noise gates the crack.
    breaks = tileable_noise(14, rng) > 0.75
    crack_mask &= ~breaks
    image = numpy.where(crack_mask, 0.12, image)
    # A few long thin hair cracks inside slabs: thin iso-lines of a low-frequency noise field.
    hair_field = tileable_noise(6, rng)
    hair_mask = (numpy.abs(hair_field - 0.5) < 0.004) & (tileable_noise(10, rng) > 0.55)
    image = numpy.where(hair_mask, 0.2, image)
    return normalise_mean(image)


def build_talus(rng: numpy.random.Generator) -> numpy.ndarray:
    nearest_index, nearest_distance, second_distance, seed_points = wrapped_voronoi(480, rng)
    coordinate = numpy.arange(TEXTURE_SIZE, dtype=numpy.float32)
    grid_y, grid_x = numpy.meshgrid(coordinate, coordinate, indexing="ij")
    stone_base = rng.uniform(0.45, 0.62, size=len(seed_points)).astype(numpy.float32)
    delta_x = grid_x - seed_points[nearest_index, 0]
    delta_y = grid_y - seed_points[nearest_index, 1]
    delta_x = (delta_x + TEXTURE_SIZE / 2) % TEXTURE_SIZE - TEXTURE_SIZE / 2
    delta_y = (delta_y + TEXTURE_SIZE / 2) % TEXTURE_SIZE - TEXTURE_SIZE / 2
    # Lighter toward the upper-left of each stone: lit-from-upper-left gradient across its own extent.
    stone_radius = numpy.maximum(nearest_distance + second_distance, 1.0) * 0.5
    light = numpy.clip(-(delta_x + delta_y) / (2.0 * stone_radius), -1.0, 1.0)
    image = stone_base[nearest_index] + light * 0.13
    image += (tileable_noise(200, rng) - 0.5) * 0.05
    border_distance = (second_distance - nearest_distance) * 0.5
    gap_half_width = rng.uniform(3.0, 6.0) * 0.5
    image = numpy.where(border_distance < gap_half_width, 0.15, image)
    outline = (border_distance >= gap_half_width) & (border_distance < gap_half_width + 1.5)
    image = numpy.where(outline, 0.2, image)
    return normalise_mean(image)


def build_mottle(rng: numpy.random.Generator) -> numpy.ndarray:
    """Wet mottled rock: soft blotches, lighter pebble dabs with a darker rim, a few short thin cracks. No cell outlines."""
    field = tileable_noise(5, rng) * 0.5 + tileable_noise(14, rng) * 0.3 + tileable_noise(36, rng) * 0.2
    field = (field - field.mean()) / field.std()
    image = 0.5 + numpy.tanh(field * 1.1) * 0.11
    # Fine grain keeps the wet rock from looking airbrushed.
    image += (tileable_noise(256, rng) - 0.5) * 0.03
    offsets = numpy.arange(-26, 27)
    patch_y, patch_x = numpy.meshgrid(offsets, offsets, indexing="ij")
    patch_distance = numpy.sqrt(patch_x * patch_x + patch_y * patch_y)
    for dab_index in range(250):
        centre_x = int(rng.integers(0, TEXTURE_SIZE))
        centre_y = int(rng.integers(0, TEXTURE_SIZE))
        radius = rng.uniform(5.0, 15.0)
        lift = rng.uniform(0.04, 0.09)
        rows = (centre_y + offsets) % TEXTURE_SIZE
        columns = (centre_x + offsets) % TEXTURE_SIZE
        inside = numpy.clip(1.0 - (patch_distance / radius) ** 2, 0.0, 1.0)
        rim = numpy.exp(-((patch_distance - radius) / 1.6) ** 2)
        patch = image[numpy.ix_(rows, columns)]
        patch = patch + inside * lift - rim * 0.05
        image[numpy.ix_(rows, columns)] = patch
    for crack_index in range(int(rng.integers(8, 13))):
        position = rng.uniform(0, TEXTURE_SIZE, size=2)
        heading = rng.uniform(0, 2 * numpy.pi)
        length = int(rng.integers(10, 41))
        for step in range(length):
            heading += rng.normal(0, 0.25)
            position = position + numpy.array([numpy.cos(heading), numpy.sin(heading)])
            pixel_x = int(position[0]) % TEXTURE_SIZE
            pixel_y = int(position[1]) % TEXTURE_SIZE
            image[pixel_y, pixel_x] -= 0.16
    image = normalise_mean(image)
    low, high = numpy.percentile(image, [10, 90])
    print("EdgeBand_Mottle p90-p10 spread", round(float(high - low), 4))
    return image


def save_greyscale(image: numpy.ndarray, path: str) -> None:
    byte_image = (numpy.clip(image, 0, 1) * 255.0 + 0.5).astype(numpy.uint8)
    Image.fromarray(numpy.stack([byte_image] * 3, axis=-1), "RGB").save(path)


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--out-folder", default=os.path.join("Assets", "PaintedGround", "Textures", "EdgeBands"))
    arguments = parser.parse_args()
    os.makedirs(arguments.out_folder, exist_ok=True)
    rng = numpy.random.default_rng(RANDOM_SEED)
    mottle_rng = numpy.random.default_rng(RANDOM_SEED + 1)
    for file_name, builder, builder_rng in (("EdgeBand_Slab.png", build_slab, rng), ("EdgeBand_Talus.png", build_talus, rng),
                                            ("EdgeBand_Mottle.png", build_mottle, mottle_rng)):
        image = builder(builder_rng)
        path = os.path.join(arguments.out_folder, file_name)
        save_greyscale(image, path)
        print(file_name, "mean", round(float(image.mean()), 4))
        preview_folder = os.path.join(os.path.dirname(os.path.abspath(__file__)), "previews")
        os.makedirs(preview_folder, exist_ok=True)
        tiled = numpy.tile(image, (2, 2))
        save_greyscale(tiled, os.path.join(preview_folder, file_name.replace(".png", "_2x2.png")))


if __name__ == "__main__":
    main()
