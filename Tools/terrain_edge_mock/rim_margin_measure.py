r"""Rim margin vs wall face measurement (World Look round 12 rewrite).
Usage: python rim_margin_measure.py <round_folder>   e.g. ...\Captures\WorldLook_Round12
Reads outlines_roundNN.json (key rim = polylines in 2000x1125 image pixels, may run off-frame) and Edges{1,2,3}_roundNN.png.
Per scene: the first rim polyline's longest in-frame run is sampled at 40 points evenly by arc length; at each the normal is
oriented to the smaller-image-y side (plateau top). Top strip = 6..20 px above the rim, bottom strip = 10..24 px below it.
Rejected: strips with luminance std/mean > 0.12, top strips darker than 0.85 x the scene's median top luminance (dapple).
A pair counts only if both strips survive. Reports accepted pairs, median hue difference (deg), median V ratio (top/bottom).
"""
import sys, os, re, glob, json, colorsys
import numpy as np
from PIL import Image

SAMPLE_COUNT = 40
TOP_DEPTH_RANGE = (6.0, 20.0)
BOTTOM_DEPTH_RANGE = (10.0, 24.0)
HALF_WIDTH = 10
MAX_REL_STD = 0.12
DAPPLE_FRACTION = 0.85
EDGE_MARGIN = 30

def lum(a):
    return 0.2126 * a[..., 0] + 0.7152 * a[..., 1] + 0.0722 * a[..., 2]

def hue(rgb):
    return colorsys.rgb_to_hsv(*(np.clip(rgb, 0, 255) / 255.0))[0] * 360.0

def longest_in_frame_run(points, width, height):
    runs, current = [], []
    for point in points:
        inside = EDGE_MARGIN <= point[0] < width - EDGE_MARGIN and EDGE_MARGIN <= point[1] < height - EDGE_MARGIN
        if inside:
            current.append(point)
        elif current:
            runs.append(current); current = []
    if current:
        runs.append(current)
    return np.array(max(runs, key=len)) if runs else np.zeros((0, 2))

def sample_by_arc_length(points, count):
    segment = np.hypot(*np.diff(points, axis=0).T)
    along = np.concatenate([[0.0], np.cumsum(segment)])
    targets = np.linspace(0.0, along[-1], count)
    xs = np.interp(targets, along, points[:, 0]); ys = np.interp(targets, along, points[:, 1])
    return np.stack([xs, ys], axis=1)

def normals_up(samples):
    tangent = np.gradient(samples, axis=0)
    tangent /= np.maximum(np.linalg.norm(tangent, axis=1, keepdims=True), 1e-9)
    normal = np.stack([-tangent[:, 1], tangent[:, 0]], axis=1)
    flip = normal[:, 1] > 0  # image y grows downward: 'up' has negative y
    normal[flip] *= -1.0
    return normal, tangent

def strip_pixels(img, lm, centre, normal, tangent, sign, depth_range):
    height, width = lm.shape
    pix, lums = [], []
    for depth in np.arange(depth_range[0], depth_range[1], 1.0):
        for lateral in range(-HALF_WIDTH, HALF_WIDTH + 1):
            pos = centre + sign * normal * depth + tangent * lateral
            px, py = int(round(pos[0])), int(round(pos[1]))
            if 0 <= px < width and 0 <= py < height:
                pix.append(img[py, px]); lums.append(lm[py, px])
    return np.array(pix), np.array(lums)

def rel_std(lums):
    return lums.std() / max(lums.mean(), 1e-6)

def main():
    round_dir = sys.argv[1]
    outline_path = glob.glob(os.path.join(round_dir, "outlines_round*.json"))[0]
    suffix = re.search(r"outlines_(round\d+)\.json", os.path.basename(outline_path)).group(1)
    outlines = json.load(open(outline_path))
    for scene in ("Edges1", "Edges2", "Edges3"):
        img = np.asarray(Image.open(os.path.join(round_dir, "%s_%s.png" % (scene, suffix))).convert("RGB")).astype(float)
        lm = lum(img)
        visible = longest_in_frame_run(outlines[scene]["rim"][0], img.shape[1], img.shape[0])
        if len(visible) < 2:
            print("== %s (%s) no in-frame rim" % (scene, suffix)); continue
        samples = sample_by_arc_length(visible, SAMPLE_COUNT)
        normals, tangents = normals_up(samples)
        pairs = []
        for centre, normal, tangent in zip(samples, normals, tangents):
            top_pix, top_lum = strip_pixels(img, lm, centre, normal, tangent, 1.0, TOP_DEPTH_RANGE)
            bottom_pix, bottom_lum = strip_pixels(img, lm, centre, normal, tangent, -1.0, BOTTOM_DEPTH_RANGE)
            if len(top_pix) < 100 or len(bottom_pix) < 100:
                continue
            pairs.append((top_pix, top_lum, bottom_pix, bottom_lum))
        median_top = np.median([top_lum.mean() for _, top_lum, _, _ in pairs]) if pairs else 0.0
        hue_diffs, ratios, rejected_std, rejected_dapple = [], [], 0, 0
        for top_pix, top_lum, bottom_pix, bottom_lum in pairs:
            if rel_std(top_lum) > MAX_REL_STD or rel_std(bottom_lum) > MAX_REL_STD:
                rejected_std += 1; continue
            if top_lum.mean() < DAPPLE_FRACTION * median_top:
                rejected_dapple += 1; continue
            top_mean, bottom_mean = top_pix.mean(0), bottom_pix.mean(0)
            hue_diff = abs(hue(top_mean) - hue(bottom_mean)); hue_diffs.append(min(hue_diff, 360 - hue_diff))
            ratios.append(top_mean.max() / max(bottom_mean.max(), 1e-6))
        print("== %s (%s) visible_len=%d accepted=%d/%d (rejStd=%d rejDapple=%d) medianHueDiff=%s medianVRatio(top/bottom)=%s"
              % (scene, suffix, len(visible), len(ratios), SAMPLE_COUNT, rejected_std, rejected_dapple,
                 "%.1f" % np.median(hue_diffs) if hue_diffs else "n/a", "%.2f" % np.median(ratios) if ratios else "n/a"))

main()
