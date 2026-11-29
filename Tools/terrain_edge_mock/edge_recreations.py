"""Offline recreation attempts of Tasks/References/Edges1-3.png (terrain only: no characters, props, trees, fire).

Outlines are traced from each reference at 2000 x 1125 and colours are medians sampled from it. Everything else
is procedural, so each routine is a candidate rule for the game. The one that matters is `ragged`: every edge in
the references is a clean shape whose boundary is pushed in and out by noise at three sizes, then dressed.

Usage: python Tools/terrain_edge_mock/edge_recreations.py <out_dir>
"""
import sys
import numpy as np
import cv2

W, H = 2000, 1125


def value_noise(scale, seed, octaves=3, stretch=(1.0, 1.0)):
    generator = np.random.default_rng(seed)
    total = np.zeros((H, W), np.float32)
    weight_sum, weight = 0.0, 1.0
    for octave in range(octaves):
        cell_x = max(2, int(scale * stretch[0] / (2 ** octave)))
        cell_y = max(2, int(scale * stretch[1] / (2 ** octave)))
        grid = generator.random((H // cell_y + 3, W // cell_x + 3)).astype(np.float32)
        total += weight * cv2.resize(grid, (W, H), interpolation=cv2.INTER_CUBIC)
        weight_sum += weight
        weight *= 0.5
    return total / weight_sum


def shade(colour, factor):
    return tuple(int(max(0, min(255, channel * factor))) for channel in colour)


def polygon(points):
    mask = np.zeros((H, W), np.uint8)
    cv2.fillPoly(mask, [np.int32(points)], 255)
    return mask > 0


def signed_distance(inside):
    inside_u8 = inside.astype(np.uint8)
    return cv2.distanceTransform(inside_u8, cv2.DIST_L2, 5) - cv2.distanceTransform(1 - inside_u8, cv2.DIST_L2, 5)


def ragged(inside, seed, amplitude, sizes=(70, 22, 8), weights=(1.0, 0.6, 0.4)):
    """THE edge rule: distance to the clean outline plus noise at three sizes, cut at zero. Returns alpha."""
    push = np.zeros((H, W), np.float32)
    for index, (size, weight) in enumerate(zip(sizes, weights)):
        push += weight * (value_noise(size, seed + index, octaves=1) - 0.5)
    return np.clip((signed_distance(inside) + push * 2 * amplitude) / 1.5 + 0.5, 0, 1)


def composite(image, alpha, source):
    source_array = source if isinstance(source, np.ndarray) else np.full_like(image, source)
    image[:] = (image * (1 - alpha[..., None]) + source_array * alpha[..., None]).astype(np.uint8)


def flat(colour, seed, spread=0.07, scale=260):
    """Quiet fill: one colour, large soft value shapes only."""
    tone = 1 + (value_noise(scale, seed) - 0.5) * 2 * spread
    return np.clip(np.array(colour, np.float32)[None, None, :] * tone[..., None], 0, 255).astype(np.uint8)


def blotches(seed, cluster_scale, blob_scale, cut):
    """Clumped dabs with inner rings: a blobby field cut once for the dab and again for its ring."""
    field = 0.55 * value_noise(cluster_scale, seed) + 0.45 * value_noise(blob_scale, seed + 1, octaves=1)
    dab = np.clip((field - cut) / 0.012, 0, 1)
    ring = np.clip(1 - np.abs(field - cut - 0.045) / 0.006, 0, 1) + np.clip(1 - np.abs(field - cut - 0.1) / 0.005, 0, 1)
    return dab, np.clip(ring, 0, 1)


def strokes(image, region, colour, count, seed, shortest=6, longest=16, lean=9, thickness=1):
    generator = np.random.default_rng(seed)
    layer = image.copy()
    for _ in range(count):
        x, y = generator.uniform(0, W), generator.uniform(0, H)
        tip = (int(x + generator.uniform(-lean, lean)), int(y - generator.uniform(shortest, longest)))
        cv2.line(layer, (int(x), int(y)), tip, shade(colour, generator.choice([0.8, 0.9, 1.15])), thickness, cv2.LINE_AA)
    composite(image, region, layer)


def ink_line(image, alpha, colour, seed, thickest=3.0):
    """A drawn line along the boundary of an alpha shape, breaking and swelling like a pen."""
    edge = np.clip(1 - np.abs(signed_distance(alpha > 0.5)) / (0.6 + thickest * value_noise(40, seed, octaves=2)), 0, 1)
    composite(image, edge * np.clip(value_noise(90, seed + 1, octaves=2) * 2.4 - 0.5, 0, 1), colour)


def cracks(image, region, top_of, bottom_of, colour, seed, spacing=(14, 60)):
    generator = np.random.default_rng(seed)
    layer = image.copy()
    x = 8.0
    while x < W:
        top, bottom = top_of(x), bottom_of(x)
        if bottom - top > 30:
            start = top + generator.uniform(0.02, 0.45) * (bottom - top)
            end = start + generator.uniform(0.25, 0.8) * (bottom - start)
            point = np.array([x, start])
            path = [point.copy()]
            while point[1] < end:
                point = point + np.array([generator.uniform(-5, 5), generator.uniform(16, 44)])
                path.append(point.copy())
                if generator.random() < 0.2:
                    branch = point + np.array([generator.choice([-1, 1]) * generator.uniform(8, 20), generator.uniform(20, 50)])
                    cv2.line(layer, tuple(np.int32(point)), tuple(np.int32(branch)), colour, 1, cv2.LINE_AA)
            cv2.polylines(layer, [np.int32(path)], False, colour, int(generator.choice([1, 1, 2])), cv2.LINE_AA)
        x += generator.uniform(*spacing)
    composite(image, region * 0.85, layer)


def finish(image, seed, vignette_strength=0.45):
    ys, xs = np.mgrid[0:H, 0:W].astype(np.float32)
    vignette = np.clip(((xs / W - 0.5) ** 2 + (ys / H - 0.5) ** 2) * 1.1, 0, 1)
    noisy = image * (1 - vignette[..., None] * vignette_strength) + np.random.default_rng(seed).normal(0, 1.5, image.shape)
    return np.clip(noisy, 0, 255).astype(np.uint8)


def edges1(seed=11):
    snow, stone, face_colour, face_light = (238, 226, 228), (130, 134, 154), (35, 40, 59), (50, 57, 80)
    ink, ground, ground_dark, fringe = (22, 25, 40), (66, 85, 102), (52, 68, 84), (128, 134, 156)
    rim = np.array([(0, 298), (300, 300), (310, 296), (750, 296), (762, 300), (860, 345), (960, 405), (1060, 455), (1200, 490),
                    (1330, 512), (1500, 520), (1680, 515), (1800, 535), (2000, 548)], np.float32)
    foot = np.array([(0, 705), (120, 700), (280, 735), (400, 770), (480, 772), (600, 742), (700, 705), (820, 672), (900, 660),
                     (960, 672), (1040, 712), (1120, 765), (1200, 812), (1290, 862), (1400, 902), (1500, 928), (1600, 905),
                     (1700, 872), (1850, 905), (2000, 928)], np.float32)
    top_region = polygon(np.concatenate([[(0, 0)], rim, [(W, 0)]]))
    ground_region = polygon(np.concatenate([[(0, H)], foot, [(W, H)]]))
    top_alpha = top_region.astype(np.float32)
    ground_alpha = ragged(ground_region, seed, 5)
    generator = np.random.default_rng(seed)

    image = flat(face_colour, seed + 1, spread=0.05)
    streaks = value_noise(60, seed + 2, octaves=2, stretch=(1.0, 9.0))
    image[:] = np.clip(image * (0.9 + 0.22 * streaks[..., None]), 0, 255).astype(np.uint8)
    rows = np.arange(H, dtype=np.float32)[:, None]
    below_rim = rows - np.interp(np.arange(W), rim[:, 0], rim[:, 1])[None, :]
    pale_upper = np.clip(1 - below_rim / 140, 0, 1) * np.clip(value_noise(260, seed + 3, octaves=2) * 2.2 - 0.6, 0, 1)
    composite(image, pale_upper * 0.75, face_light)
    face_dab, face_ring = blotches(seed + 4, 200, 34, 0.5)
    composite(image, face_dab * (pale_upper * 0.8 + 0.06), shade(face_light, 1.3))
    composite(image, face_ring * face_dab * (pale_upper * 0.5 + 0.05), face_colour)
    cracks(image, 1 - top_alpha, lambda x: np.interp(x, rim[:, 0], rim[:, 1]), lambda x: np.interp(x, foot[:, 0], foot[:, 1]), ink, seed + 5)

    top = flat(stone, seed + 6, spread=0.1)
    slab = top.copy()
    for _ in range(140):
        point = np.array([generator.uniform(0, W), generator.uniform(0, 560)])
        heading = generator.uniform(-0.5, 0.5) + generator.choice([0, np.pi / 2.4])
        path = [point.copy()]
        for _ in range(generator.integers(2, 6)):
            heading += generator.uniform(-0.6, 0.6)
            point = point + np.array([np.cos(heading), np.sin(heading) * 0.55]) * generator.uniform(40, 110)
            path.append(point.copy())
        cv2.polylines(slab, [np.int32(path)], False, shade(stone, 0.6), 2, cv2.LINE_AA)
    composite(top, np.full((H, W), 0.7, np.float32), slab)
    snow_dab, snow_ring = blotches(seed + 7, 210, 36, 0.47)
    composite(top, snow_dab * 0.95, snow)
    composite(top, snow_ring * snow_dab * 0.5, shade(snow, 0.86))
    lit = np.zeros((H, W), np.uint8)
    for centre_x, centre_y, radius_x, radius_y, strength in [(1450, 400, 320, 105, 255), (1130, 250, 250, 85, 140), (450, 235, 330, 55, 180),
                                                            (230, 150, 250, 45, 130), (1680, 160, 230, 40, 150), (900, 120, 280, 45, 115)]:
        patch = np.zeros((H, W), np.uint8)
        cv2.ellipse(patch, (centre_x, centre_y), (radius_x, radius_y), 0, 0, 360, strength, -1)
        lit = np.maximum(lit, patch)
    light = np.clip(cv2.GaussianBlur(lit.astype(np.float32) / 255, (0, 0), 26) * (0.5 + value_noise(110, seed + 8)), 0, 1)
    shadow = np.array([0.34, 0.37, 0.47], np.float32)[None, None, :]
    top = np.clip(top * (shadow + (1 - shadow) * light[..., None]), 0, 255).astype(np.uint8)
    for side_face in ([(600, 0), (700, 0), (704, 70), (760, 170), (750, 200), (640, 150), (604, 60)], [(1230, 0), (1300, 0), (1300, 100), (1240, 112)],
                      [(1380, 100), (1400, 100), (1405, 200), (1385, 200)], [(1865, 95), (1900, 100), (1905, 330), (1870, 300)]):
        cv2.fillPoly(top, [np.int32(side_face)], face_colour, cv2.LINE_AA)
    composite(image, top_alpha, top)
    ink_line(image, top_alpha, ink, seed + 9, thickest=2.0)

    lower = flat(ground, seed + 10, spread=0.06)
    composite(lower, np.clip(value_noise(420, seed + 11, octaves=2) * 1.6 - 0.45, 0, 1) * 0.7, ground_dark)
    strokes(lower, np.full((H, W), 0.6, np.float32), ground, 2600, seed + 12)
    ground_dab, ground_ring = blotches(seed + 13, 170, 30, 0.52)
    composite(lower, ground_dab * 0.4, (98, 110, 130))
    composite(lower, ground_ring * ground_dab * 0.3, ground_dark)
    composite(image, ground_alpha, lower)
    distance_to_foot = signed_distance(ground_region)
    contact = np.clip(1 - distance_to_foot / 45, 0, 1) * ground_alpha
    composite(image, contact * 0.5, shade(face_colour, 0.9))
    # Fringe: pale dabs and hairs that climb the face, thick in places, absent in others.
    climb = 18 + 60 * np.clip(value_noise(170, seed + 14, octaves=2) * 2.2 - 0.7, 0, 1)
    band = np.clip(1 - np.abs(distance_to_foot + climb * 0.3) / climb, 0, 1)
    fringe_dab, _ = blotches(seed + 15, 120, 22, 0.5)
    composite(image, np.clip(band * 1.6 - 0.5, 0, 1) * fringe_dab * 0.85, fringe)
    strokes(image, np.clip(band * 2, 0, 1) * 0.9, fringe, 9000, seed + 16, shortest=8, longest=24, lean=8)
    return finish(image, seed)


def edges2(seed=21):
    ground, ground_dark, dirt, ink = (56, 56, 43), (31, 36, 35), (60, 50, 41), (18, 18, 16)
    face_colour, lip, cap = (70, 66, 62), (98, 88, 76), (38, 44, 42)
    bank = np.array([(505, 0), (498, 70), (480, 150), (440, 230), (330, 330), (240, 400), (170, 500), (120, 620), (40, 720), (0, 790)], np.float32)
    rim = np.array([(1228, 8), (1236, 120), (1290, 182), (1300, 240), (1400, 242), (1500, 252), (1560, 216), (1700, 236), (1790, 292), (1835, 300)], np.float32)
    base = np.array([(1228, 150), (1262, 300), (1300, 345), (1390, 402), (1500, 468), (1700, 482), (1832, 440)], np.float32)
    generator = np.random.default_rng(seed)

    image = flat(ground, seed, spread=0.12, scale=200)
    composite(image, np.clip(value_noise(330, seed + 1, octaves=2) * 2.4 - 1.0, 0, 1) * 0.8, ground_dark)
    strokes(image, np.full((H, W), 0.55, np.float32), ground, 5200, seed + 2, shortest=5, longest=13)

    # Low dirt bank (left): lower terrace darker, a ragged dirt band on the low side, a broken ink line, hatching.
    low_side = polygon(np.concatenate([bank, [(0, 0)]]))
    composite(image, ragged(low_side, seed + 3, 4) * 0.55, ground_dark)
    distance_to_bank = signed_distance(low_side)
    band_width = 16 + 34 * value_noise(140, seed + 4, octaves=2)
    dirt_band = ragged((distance_to_bank > 0) & (distance_to_bank < band_width), seed + 5, 7, sizes=(40, 14, 6))
    composite(image, dirt_band * 0.85, flat(dirt, seed + 6, spread=0.15, scale=60))
    ink_line(image, low_side.astype(np.float32), ink, seed + 7, thickest=3.5)
    hatch = image.copy()
    for index in range(len(bank) - 1):
        for _ in range(int(np.linalg.norm(bank[index + 1] - bank[index]) / 7)):
            start = bank[index] + (bank[index + 1] - bank[index]) * generator.random()
            cv2.line(hatch, tuple(np.int32(start)), tuple(np.int32(start + [-generator.uniform(6, 20), generator.uniform(-3, 8)])), ink, 1, cv2.LINE_AA)
    composite(image, np.full((H, W), 0.6, np.float32), hatch)

    # Stone outcrop (top right): straight runs and hard corners, a paler chipped lip, cracks, a grass cap that droops over.
    face_region = polygon(np.concatenate([rim, base[::-1]]))
    cap_region = polygon(np.concatenate([rim, [(1835, 0), (1228, 0)]])) | polygon([(1835, 300), (2000, 330), (2000, 0), (1835, 0)])
    contact = np.clip(1 - np.abs(signed_distance(face_region | cap_region)) / 40, 0, 1) * (~(face_region | cap_region))
    composite(image, contact * 0.55, shade(ground_dark, 0.7))
    face = flat(face_colour, seed + 8, spread=0.08, scale=120)
    face[:] = np.clip(face * (0.88 + 0.26 * value_noise(50, seed + 9, octaves=2, stretch=(1.0, 8.0))[..., None]), 0, 255).astype(np.uint8)
    rows = np.arange(H, dtype=np.float32)[:, None]
    below_rim = rows - np.interp(np.arange(W), rim[:, 0], rim[:, 1], left=0, right=300)[None, :]
    chipped = np.clip(1 - below_rim / (16 + 26 * value_noise(34, seed + 10, octaves=2)), 0, 1)
    composite(face, np.clip(chipped * 3, 0, 1) * 0.9, lip)
    composite(face, np.clip((below_rim - 60) / 200, 0, 1) * 0.45, shade(face_colour, 0.6))
    composite(image, face_region.astype(np.float32), face)
    cracks(image, face_region.astype(np.float32), lambda x: np.interp(x, rim[:, 0], rim[:, 1]) + 22, lambda x: np.interp(x, base[:, 0], base[:, 1]), ink, seed + 11, spacing=(22, 70))
    for corner in rim[1:-1]:
        cv2.line(image, tuple(np.int32(corner)), (int(corner[0] + generator.uniform(-6, 6)), int(np.interp(corner[0], base[:, 0], base[:, 1]))), ink, 2, cv2.LINE_AA)
    ink_line(image, face_region.astype(np.float32), ink, seed + 12, thickest=3.0)
    cap_texture = flat(cap, seed + 13, spread=0.12, scale=150)
    strokes(cap_texture, np.full((H, W), 0.5, np.float32), cap, 3000, seed + 14)
    droop = ragged(cv2.dilate(cap_region.astype(np.uint8), np.ones((9, 9), np.uint8)) > 0, seed + 15, 9, sizes=(46, 15, 6))
    composite(image, droop, cap_texture)
    ink_line(image, droop, ink, seed + 16, thickest=2.2)
    foot_band = np.clip(1 - np.abs(signed_distance(face_region | cap_region) + 4) / 12, 0, 1)
    strokes(image, foot_band * 0.9, ground, 5000, seed + 17, shortest=6, longest=15)
    return finish(image, seed, vignette_strength=0.6)


def edges3(seed=31):
    sand, wet, shelf, water, highlight = (126, 129, 126), (84, 89, 94), (98, 102, 106), (31, 44, 55), (86, 95, 104)
    foam, needles, bank, ink = (150, 158, 162), (62, 40, 30), (64, 66, 63), (24, 28, 32)
    sand_outline = [(1000, 0), (900, 130), (760, 170), (700, 250), (640, 330), (600, 430), (600, 500), (800, 492), (1000, 486), (1200, 480),
                    (1400, 470), (1500, 430), (1580, 330), (1600, 270), (1500, 200), (1420, 130), (1400, 0)]
    wet_outline = [(1000, 0), (890, 120), (745, 165), (680, 250), (615, 330), (575, 430), (570, 560), (800, 582), (1000, 572), (1200, 576),
                   (1500, 505), (1700, 462), (2000, 452), (2000, 0)]
    shelf_outline = [(880, 620), (1000, 600), (1500, 560), (1700, 600), (1830, 720), (1840, 860), (1300, 882), (900, 870), (870, 740)]
    left_shelf_outline = [(300, 60), (700, 130), (690, 250), (620, 330), (580, 480), (480, 300), (330, 200)]
    needles_outline = [(1440, 0), (1470, 80), (1560, 180), (1680, 280), (1720, 340), (2000, 340), (2000, 0)]
    generator = np.random.default_rng(seed)

    image = flat(water, seed, spread=0.14, scale=300)
    strokes(image, np.full((H, W), 0.35, np.float32), water, 2400, seed + 1, shortest=10, longest=26, lean=18)
    # Drawn underwater shelves: paler slabs with long ink striations, edges soft because water covers them.
    for index, (outline, strength) in enumerate(((shelf_outline, 0.75), (left_shelf_outline, 0.4))):
        region = polygon(outline)
        alpha = cv2.GaussianBlur(ragged(region, seed + 2 + index, 14), (0, 0), 3) * strength
        slab = flat(shelf, seed + 4 + index, spread=0.1, scale=140)
        slab[:] = np.clip(slab * (0.8 + 0.4 * value_noise(44, seed + 6 + index, octaves=2, stretch=(1.0, 7.0))[..., None]), 0, 255).astype(np.uint8)
        for _ in range(26):
            x = generator.uniform(0, W)
            lean = generator.uniform(-90, 90)
            path = [(x + lean * step / 5 + generator.uniform(-6, 6), 520 + step * 70) for step in range(6)]
            cv2.polylines(slab, [np.int32(path)], False, ink, 2, cv2.LINE_AA)
        composite(image, alpha, slab)
    # Water highlights: pale leaf-shaped flecks, sparse, all leaning the same way.
    flecks = image.copy()
    for _ in range(170):
        x, y = generator.uniform(0, W), generator.uniform(0, H)
        cv2.ellipse(flecks, (int(x), int(y)), (int(generator.uniform(12, 46)), int(generator.uniform(4, 11))), -22 + generator.uniform(-10, 10), 0, 360, highlight, -1, cv2.LINE_AA)
    composite(image, np.clip(value_noise(160, seed + 8) * 3 - 1.1, 0, 1) * 0.8, flecks)

    wet_alpha = ragged(polygon(wet_outline), seed + 9, 10)
    composite(image, wet_alpha * 0.8, flat(wet, seed + 10, spread=0.1))
    waterline = np.clip(1 - np.abs(signed_distance(wet_alpha > 0.5) + 2) / 2.2, 0, 1)
    composite(image, waterline * np.clip(value_noise(70, seed + 11, octaves=2) * 3 - 0.8, 0, 1) * 0.9, foam)

    bank_region = polygon([(1380, 0), (1420, 130), (1500, 200), (1600, 270), (1580, 330), (1500, 430), (1700, 400), (2000, 380), (2000, 0)])
    composite(image, ragged(bank_region, seed + 12, 8), flat(bank, seed + 13, spread=0.12, scale=120))
    needles_region = polygon(needles_outline)
    ledge = ragged(cv2.dilate(needles_region.astype(np.uint8), np.ones((1, 1), np.uint8), anchor=(0, 0)) > 0, seed + 14, 9)
    step_shadow = np.roll(np.roll(ledge, 26, axis=0), -14, axis=1)
    composite(image, np.clip(step_shadow - ledge, 0, 1) * 0.85, shade(bank, 0.5))
    needle_texture = flat(needles, seed + 15, spread=0.18, scale=90)
    strokes(needle_texture, np.full((H, W), 0.7, np.float32), needles, 9000, seed + 16, shortest=5, longest=12, lean=12)
    composite(image, ledge, needle_texture)
    ink_line(image, ledge, ink, seed + 17, thickest=3.0)

    # Sand: the standard edge. Ragged outline, a wet rim just inside it, pebble islands just outside it, an ink line that breaks.
    sand_region = polygon(sand_outline)
    sand_alpha = ragged(sand_region, seed + 18, 13, sizes=(80, 24, 7), weights=(1.0, 0.7, 0.5))
    sand_texture = flat(sand, seed + 19, spread=0.07, scale=220)
    pebbles = sand_texture.copy()
    for _ in range(5200):
        x, y = int(generator.uniform(560, 1640)), int(generator.uniform(0, 560))
        cv2.ellipse(pebbles, (x, y), (int(generator.uniform(2, 6)), int(generator.uniform(1, 4))), generator.uniform(0, 180), 0, 360, shade(sand, generator.choice([0.72, 0.84, 1.12])), -1, cv2.LINE_AA)
    composite(sand_texture, np.clip(value_noise(120, seed + 20) * 2.6 - 0.9, 0, 1), pebbles)
    distance_to_sand = signed_distance(sand_alpha > 0.5)
    islands = np.clip(1 - (-distance_to_sand) / 34, 0, 1) * (distance_to_sand < 0)
    island_dab, _ = blotches(seed + 21, 60, 11, 0.56)
    composite(image, islands * island_dab * 0.9, pebbles)
    composite(image, sand_alpha, sand_texture)
    inner_rim = np.clip(1 - distance_to_sand / (10 + 22 * value_noise(60, seed + 22, octaves=2)), 0, 1) * sand_alpha
    composite(image, inner_rim * 0.45, shade(wet, 1.1))
    ink_line(image, sand_alpha, ink, seed + 23, thickest=2.6)
    light = np.zeros((H, W), np.uint8)
    cv2.ellipse(light, (1100, 300), (520, 300), 0, 0, 360, 255, -1)
    glow = cv2.GaussianBlur(light.astype(np.float32) / 255, (0, 0), 120)
    image[:] = np.clip(image * (0.78 + 0.3 * glow[..., None]), 0, 255).astype(np.uint8)
    return finish(image, seed, vignette_strength=0.55)


if __name__ == "__main__":
    out_dir = sys.argv[1]
    for name, scene in (("edges1", edges1), ("edges2", edges2), ("edges3", edges3)):
        cv2.imwrite("%s/%s_recreation.png" % (out_dir, name), cv2.cvtColor(scene(), cv2.COLOR_RGB2BGR))
        print(name, "written")
