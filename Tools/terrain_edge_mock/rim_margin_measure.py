r"""Rim margin vs wall face measurement (World Look round 8).
Usage: python rim_margin_measure.py <capture_dir> <suffix>   e.g. ...\WorldLook_Round07 round07
Reads Edges{1,2,3}_<suffix>.png. Rim points are hand-picked guesses, snapped to the strongest dark-to-light
luminance rise going downward within +-40 px. If the camera framing changes, edit POINTS.
Pass criteria (director): hue diff <= 8 deg, top/face value in [1.0, 1.35], texture visible across the rim (rel_std_top, rel_std_face > ~0.04).
"""
import sys, os, colorsys
import numpy as np
from PIL import Image

POINTS = {
    "Edges1": [(150, 272), (450, 283), (900, 365), (1150, 378), (1400, 498), (1800, 478)],
    "Edges2": [(1250, 210), (1350, 245), (1500, 235), (1650, 245), (1750, 260), (1800, 270)],
    "Edges3": [(300, 250), (450, 250), (700, 530), (950, 885), (1300, 860), (1700, 860)],
}

def lum(a):
    return 0.2126 * a[..., 0] + 0.7152 * a[..., 1] + 0.0722 * a[..., 2]

def snap(img_lum, x, y0):
    best, best_y = -1e9, y0
    for y in range(y0 - 40, y0 + 41):
        if y - 14 < 0 or y + 14 >= img_lum.shape[0]:
            continue
        below = img_lum[y + 3:y + 13, x - 5:x + 6].mean()
        above = img_lum[y - 13:y - 3, x - 5:x + 6].mean()
        if below - above > best:
            best, best_y = below - above, y
    return best_y

def strip(img, lm, x, y_from, y_to):
    pix = img[y_from:y_to, x - 10:x + 11].reshape(-1, 3)
    l = lm[y_from:y_to, x - 10:x + 11].reshape(-1)
    med = np.median(l)
    keep = (l < 1.6 * med) & (l > 0.5 * med)
    return pix[keep], l[keep]

def hue(rgb):
    return colorsys.rgb_to_hsv(*(np.clip(rgb, 0, 255) / 255.0))[0] * 360.0

def main():
    cap_dir, suffix = sys.argv[1], sys.argv[2]
    for scene in ("Edges1", "Edges2", "Edges3"):
        path = os.path.join(cap_dir, "%s_%s.png" % (scene, suffix))
        img = np.asarray(Image.open(path).convert("RGB")).astype(float)
        lm = lum(img)
        tops, faces, rows = [], [], []
        for x, y0 in POINTS[scene]:
            y = snap(lm, x, y0)
            tp, tl = strip(img, lm, x, y - 26, y - 6)
            fp, fl = strip(img, lm, x, y + 6, y + 26)
            if len(tp) < 20 or len(fp) < 20:
                continue
            tops.append(tp); faces.append(fp)
            tm, fm = tp.mean(0), fp.mean(0)
            rows.append((x, y, tm, fm, tl.std() / tl.mean(), fl.std() / fl.mean()))
        top_all = np.concatenate(tops).mean(0); face_all = np.concatenate(faces).mean(0)
        print("== %s (%s)" % (scene, suffix))
        for x, y, tm, fm, st, sf in rows:
            dh = abs(hue(tm) - hue(fm)); dh = min(dh, 360 - dh)
            print("  x=%4d rim_y=%4d top=(%3.0f,%3.0f,%3.0f) face=(%3.0f,%3.0f,%3.0f) hueTop=%5.1f hueFace=%5.1f dHue=%4.1f V_ratio=%.2f relStd top/face=%.3f/%.3f"
                  % (x, y, *tm, *fm, hue(tm), hue(fm), dh, tm.max() / max(fm.max(), 1e-6), st, sf))
        dh = abs(hue(top_all) - hue(face_all)); dh = min(dh, 360 - dh)
        print("  MEAN top=(%.0f,%.0f,%.0f) face=(%.0f,%.0f,%.0f) hueTop=%.1f hueFace=%.1f dHue=%.1f V_ratio(top/face)=%.2f"
              % (*top_all, *face_all, hue(top_all), hue(face_all), dh, top_all.max() / face_all.max()))

main()
