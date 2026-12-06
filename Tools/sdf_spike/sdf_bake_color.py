"""Bake a full-colour flat-art sheet (eyes, mouths) into a colour-code SDF sheet plus a per-slice palette.

Each cell is split into ink (black) and up to seven flat colours. Every colour gets a 3-bit code
(ink is code 0); R, G, B each hold the SDF of one bit of that code and A holds the silhouette.
Codes are chosen per cell so that colours which touch differ in as few bits as possible.
The palette PNG is 8 px wide (column = code, column 0 = ink) and one row per slice, slice 0 on the
BOTTOM row (Unity texel y = 0).

usage: sdf_bake_color.py <hi_res_sheet.png> <grid> <target_cell> <out_sdf.png> <out_palette.png>
"""
import sys, itertools, numpy as np, cv2
from PIL import Image
import sdf_bake

Image.MAX_IMAGE_PIXELS = None
INK_MAX_CHANNEL = 0.04
MIN_ZONE_SHARE = 0.004
MIN_COLOUR_DISTANCE = 0.14
MAX_COLOURS = 7
PURE_TOLERANCE = 0.03          # a pixel this close to a palette colour is flat fill, anything else is an anti-aliased edge
EDGE_SEARCH_RADIUS = 2         # edge pixels may only take a colour that is flat fill this close by
BIT_COUNT = np.array([bin(code).count('1') for code in range(8)])


def pick_palette(cell):
    opaque = cell[..., 3] > 0.5
    rgb = cell[..., :3]
    coloured = opaque & (rgb.max(axis=2) >= INK_MAX_CHANNEL)
    if coloured.sum() == 0:
        return np.zeros((0, 3), np.float32), opaque
    keys = np.round(rgb[coloured] * 255).astype(np.int64)
    packed = keys[:, 0] * 65536 + keys[:, 1] * 256 + keys[:, 2]
    values, counts = np.unique(packed, return_counts=True)
    chosen = []
    for index in np.argsort(-counts):
        if counts[index] < MIN_ZONE_SHARE * opaque.sum() or len(chosen) == MAX_COLOURS:
            break
        colour = np.array([values[index] // 65536, (values[index] // 256) % 256, values[index] % 256], np.float32) / 255
        if all(np.abs(colour - other).max() > MIN_COLOUR_DISTANCE for other in chosen):
            chosen.append(colour)
    return np.array(chosen, np.float32).reshape(-1, 3), opaque


def label_pixels(cell, palette):
    """0 = ink, 1..n = palette colour. Anti-aliased edge pixels take the closest colour that is flat fill nearby,
    so a white-to-black edge never turns into a hairline of some unrelated mid-tone colour."""
    rgb = cell[..., :3]
    candidates = np.concatenate([np.zeros((1, 3), np.float32), palette], axis=0)
    distance = np.abs(rgb[..., None, :] - candidates[None, None, :, :]).sum(axis=3)
    nearest = distance.argmin(axis=2)
    pure = distance.min(axis=2) < PURE_TOLERANCE
    kernel = np.ones((2 * EDGE_SEARCH_RADIUS + 1, 2 * EDGE_SEARCH_RADIUS + 1), np.uint8)
    nearby = np.stack([cv2.dilate((pure & (nearest == index)).astype(np.uint8), kernel) > 0
                       for index in range(len(candidates))], axis=2)
    restricted = np.where(nearby, distance, np.inf)
    edge_choice = restricted.argmin(axis=2)
    has_neighbour = nearby.any(axis=2)
    return np.where(pure | ~has_neighbour, nearest, edge_choice)


def assign_codes(labels, opaque, colour_count):
    """Pick a 3-bit code per colour so that touching colours differ in one bit wherever possible."""
    touching = np.zeros((colour_count + 1, colour_count + 1), np.int64)
    for first, second, both in ((labels[:, :-1], labels[:, 1:], opaque[:, :-1] & opaque[:, 1:]),
                                (labels[:-1, :], labels[1:, :], opaque[:-1, :] & opaque[1:, :])):
        differs = both & (first != second)
        np.add.at(touching, (first[differs], second[differs]), 1)
    touching = touching + touching.T
    best_codes, best_cost = None, None
    for codes in itertools.permutations(range(1, 8), colour_count):
        full = np.array((0,) + codes)
        extra_bits = BIT_COUNT[full[:, None] ^ full[None, :]] - 1
        cost = int((touching * np.maximum(extra_bits, 0)).sum())
        if best_cost is None or cost < best_cost:
            best_codes, best_cost = full, cost
    return best_codes


def split_zones(cell):
    palette, opaque = pick_palette(cell)
    labels = label_pixels(cell, palette)
    codes = assign_codes(labels, opaque, len(palette))
    code_map = codes[labels]
    masks = np.zeros(cell.shape[:2] + (4,), np.float32)
    for bit in range(3):
        masks[..., bit] = opaque & (((code_map >> bit) & 1) == 1)
    masks[..., 3] = opaque
    row = np.zeros((8, 3), np.float32)
    for index in range(len(palette)):
        row[codes[index + 1]] = palette[index]
    return masks, row


def bake(sheet, grid, target):
    cell_size = sheet.shape[0] // grid
    sdf_bake.SUPERSAMPLE = 1
    out = np.zeros((grid * target, grid * target, 4), np.float32)
    palette = np.zeros((grid * grid, 8, 3), np.float32)
    for row in range(grid):
        for column in range(grid):
            cell = sheet[row * cell_size:(row + 1) * cell_size, column * cell_size:(column + 1) * cell_size]
            masks, palette[row * grid + column] = split_zones(cell)
            for channel in range(4):
                out[row * target:(row + 1) * target, column * target:(column + 1) * target, channel] = sdf_bake.bake_channel(
                    np.ascontiguousarray(masks[..., channel]), target)
    return out, palette


if __name__ == '__main__':
    source, grid, target, out_sdf, out_palette = sys.argv[1], int(sys.argv[2]), int(sys.argv[3]), sys.argv[4], sys.argv[5]
    sheet = np.asarray(Image.open(source).convert('RGBA')).astype(np.float32) / 255.0
    field, palette = bake(sheet, grid, target)
    Image.fromarray(np.round(field * 255).astype(np.uint8), 'RGBA').save(out_sdf)
    rows = np.concatenate([palette, np.ones(palette.shape[:2] + (1,), np.float32)], axis=2)[::-1]
    Image.fromarray(np.round(rows * 255).astype(np.uint8), 'RGBA').save(out_palette)
    print(out_sdf, field.shape, out_palette, rows.shape)
