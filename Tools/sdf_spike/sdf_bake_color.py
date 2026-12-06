"""Bake a full-colour flat-art sheet (eyes, mouths) into a zone SDF sheet plus a per-slice palette.

Each cell is split into ink (black) and up to three flat colours. R, G, B hold cumulative zone
SDFs (R = any colour, G = second-or-third colour, B = third colour), A holds the silhouette.
The palette PNG is 3 px wide and one row per slice, slice 0 on the BOTTOM row (Unity texel y = 0).

usage: sdf_bake_color.py <hi_res_sheet.png> <grid> <target_cell> <out_sdf.png> <out_palette.png>
"""
import sys, numpy as np
from PIL import Image
import sdf_bake

Image.MAX_IMAGE_PIXELS = None
INK_MAX_CHANNEL = 0.04
MIN_ZONE_SHARE = 0.004
MIN_COLOUR_DISTANCE = 0.14


def pick_palette(cell):
    opaque = cell[..., 3] > 0.5
    rgb = cell[..., :3]
    coloured = opaque & (rgb.max(axis=2) >= INK_MAX_CHANNEL)
    if coloured.sum() == 0:
        return np.zeros((0, 3), np.float32), opaque
    pixels = rgb[coloured]
    keys = np.round(pixels * 255).astype(np.int64)
    packed = keys[:, 0] * 65536 + keys[:, 1] * 256 + keys[:, 2]
    values, counts = np.unique(packed, return_counts=True)
    order = np.argsort(-counts)
    chosen = []
    for index in order:
        if counts[index] < MIN_ZONE_SHARE * opaque.sum() or len(chosen) == 3:
            break
        colour = np.array([values[index] // 65536, (values[index] // 256) % 256, values[index] % 256], np.float32) / 255
        if all(np.abs(colour - other).max() > MIN_COLOUR_DISTANCE for other in chosen):
            chosen.append(colour)
    return np.array(chosen, np.float32).reshape(-1, 3), opaque


def split_zones(cell):
    palette, opaque = pick_palette(cell)
    rgb = cell[..., :3]
    candidates = np.concatenate([np.zeros((1, 3), np.float32), palette], axis=0)  # index 0 = ink
    distance = np.abs(rgb[..., None, :] - candidates[None, None, :, :]).sum(axis=3)
    nearest = distance.argmin(axis=2)
    zones = [(opaque & (nearest == index + 1)) for index in range(len(palette))]
    area_order = np.argsort([-zone.sum() for zone in zones])
    zones = [zones[index] for index in area_order]
    palette = palette[area_order]
    masks = np.zeros(cell.shape[:2] + (4,), np.float32)
    for channel in range(3):
        union = np.zeros(cell.shape[:2], bool)
        for zone in zones[channel:]:
            union |= zone
        masks[..., channel] = union
    masks[..., 3] = opaque
    padded = np.zeros((3, 3), np.float32)
    padded[:len(palette)] = palette
    return masks, padded


def bake(sheet, grid, target):
    cell_size = sheet.shape[0] // grid
    sdf_bake.SUPERSAMPLE = 1
    out = np.zeros((grid * target, grid * target, 4), np.float32)
    palette = np.zeros((grid * grid, 3, 3), np.float32)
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
