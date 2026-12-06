"""Bake a per-channel SDF sheet from a shipped packed mask sheet (the artist's existing PNG export).
usage: sdf_bake.py <in.png> <grid> <target_cell> <out.png>"""
import sys, numpy as np, cv2
from PIL import Image

SPREAD_TEXELS = 4.0
SUPERSAMPLE = 4  # recover the sub-pixel edge from the anti-aliased source before thresholding


def signed_distance(inside):
    d_in = cv2.distanceTransform(inside, cv2.DIST_L2, cv2.DIST_MASK_PRECISE)
    d_out = cv2.distanceTransform(1 - inside, cv2.DIST_L2, cv2.DIST_MASK_PRECISE)
    return np.where(inside > 0, d_in - 0.5, -(d_out - 0.5))


def bake_channel(mask, target):
    source = mask.shape[0]
    hi = source * SUPERSAMPLE
    while hi % target or (hi // target) % 2:
        hi += source
    up = cv2.resize(mask, (hi, hi), interpolation=cv2.INTER_CUBIC)
    inside = (up > 0.5).astype(np.uint8)
    if inside.max() == 0:
        return np.zeros((target, target), np.float32)
    if inside.min() == 1:
        return np.ones((target, target), np.float32)
    dist = signed_distance(inside) * (target / hi)
    step = hi // target
    half = step // 2
    centre = (dist[half - 1::step, half - 1::step] + dist[half::step, half - 1::step]
              + dist[half - 1::step, half::step] + dist[half::step, half::step]) / 4
    return np.clip(0.5 + centre / (2 * SPREAD_TEXELS), 0, 1).astype(np.float32)


def bake_sheet(sheet, grid, target):
    cell = sheet.shape[0] // grid
    out = np.zeros((grid * target, grid * target, 4), np.float32)
    for r in range(grid):
        for c in range(grid):
            for ch in range(4):
                out[r * target:(r + 1) * target, c * target:(c + 1) * target, ch] = bake_channel(
                    np.ascontiguousarray(sheet[r * cell:(r + 1) * cell, c * cell:(c + 1) * cell, ch]), target)
    return out


if __name__ == '__main__':
    src, grid, target, dst = sys.argv[1], int(sys.argv[2]), int(sys.argv[3]), sys.argv[4]
    sheet = np.asarray(Image.open(src).convert('RGBA')).astype(np.float32) / 255.0
    baked = bake_sheet(sheet, grid, target)
    Image.fromarray(np.round(baked * 255).astype(np.uint8), 'RGBA').save(dst)
    print(dst, baked.shape)
