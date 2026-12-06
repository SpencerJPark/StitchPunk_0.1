"""Offline simulation: packed mask sheet -> per-channel SDF at low res -> GPU-style reconstruction.
Compares against a box-filtered high-res rasterisation of the SVG (ground truth) at each on-screen size."""
import sys, numpy as np, cv2
from PIL import Image
Image.MAX_IMAGE_PIXELS = None

SPREAD_TEXELS = 4.0  # distance range encoded either side of the edge, in low-res texels


def load_cells(path, grid):
    sheet = np.asarray(Image.open(path).convert('RGBA')).astype(np.float32) / 255.0
    cell = sheet.shape[0] // grid
    return [[sheet[r * cell:(r + 1) * cell, c * cell:(c + 1) * cell] for c in range(grid)] for r in range(grid)], cell


def box(img, size):
    return cv2.resize(img, (size, size), interpolation=cv2.INTER_AREA)


def signed_distance(mask_hi):
    inside = (mask_hi > 0.5).astype(np.uint8)
    d_in = cv2.distanceTransform(inside, cv2.DIST_L2, cv2.DIST_MASK_PRECISE)
    d_out = cv2.distanceTransform(1 - inside, cv2.DIST_L2, cv2.DIST_MASK_PRECISE)
    return np.where(inside > 0, d_in - 0.5, -(d_out - 0.5))


def bake_sdf(mask_hi, lo):
    hi = mask_hi.shape[0]
    dist_texels = signed_distance(mask_hi) * (lo / hi)
    step = hi // lo
    half = step // 2
    # point-sample the true distance at each low-res texel centre (mean of the 4 hi-res pixels around it)
    centre = (dist_texels[half - 1::step, half - 1::step] + dist_texels[half::step, half - 1::step]
              + dist_texels[half - 1::step, half::step] + dist_texels[half::step, half::step]) / 4
    field = np.clip(0.5 + centre / (2 * SPREAD_TEXELS), 0, 1).astype(np.float32)
    return np.round(field * 255) / 255  # 8-bit


def mip_for(tex, display):
    level = tex
    while level.shape[0] >= display * 2 and level.shape[0] > 4:
        level = box(level, level.shape[0] // 2)
    return level


def sample(tex, display, point=False):
    level = mip_for(tex, display)
    interp = cv2.INTER_NEAREST if point else cv2.INTER_LINEAR
    return cv2.resize(level, (display, display), interpolation=interp), level.shape[0]


def render_sdf(sdf, display):
    value, eff = sample(sdf, display)
    texels_per_pixel = max(sdf.shape[0] / display, 1e-6)
    return np.clip(0.5 + (value - 0.5) * (2 * SPREAD_TEXELS) / texels_per_pixel, 0, 1)


def composite(fill, alpha, tint=(0.93, 0.72, 0.58), background=(0.42, 0.52, 0.48)):
    fill = np.minimum(fill, alpha)[..., None]
    alpha = alpha[..., None]
    colour = fill * np.array(tint, np.float32)
    return colour * alpha + np.array(background, np.float32) * (1 - alpha)


def run(name, svg_gt_path, grid, native, sdf_sizes, displays, picks, out_dir):
    cells, hi = load_cells(svg_gt_path, grid)
    methods = [('native point', None, True), ('native bilinear', None, False)] + [(f'sdf {s}', s, False) for s in sdf_sizes]
    errors = {m[0]: {d: [] for d in displays} for m in methods}
    sheets = {d: [] for d in displays}
    for r in range(grid):
        for c in range(grid):
            cell = cells[r][c]
            fill_hi, alpha_hi = cell[..., 0] * cell[..., 3], cell[..., 3]
            if alpha_hi.max() < 0.5:
                continue
            baked = {s: (bake_sdf(fill_hi, s), bake_sdf(alpha_hi, s)) for s in sdf_sizes}
            nat = (box(fill_hi, native), box(alpha_hi, native))
            for d in displays:
                truth = composite(box(fill_hi, d), box(alpha_hi, d))
                row = [truth]
                for label, size, point in methods:
                    if size is None:
                        img = composite(sample(nat[0], d, point)[0], sample(nat[1], d, point)[0])
                    else:
                        img = composite(render_sdf(baked[size][0], d), render_sdf(baked[size][1], d))
                    errors[label][d].append(float(np.abs(img - truth).mean()) * 255)
                    row.append(img)
                if (r, c) in picks:
                    sheets[d].append(np.concatenate(row, axis=1))
    print(f'== {name}: mean abs error (0-255) vs vector ground truth; columns = on-screen px per cell')
    print(f'{"method":18s}' + ''.join(f'{d:>8d}' for d in displays))
    for label, _, _ in methods:
        print(f'{label:18s}' + ''.join(f'{np.mean(errors[label][d]):8.2f}' for d in displays))
    print('contact sheet columns: truth | ' + ' | '.join(m[0] for m in methods))
    for d in displays:
        if not sheets[d]:
            continue
        sheet = np.concatenate(sheets[d], axis=0)
        scale = max(1, 192 // d)
        img = Image.fromarray((np.clip(sheet, 0, 1) * 255).astype(np.uint8))
        if scale > 1:
            img = img.resize((img.width * scale, img.height * scale), Image.NEAREST)
        img.save(f'{out_dir}/{name}_display{d}.png')


if __name__ == '__main__':
    out = sys.argv[1]
    which = sys.argv[2]
    if which == 'nose':
        run('nose', f'{out}/NoseArray_gt.png', 4, 64, [64, 32, 16], [16, 32, 64, 128, 256, 512], {(0, 0), (1, 1), (3, 3)}, out)
    if which == 'hair':
        run('hair', f'{out}/HairArray_gt.png', 8, 256, [128, 64, 32], [32, 64, 128, 256, 512, 1024], {(0, 0), (4, 0), (7, 4)}, out)
    if which == 'head':
        run('head', f'{out}/HeadArray_gt.png', 8, 256, [128, 64, 32], [32, 64, 128, 256, 512, 1024], {(0, 0), (3, 4), (4, 0)}, out)
