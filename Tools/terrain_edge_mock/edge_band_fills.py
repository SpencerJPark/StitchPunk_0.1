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


def wrapped_gaussian_blur(image: numpy.ndarray, sigma: float) -> numpy.ndarray:
    """Gaussian blur in the frequency domain, so the result tiles by construction."""
    size = image.shape[0]
    frequency = numpy.fft.fftfreq(size)
    frequency_y, frequency_x = numpy.meshgrid(frequency, frequency, indexing="ij")
    kernel = numpy.exp(-2.0 * (numpy.pi * sigma) ** 2 * (frequency_x ** 2 + frequency_y ** 2))
    return numpy.real(numpy.fft.ifft2(numpy.fft.fft2(image) * kernel)).astype(numpy.float32)


def soft_wrapped_field(sigma: float, rng: numpy.random.Generator) -> numpy.ndarray:
    """Zero-mean, unit-deviation blurred white noise: smooth blobs with no lattice artefacts."""
    field = wrapped_gaussian_blur(rng.standard_normal((TEXTURE_SIZE, TEXTURE_SIZE)).astype(numpy.float32), sigma)
    return (field - field.mean()) / field.std()


def rasterise_polyline(points: list, alpha_along_length, line_width: float) -> numpy.ndarray:
    """Soft 0..1 coverage of a polyline whose points wrap modulo the texture size.
    alpha_along_length maps 0..1 progress along the line to an opacity."""
    raster = numpy.zeros((TEXTURE_SIZE, TEXTURE_SIZE), dtype=numpy.float32)
    segment_lengths = [float(numpy.hypot(*(numpy.array(points[index + 1]) - numpy.array(points[index]))))
                       for index in range(len(points) - 1)]
    total_length = sum(segment_lengths)
    travelled = 0.0
    for index, segment_length in enumerate(segment_lengths):
        step_count = max(int(segment_length / 0.6), 1)
        fractions = numpy.arange(step_count) / step_count
        start = numpy.array(points[index])
        end = numpy.array(points[index + 1])
        positions = start[None, :] + (end - start)[None, :] * fractions[:, None]
        progress = (travelled + fractions * segment_length) / total_length
        alphas = alpha_along_length(progress).astype(numpy.float32)
        pixel_x = numpy.floor(positions[:, 0]).astype(int) % TEXTURE_SIZE
        pixel_y = numpy.floor(positions[:, 1]).astype(int) % TEXTURE_SIZE
        numpy.maximum.at(raster, (pixel_y, pixel_x), alphas)
        travelled += segment_length
    sigma = max(line_width * 0.5, 0.6)
    blurred = wrapped_gaussian_blur(raster, sigma)
    return numpy.clip(blurred * sigma * numpy.sqrt(2.0 * numpy.pi) * 1.1, 0.0, 1.0)


def fade_at_both_ends(progress: numpy.ndarray) -> numpy.ndarray:
    return numpy.clip(numpy.sin(progress * numpy.pi) * 2.2, 0.0, 1.0)


def wandering_points(start: numpy.ndarray, heading: float, segment_count: int, segment_length_range: tuple,
                     turn_sigma: float, rng: numpy.random.Generator) -> list:
    points = [start.copy()]
    for segment_index in range(segment_count):
        heading += rng.normal(0, turn_sigma)
        length = rng.uniform(*segment_length_range)
        points.append(points[-1] + numpy.array([numpy.cos(heading), numpy.sin(heading)]) * length)
    return points


def build_wet_rock(rng: numpy.random.Generator) -> numpy.ndarray:
    """Dark wet rock wash: broad soft value shifts, a few thin wandering cracks, faint paler streaks."""
    field = soft_wrapped_field(170.0, rng) * 0.7 + soft_wrapped_field(70.0, rng) * 0.3 + soft_wrapped_field(28.0, rng) * 0.04
    field = (field - field.mean()) / field.std()
    image = 0.5 + field * 0.075
    image += soft_wrapped_field(2.5, rng) * 0.006
    for streak_index in range(4):
        start = rng.uniform(0, TEXTURE_SIZE, size=2)
        points = wandering_points(start, rng.uniform(0, 2 * numpy.pi), 4, (120, 260), 0.25, rng)
        image += rasterise_polyline(points, fade_at_both_ends, 14.0) * 0.035
    for crack_index in range(int(rng.integers(4, 7))):
        start = rng.uniform(0, TEXTURE_SIZE, size=2)
        points = wandering_points(start, rng.uniform(0, 2 * numpy.pi), int(rng.integers(3, 7)), (70, 190), 0.4, rng)
        crack = rasterise_polyline(points, fade_at_both_ends, rng.uniform(2.2, 3.4))
        image -= crack * rng.uniform(0.17, 0.26)
    image = normalise_mean(image)
    low, high = numpy.percentile(image, [10, 90])
    print("EdgeBand_WetRock p90-p10 spread", round(float(high - low), 4))
    return image


def label_plates_on_torus(crack_coverage: numpy.ndarray, grid_size: int = 256) -> numpy.ndarray:
    """Flood-fill the regions between cracks on a coarse torus grid; returns labels at full resolution."""
    block = TEXTURE_SIZE // grid_size
    blocked = (crack_coverage.reshape(grid_size, block, grid_size, block).max(axis=(1, 3)) > 0.25)
    labels = numpy.full((grid_size, grid_size), -1, dtype=numpy.int32)
    next_label = 0
    for start_y in range(grid_size):
        for start_x in range(grid_size):
            if blocked[start_y, start_x] or labels[start_y, start_x] >= 0:
                continue
            stack = [(start_y, start_x)]
            labels[start_y, start_x] = next_label
            while stack:
                current_y, current_x = stack.pop()
                for neighbour_y, neighbour_x in (((current_y + 1) % grid_size, current_x), ((current_y - 1) % grid_size, current_x),
                                                 (current_y, (current_x + 1) % grid_size), (current_y, (current_x - 1) % grid_size)):
                    if not blocked[neighbour_y, neighbour_x] and labels[neighbour_y, neighbour_x] < 0:
                        labels[neighbour_y, neighbour_x] = next_label
                        stack.append((neighbour_y, neighbour_x))
            next_label += 1
    return numpy.repeat(numpy.repeat(labels, block, axis=0), block, axis=1)


def wrapping_crack_points(fixed_coordinate: float, waypoint_count: int, sideways_sigma: float, horizontal: bool) -> list:
    # Both ends share the fixed coordinate so the line closes across the tile edge.
    points = []
    for waypoint_index in range(waypoint_count + 1):
        along = waypoint_index / waypoint_count * TEXTURE_SIZE
        is_end = waypoint_index in (0, waypoint_count)
        sideways = 0.0 if is_end else float(numpy.random.default_rng(int(fixed_coordinate * 1000) + waypoint_index).normal(0, sideways_sigma))
        across = fixed_coordinate + sideways
        points.append(numpy.array([along, across]) if horizontal else numpy.array([across, along]))
    return points


def build_snow_slab(rng: numpy.random.Generator) -> numpy.ndarray:
    """Pale slab: a few long wrapping cracks split the tile into big plates, each with its own gentle tone."""
    full_alpha = lambda progress: numpy.ones_like(progress)
    crack_layers = []
    for row in rng.uniform(0.0, 1.0, size=2) * TEXTURE_SIZE:
        points = wrapping_crack_points(float(row), int(rng.integers(5, 8)), 55.0, True)
        crack_layers.append(rasterise_polyline(points, full_alpha, 3.2))
    for column in rng.uniform(0.0, 1.0, size=2) * TEXTURE_SIZE:
        points = wrapping_crack_points(float(column), int(rng.integers(4, 7)), 60.0, False)
        crack_layers.append(rasterise_polyline(points, full_alpha, 3.0))
    plate_crack_coverage = numpy.maximum.reduce(crack_layers)
    labels = label_plates_on_torus(plate_crack_coverage)
    label_tones = rng.uniform(-0.06, 0.06, size=int(labels.max()) + 2).astype(numpy.float32)
    plate_tone = wrapped_gaussian_blur(label_tones[labels], 3.0)
    image = 0.52 + plate_tone + soft_wrapped_field(110.0, rng) * 0.03 + soft_wrapped_field(40.0, rng) * 0.008
    image += soft_wrapped_field(2.0, rng) * 0.006
    cracks = plate_crack_coverage
    # Short side cracks that fade out, so not every line is a plate border.
    for branch_index in range(3):
        start = rng.uniform(0, TEXTURE_SIZE, size=2)
        points = wandering_points(start, rng.uniform(0, 2 * numpy.pi), int(rng.integers(2, 4)), (80, 200), 0.3, rng)
        cracks = numpy.maximum(cracks, rasterise_polyline(points, lambda progress: numpy.clip(1.6 - progress * 1.6, 0, 1), 2.2))
    image = image * (1.0 - cracks) + 0.25 * cracks
    print("EdgeBand_SnowSlab plates", int(len(numpy.unique(labels[labels >= 0]))))
    return normalise_mean(image)


COMPARE_FOLDER = os.path.join("Assets", "_Vault", "Tasks", "Captures", "MovableCliffs_LookRound18_2026-11-29", "targets")


def save_comparison(image: numpy.ndarray, target_file_name: str, compare_name: str) -> None:
    target = Image.open(os.path.join(COMPARE_FOLDER, target_file_name)).convert("RGB")
    target_height = target.height
    byte_image = (numpy.clip(image, 0, 1) * 255.0 + 0.5).astype(numpy.uint8)
    texture = Image.fromarray(numpy.stack([byte_image] * 3, axis=-1), "RGB").resize((target_height, target_height), Image.LANCZOS)
    canvas = Image.new("RGB", (target.width + texture.width, target_height))
    canvas.paste(target, (0, 0))
    canvas.paste(texture, (target.width, 0))
    canvas.save(os.path.join(COMPARE_FOLDER, "compare_" + compare_name + ".png"))


def save_greyscale(image: numpy.ndarray, path: str) -> None:
    byte_image = (numpy.clip(image, 0, 1) * 255.0 + 0.5).astype(numpy.uint8)
    Image.fromarray(numpy.stack([byte_image] * 3, axis=-1), "RGB").save(path)


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--out-folder", default=os.path.join("Assets", "PaintedGround", "Textures", "EdgeBands"))
    parser.add_argument("--only-new", action="store_true", help="build only EdgeBand_WetRock and EdgeBand_SnowSlab")
    arguments = parser.parse_args()
    os.makedirs(arguments.out_folder, exist_ok=True)
    rng = numpy.random.default_rng(RANDOM_SEED)
    mottle_rng = numpy.random.default_rng(RANDOM_SEED + 1)
    builds = [("EdgeBand_WetRock.png", build_wet_rock, numpy.random.default_rng(RANDOM_SEED + 2)),
              ("EdgeBand_SnowSlab.png", build_snow_slab, numpy.random.default_rng(RANDOM_SEED + 3))]
    if not arguments.only_new:
        builds = [("EdgeBand_Slab.png", build_slab, rng), ("EdgeBand_Talus.png", build_talus, rng),
                  ("EdgeBand_Mottle.png", build_mottle, mottle_rng)] + builds
    for file_name, builder, builder_rng in builds:
        image = builder(builder_rng)
        if file_name == "EdgeBand_WetRock.png":
            save_comparison(image, "E3_wetrock_wash.png", "wetrock")
        elif file_name == "EdgeBand_SnowSlab.png":
            save_comparison(image, "E1_rim_slab.png", "snowslab")
        path = os.path.join(arguments.out_folder, file_name)
        save_greyscale(image, path)
        print(file_name, "mean", round(float(image.mean()), 4))
        preview_folder = os.path.join(os.path.dirname(os.path.abspath(__file__)), "previews")
        os.makedirs(preview_folder, exist_ok=True)
        tiled = numpy.tile(image, (2, 2))
        save_greyscale(tiled, os.path.join(preview_folder, file_name.replace(".png", "_2x2.png")))


if __name__ == "__main__":
    main()
