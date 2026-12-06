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
    sampled = np.clip(0.5 + centre / (2 * SPREAD_TEXELS), 0, 1).astype(np.float32)
    return fit_to_bilinear_reconstruction(dist.astype(np.float32), sampled, step)


FIT_BAND_TEXELS = 2.0
FIT_FALLOFF_TEXELS = 1.0
FIT_ITERATIONS = 20
FIT_PULL_TOWARDS_SAMPLED = 0.002


def fit_to_bilinear_reconstruction(dist_texels, sampled, step):
    """A field sampled at texel centres rounds corners once the GPU reads it back bilinearly. Nudge the
    texels beside an edge until the bilinear read-back matches the full-resolution field there.
    Mirrors SignedDistanceFieldMath.FitFieldToBilinearReconstruction in the Texture Packer."""
    target = sampled.shape[0]
    ys, xs = np.nonzero(np.abs(dist_texels) < FIT_BAND_TEXELS)
    if len(ys) == 0:
        return sampled
    d = dist_texels[ys, xs]
    wanted = np.clip(0.5 + d / (2 * SPREAD_TEXELS), 0, 1)
    importance = np.exp(-(d / FIT_FALLOFF_TEXELS) ** 2)

    def taps(p):
        pos = (p + 0.5) / step - 0.5
        low = np.floor(pos).astype(int)
        return np.clip(low, 0, target - 1), np.clip(low + 1, 0, target - 1), (pos - low).astype(np.float32)

    ya, yb, fy = taps(ys)
    xa, xb, fx = taps(xs)
    index = [ya * target + xa, ya * target + xb, yb * target + xa, yb * target + xb]
    weight = [(1 - fy) * (1 - fx), (1 - fy) * fx, fy * (1 - fx), fy * fx]
    count = target * target
    per_texel = sum(np.bincount(i, importance * w, count) for i, w in zip(index, weight))
    active = per_texel > 0
    start = sampled.ravel().astype(np.float64)
    field = start.copy()
    for _ in range(FIT_ITERATIONS):
        error = importance * (wanted - sum(w * field[i] for i, w in zip(index, weight)))
        correction = sum(np.bincount(i, error * w, count) for i, w in zip(index, weight))
        field = np.where(active, field + correction / (per_texel + 0.001) - FIT_PULL_TOWARDS_SAMPLED * (field - start), field)
    return np.clip(field, 0, 1).reshape(target, target).astype(np.float32)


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
