"""Cliff look target: an offline paint-over of the recipe the Edges1-3 references use.

Not game output. It exists so the owner can approve the recipe (faceted outline, tall dark face,
overhang + foot tufts, cast shadow, cloud dapple) before any Unity wave is spent on it.

Usage: python Tools/terrain_edge_mock/cliff_look_target.py <out.png> [seed]
"""
import sys
import numpy as np
import cv2

CANVAS_W, CANVAS_H = 1600, 900
INK = (28, 24, 26)
LOWER_GRASS = (80, 90, 64)
TOP_GRASS = (120, 124, 80)
FOREST_FLOOR = (62, 74, 58)
STONE_TOP = (142, 136, 122)
ROCK_FACE = (88, 78, 72)
DIRT = (128, 104, 74)
SHADOW_TINT = np.array([0.58, 0.62, 0.78], np.float32)
LIGHT_PLAN_OFFSET = np.array([0.62, 0.26], np.float32)  # shadow drift per pixel of height


def value_noise(scale, seed, octaves=3):
    generator = np.random.default_rng(seed)
    total = np.zeros((CANVAS_H, CANVAS_W), np.float32)
    weight_sum, weight = 0.0, 1.0
    for octave in range(octaves):
        cell = max(2, int(scale / (2 ** octave)))
        grid = generator.random((CANVAS_H // cell + 3, CANVAS_W // cell + 3)).astype(np.float32)
        total += weight * cv2.resize(grid, (CANVAS_W, CANVAS_H), interpolation=cv2.INTER_CUBIC)
        weight_sum += weight
        weight *= 0.5
    return total / weight_sum


def shade(colour, factor):
    return tuple(int(max(0, min(255, channel * factor))) for channel in colour)


def ground_texture(base, seed, stroke_count=900, slab_cracks=0):
    """Posterised 3-tone fill + small brush strokes: quiet, large shapes, no busy pattern."""
    generator = np.random.default_rng(seed)
    noise = value_noise(150, seed)
    tone_index = np.digitize(noise, np.quantile(noise, [0.38, 0.72]))
    tones = np.array([0.90, 1.0, 1.09], np.float32)[tone_index]
    texture = np.clip(np.array(base, np.float32)[None, None, :] * tones[..., None], 0, 255).astype(np.uint8)
    for _ in range(stroke_count):
        x, y = generator.uniform(0, CANVAS_W), generator.uniform(0, CANVAS_H)
        factor = 0.80 if generator.random() < 0.6 else 1.16
        for blade in range(generator.integers(2, 4)):
            tip = (x + generator.uniform(-4, 4), y - generator.uniform(4, 9))
            cv2.line(texture, (int(x + blade * 2), int(y)), (int(tip[0]), int(tip[1])), shade(base, factor), 1, cv2.LINE_AA)
    for _ in range(slab_cracks):
        point = np.array([generator.uniform(0, CANVAS_W), generator.uniform(0, CANVAS_H)])
        heading = generator.uniform(0, np.pi)
        path = [point.copy()]
        for _ in range(generator.integers(3, 7)):
            heading += generator.uniform(-0.7, 0.7)
            point = point + np.array([np.cos(heading), np.sin(heading) * 0.6]) * generator.uniform(25, 60)
            path.append(point.copy())
        cv2.polylines(texture, [np.int32(path)], False, shade(base, 0.82), 1, cv2.LINE_AA)
    return texture


def polygon_mask(points):
    mask = np.zeros((CANVAS_H, CANVAS_W), np.uint8)
    cv2.fillPoly(mask, [np.int32(np.round(points))], 255, cv2.LINE_AA)
    return mask.astype(np.float32) / 255.0


def paint(image, mask, source):
    source_array = source if isinstance(source, np.ndarray) else np.full_like(image, source)
    image[:] = (image * (1 - mask[..., None]) + source_array * mask[..., None]).astype(np.uint8)


def multiply(image, mask, tint):
    factor = 1 - mask[..., None] * (1 - np.asarray(tint, np.float32)[None, None, :])
    image[:] = np.clip(image * factor, 0, 255).astype(np.uint8)


def faceted_outline(centre_x, centre_y, radius_x, radius_y, vertex_count, seed, jitter=0.26):
    """Straight runs and hard corners, like the references; never a smooth spline."""
    generator = np.random.default_rng(seed)
    angles = (np.arange(vertex_count) + generator.uniform(-0.38, 0.38, vertex_count)) * 2 * np.pi / vertex_count
    radii = 1 + generator.uniform(-jitter, jitter, vertex_count)
    coarse = np.stack([centre_x + radius_x * radii * np.cos(angles), centre_y + radius_y * radii * np.sin(angles)], 1)
    centre = np.array([centre_x, centre_y])
    detailed = []
    for index in range(vertex_count):
        start, end = coarse[index], coarse[(index + 1) % vertex_count]
        detailed.append(start)
        pieces = generator.integers(1, 4)
        for piece in range(1, pieces):
            point = start + (end - start) * (piece / pieces + generator.uniform(-0.08, 0.08))
            inward = (centre - point) / np.linalg.norm(centre - point)
            if generator.random() < 0.35:
                # A notch: a short step in, a run, a step back out.
                along = (end - start) / np.linalg.norm(end - start) * generator.uniform(14, 30)
                depth = inward * generator.uniform(16, 34)
                detailed += [point, point + depth, point + depth + along]
            else:
                detailed.append(point + inward * generator.uniform(-12, 12))
    return np.array(detailed)


def tufts(image, start, end, direction, colours, seed, spacing=7, shortest=5, longest=16, chance=0.78):
    generator = np.random.default_rng(seed)
    count = max(1, int(np.linalg.norm(end - start) / spacing))
    for index in range(count + 1):
        if generator.random() > chance:
            continue
        if index % 5 == 0:
            chance = generator.choice([0.15, 0.6, 0.95])
        anchor = start + (end - start) * (index / count) + generator.uniform(-2, 2, 2)
        if generator.random() < 0.5:
            cv2.ellipse(image, (int(anchor[0]), int(anchor[1] + direction * 2)), (int(generator.uniform(5, 10)), int(generator.uniform(3, 6))), 0, 0, 360, colours[generator.integers(len(colours))], -1, cv2.LINE_AA)
        for _ in range(generator.integers(2, 5)):
            length = generator.uniform(shortest, longest)
            base = anchor + np.array([generator.uniform(-4, 4), 0])
            triangle = np.array([base + [-2.6, 0], base + [2.6, 0], base + [generator.uniform(-0.6, 0.6) * length, direction * length]])
            fixed_point = np.int32(np.round(triangle * 16))
            cv2.fillPoly(image, [fixed_point], colours[generator.integers(len(colours))], cv2.LINE_AA, shift=4)
            if generator.random() < 0.3:
                cv2.polylines(image, [fixed_point], False, INK, 1, cv2.LINE_AA, shift=4)


def crack(image, top, length, generator, thickness=1):
    point = np.array(top, np.float32)
    path = [point.copy()]
    travelled = 0.0
    while travelled < length:
        step = generator.uniform(10, 26)
        point = point + np.array([generator.uniform(-4, 4), step])
        travelled += step
        path.append(point.copy())
        if generator.random() < 0.18 and travelled < length * 0.7:
            branch_end = point + np.array([generator.choice([-1, 1]) * generator.uniform(6, 14), generator.uniform(14, 30)])
            cv2.line(image, tuple(np.int32(point)), tuple(np.int32(branch_end)), INK, 1, cv2.LINE_AA)
    cv2.polylines(image, [np.int32(path)], False, INK, thickness, cv2.LINE_AA)


def draw_plateau(image, outline, base_lift, height, top_texture, lower_colours, top_colours, seed, shadow_clip=None, ramp=False):
    generator = np.random.default_rng(seed)
    lift = np.array([0, base_lift], np.float32)
    rise = np.array([0, height], np.float32)
    centroid = outline.mean(0)
    foot = outline - lift
    rim = foot - rise

    shadow = np.zeros((CANVAS_H, CANVAS_W), np.float32)
    for step in np.linspace(0, 1, 16):
        shadow = np.maximum(shadow, polygon_mask(foot + LIGHT_PLAN_OFFSET * height * step))
    shadow = cv2.GaussianBlur(shadow, (0, 0), 1.6)
    multiply(image, shadow if shadow_clip is None else shadow * shadow_clip, SHADOW_TINT)

    front_edges = []
    for index in range(len(outline)):
        start, end = outline[index], outline[(index + 1) % len(outline)]
        normal = np.array([end[1] - start[1], -(end[0] - start[0])])
        normal = normal / (np.linalg.norm(normal) + 1e-6)
        if np.dot(normal, (start + end) / 2 - centroid) < 0:
            normal = -normal
        if normal[1] > 0.04:
            front_edges.append((index, normal))
    front_edges.sort(key=lambda entry: (outline[entry[0]][1] + outline[(entry[0] + 1) % len(outline)][1]))

    contact = np.zeros((CANVAS_H, CANVAS_W), np.uint8)
    for index, _ in front_edges:
        cv2.line(contact, tuple(np.int32(foot[index])), tuple(np.int32(foot[(index + 1) % len(outline)])), 255, 30)
    multiply(image, cv2.GaussianBlur(contact.astype(np.float32) / 255, (0, 0), 11) * 0.75, (0.5, 0.5, 0.56))

    face_mask = np.zeros((CANVAS_H, CANVAS_W), np.float32)
    for index, normal in front_edges:
        following = (index + 1) % len(outline)
        quad = np.array([rim[index], rim[following], foot[following], foot[index]])
        facet_tone = 1.16 if normal[0] < -0.3 else (0.84 if normal[0] > 0.3 else 1.0)
        mask = polygon_mask(quad)
        paint(image, mask, shade(ROCK_FACE, facet_tone))
        face_mask = np.maximum(face_mask, mask)

    foot_dark = np.zeros((CANVAS_H, CANVAS_W), np.uint8)
    lip_light = np.zeros((CANVAS_H, CANVAS_W), np.uint8)
    for index, _ in front_edges:
        following = (index + 1) % len(outline)
        cv2.line(foot_dark, tuple(np.int32(foot[index])), tuple(np.int32(foot[following])), 255, int(height * 0.7))
        chip_count = max(2, int(np.linalg.norm(rim[following] - rim[index]) / 14))
        for chip in range(chip_count):
            centre = rim[index] + (rim[following] - rim[index]) * ((chip + generator.uniform(0.1, 0.9)) / chip_count)
            cv2.ellipse(lip_light, (int(centre[0]), int(centre[1] + 3)), (int(generator.uniform(8, 18)), int(generator.uniform(4, 13))), 0, 0, 360, 255, -1, cv2.LINE_AA)
    multiply(image, cv2.GaussianBlur(foot_dark.astype(np.float32) / 255, (0, 0), height * 0.22) * face_mask * 0.8, (0.62, 0.62, 0.70))
    paint(image, (lip_light.astype(np.float32) / 255) * face_mask * 0.85, shade(ROCK_FACE, 1.45))

    for index, _ in front_edges:
        following = (index + 1) % len(outline)
        edge_length = np.linalg.norm(rim[following] - rim[index])
        for _ in range(max(1, int(edge_length / 24))):
            along = generator.uniform(0.03, 0.97)
            crack(image, rim[index] + (rim[following] - rim[index]) * along + [0, generator.uniform(2, 10)], height * generator.uniform(0.25, 0.92), generator)
        cv2.line(image, tuple(np.int32(rim[index])), tuple(np.int32(foot[index])), INK, 2, cv2.LINE_AA)
        cv2.line(image, tuple(np.int32(rim[following])), tuple(np.int32(foot[following])), INK, 2, cv2.LINE_AA)

    if ramp:
        index = max(front_edges, key=lambda entry: entry[1][1] * np.linalg.norm(outline[(entry[0] + 1) % len(outline)] - outline[entry[0]]))[0]
        following = (index + 1) % len(outline)
        middle_top = (rim[index] + rim[following]) / 2
        middle_foot = (foot[index] + foot[following]) / 2
        run = height * 1.25
        ramp_quad = np.array([middle_top + [-48, -14], middle_top + [48, -14], middle_foot + [72, run], middle_foot + [-72, run]])
        ramp_mask = cv2.GaussianBlur(polygon_mask(ramp_quad), (0, 0), 1.2)
        ramp_texture = ground_texture(DIRT, seed + 5, stroke_count=500)
        gradient = np.clip(1.12 - 0.3 * (np.arange(CANVAS_H, dtype=np.float32) - middle_top[1]) / (height + run), 0.8, 1.15)
        paint(image, ramp_mask, np.clip(ramp_texture * gradient[:, None, None], 0, 255).astype(np.uint8))
        for side in (0, 1):
            upper, lower = ramp_quad[side], ramp_quad[3 - side]
            cv2.line(image, tuple(np.int32(upper)), tuple(np.int32(lower)), INK, 2, cv2.LINE_AA)
            tufts(image, upper, lower, -1, lower_colours, seed + 40 + side, spacing=6, longest=14)
        worn = np.zeros((CANVAS_H, CANVAS_W), np.uint8)
        for blob in range(9):
            centre = middle_foot + [generator.uniform(-50, 50), run + generator.uniform(-10, 70)]
            cv2.ellipse(worn, (int(centre[0]), int(centre[1])), (int(generator.uniform(30, 70)), int(generator.uniform(12, 26))), 0, 0, 360, 255, -1, cv2.LINE_AA)
        paint(image, worn.astype(np.float32) / 255 * (1 - ramp_mask), ramp_texture)

    top_mask = polygon_mask(rim)
    paint(image, top_mask, top_texture)
    cv2.polylines(image, [np.int32(rim)], True, tuple(int(channel) for channel in top_texture[5, 5] * 0.62), 1, cv2.LINE_AA)
    for index, _ in front_edges:
        following = (index + 1) % len(outline)
        cv2.line(image, tuple(np.int32(rim[index])), tuple(np.int32(rim[following])), INK, 2, cv2.LINE_AA)
        tufts(image, rim[index], rim[following], 1, top_colours, seed + 100 + index)
        tufts(image, foot[index], foot[following] , -1, lower_colours, seed + 200 + index, longest=20)
    return top_mask


def pine(image, x, y, size, seed):
    generator = np.random.default_rng(seed)
    blob = np.zeros((CANVAS_H, CANVAS_W), np.uint8)
    cv2.ellipse(blob, (int(x + size * 0.25), int(y + 2)), (int(size * 0.5), int(size * 0.16)), 0, 0, 360, 255, -1, cv2.LINE_AA)
    multiply(image, blob.astype(np.float32) / 255, SHADOW_TINT)
    cv2.rectangle(image, (int(x - size * 0.05), int(y - size * 0.3)), (int(x + size * 0.05), int(y)), (70, 52, 40), -1)
    tier_count = 3
    for tier in range(tier_count):
        fraction = tier / (tier_count - 1)
        half_width = size * (0.40 - 0.22 * fraction)
        bottom = y - size * (0.22 + 0.26 * fraction)
        top = bottom - size * 0.5
        zigzag = [[x - half_width, bottom]]
        teeth = 3
        for tooth in range(1, teeth * 2):
            zigzag.append([x - half_width + 2 * half_width * tooth / (teeth * 2), bottom + (size * 0.07 if tooth % 2 else 0) + generator.uniform(-2, 2)])
        zigzag += [[x + half_width, bottom], [x, top]]
        points = np.int32(zigzag)
        cv2.fillPoly(image, [points], shade((58, 86, 60), 0.85 + 0.35 * fraction), cv2.LINE_AA)
        cv2.polylines(image, [points], True, INK, 2, cv2.LINE_AA)


def render(out_path, seed):
    lower_colours = [shade(LOWER_GRASS, 0.82), shade(LOWER_GRASS, 1.0), shade(LOWER_GRASS, 1.18)]
    top_colours = [shade(TOP_GRASS, 0.78), shade(TOP_GRASS, 0.95), shade(TOP_GRASS, 1.12)]
    image = ground_texture(LOWER_GRASS, seed)

    ledge = np.array([[0, 470], [90, 500], [190, 560], [270, 640], [320, 730], [330, 820], [300, 900]], np.float32)
    ledge = cv2.approxPolyDP(np.float32(cv2.resize(ledge, (2, 40), interpolation=cv2.INTER_LINEAR)), 6.0, False)[:, 0, :]
    upper_region = np.concatenate([ledge, [[0, 900]]])
    paint(image, polygon_mask(upper_region), ground_texture(FOREST_FLOOR, seed + 1))
    ledge_drop = np.array([5, 17], np.float32)
    band = np.concatenate([ledge, (ledge + ledge_drop)[::-1]])
    multiply(image, cv2.GaussianBlur(polygon_mask(band + [4, 14]), (0, 0), 7) * 0.6, (0.55, 0.55, 0.6))
    paint(image, polygon_mask(band), shade(DIRT, 0.62))
    cv2.polylines(image, [np.int32(ledge)], False, INK, 2, cv2.LINE_AA)
    generator = np.random.default_rng(seed + 2)
    for index in range(len(ledge) - 1):
        for _ in range(int(np.linalg.norm(ledge[index + 1] - ledge[index]) / 9)):
            start = ledge[index] + (ledge[index + 1] - ledge[index]) * generator.random() + [0, 3]
            cv2.line(image, tuple(np.int32(start)), tuple(np.int32(start + ledge_drop * generator.uniform(0.3, 0.8))), INK, 1, cv2.LINE_AA)
        tufts(image, ledge[index], ledge[index + 1], 1, [shade(FOREST_FLOOR, 0.9), shade(FOREST_FLOOR, 1.15)], seed + 300 + index, longest=11)

    big = faceted_outline(930, 500, 440, 185, 9, seed + 3)
    big_top = draw_plateau(image, big, 0, 150, ground_texture(TOP_GRASS, seed + 4), lower_colours, top_colours, seed + 10, ramp=True)
    small = faceted_outline(1010, 455, 200, 80, 6, seed + 6, jitter=0.2)
    stone_colours = [shade(STONE_TOP, 0.8), shade(TOP_GRASS, 0.9), shade(STONE_TOP, 1.05)]
    draw_plateau(image, small, 150, 85, ground_texture(STONE_TOP, seed + 7, stroke_count=120, slab_cracks=160), top_colours, stone_colours, seed + 20, shadow_clip=big_top)

    trees = [(170, 380, 120), (90, 640, 150), (520, 300, 110), (1420, 300, 115), (700, 300, 105), (640, 800, 150), (1380, 800, 160), (1500, 640, 130), (460, 610, 120)]
    for index, (x, y, size) in enumerate(sorted(trees, key=lambda tree: tree[1])):
        pine(image, x, y, size, seed + 400 + index)

    clouds = value_noise(300, seed + 50, octaves=2)
    low, high = np.quantile(clouds, [0.52, 0.64])
    multiply(image, cv2.GaussianBlur(np.clip((clouds - low) / (high - low), 0, 1), (0, 0), 22) * 0.75, (0.72, 0.76, 0.9))
    ys, xs = np.mgrid[0:CANVAS_H, 0:CANVAS_W].astype(np.float32)
    vignette = np.clip(((xs / CANVAS_W - 0.5) ** 2 + (ys / CANVAS_H - 0.5) ** 2) * 1.5, 0, 1)
    multiply(image, vignette, (0.45, 0.45, 0.55))
    image = np.clip(image.astype(np.float32) * np.array([1.03, 1.0, 0.93]) + np.random.default_rng(seed).normal(0, 2.0, image.shape), 0, 255).astype(np.uint8)
    cv2.imwrite(out_path, cv2.cvtColor(image, cv2.COLOR_RGB2BGR))


if __name__ == "__main__":
    render(sys.argv[1], int(sys.argv[2]) if len(sys.argv) > 2 else 7)
