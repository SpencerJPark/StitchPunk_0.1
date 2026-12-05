"""Authored rock relief height map for cliff walls (World Look D-49 / D-50, round 23 rewrite).

MAP LAYOUT (what the Unity side must implement)
  Image 2048 x 1024, tileable in u.  H = protrusion toward the viewer, 0..1 (1 = most proud);
  physical amplitude = AMP_M at H = 1 (1.10 m; face columns are 0.26-0.40 m, toes add 0.12-0.70 m on top).
  u: 2048 px = 16 map-metres = 128 px/m, wraps.  Unity: u = (distanceAlongWall / uScale) / 16 (fract),
     uScale = clamp(wallHeight / 6, 0.5, 1)   (low walls get narrower buttresses).
  v: three zones stacked, row index 0 = top (rim), 1023 = foot.  With Z = min(2.0, 0.3 * wallHeight) metres:
     top zone    rows   0..255  : yRim = metres below the rim (0..Z)   -> row = 256 * yRim / Z
     face zone   rows 256..767  : yUp in [wallHeight - Z, Z] (descending) -> row = 256 + 512 * ((wallHeight - Z) - yUp) / (wallHeight - 2 Z)
     bottom zone rows 768..1023 : yUp = metres above the foot (0..Z)   -> row = 768 + 256 * (Z - yUp) / Z
  (zone rule unchanged.)  Heads (domes) use rows 0..~190 (0.5-1.45 map-m), toes rows ~800..1023.
  Amplitude rule: amp = AMP_M * clamp(wallHeight / 5, 0.04, 1).
  RockRelief_TopWrap.png (8-bit L, same layout): per pillar 1 at the rim falling smoothly to 0 at that pillar's own dome
     depth (0.35-1.4 map-m, soft arc: deepest mid-pillar, rising toward the crevices), 0 below the top zone.
     The shader's roll toward up is this value directly; the same domes are in the height map (row 0 protrusion = 0).
  Low walls: the shader lerps between RockRelief_Height (columns, k = 1) and a u-blurred copy (sigma 90 px = 0.7 map-m,
     k = 0) with k = smoothstep(0.8, 3.0, wallHeight): a 0.6 m step is then one soft rounded lip with lumps, no columns.
  Normal map (RGB = n*0.5+0.5, R = along u to the right, G = up, B = outward) was computed for a 9 m wall
  (face metres per row = 5/512, zones 1/128); shader may rescale xy for other heights.

Run:  python rock_relief_map.py          full (search low-pass, textures, all previews)
      python rock_relief_map.py --fast   fixed low-pass, previews only (iteration)
Deterministic from SEED.  numpy + PIL only.  Reads nothing from References except to build the side-by-side image
(a structure comparison only; no reference pixel ever enters a map).
"""
import math
import os
import sys

import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
OUT_TEX = os.path.join(REPO, "Assets", "Textures", "Terrain", "Cliffs")
OUT_PREV = os.path.join(HERE, "previews")

SEED = 7
W, HH = 2048, 1024
PXM = 128.0
MAP_M = W / PXM
TOP_ROWS, FACE_END = 256, 768
AMP_M = 1.10
CAM_DEG = 52.0
MESH_VERTS_U = 46
MAX_FOLD_DEG = 10.0

# ---------------------------------------------------------------- tunables
P = dict(
    nbutt=11,
    width_min=0.5, width_max=2.3, width_ratio=3.5,
    face_amp=(0.55, 0.65), super_e=(1.6, 1.8), floor=0.03,
    dome_depth=(0.35, 1.45), dome_hold=0.5, crevice_depth_ratio=0.30,
    toe_reach=(0.55, 1.1), toe_len=(2.0, 3.2),
    groove_w=(0.02, 0.10), groove_depth=0.94,
    facet_amp=0.0, core_k=3.0,
)


def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def knots_noise(rng, count, length):
    knots = rng.uniform(-1, 1, count)
    return np.interp(np.linspace(0, count - 1, length), np.arange(count), knots)


def gauss(img, sigma, axis, mode):
    if sigma < 0.3:
        return img.copy()
    pad = int(sigma * 4) + 2
    pw = [(0, 0), (0, 0)]
    pw[axis] = (pad, pad)
    padded = np.pad(img, pw, mode=("wrap" if mode == "wrap" else "edge"))
    n = padded.shape[axis]
    f = np.fft.rfftfreq(n)
    tf = np.exp(-2 * (math.pi * sigma * f) ** 2)
    shape = [1, 1]
    shape[axis] = len(f)
    spec = np.fft.rfft(padded, axis=axis) * tf.reshape(shape)
    out = np.fft.irfft(spec, n=n, axis=axis)
    sl = [slice(None), slice(None)]
    sl[axis] = slice(pad, pad + img.shape[axis])
    return out[tuple(sl)].astype(np.float32)


def zone_metres(wall_h):
    return min(2.0, 0.3 * wall_h)


def metres_per_row(wall_h):
    z = zone_metres(wall_h)
    m = np.empty(HH)
    m[:TOP_ROWS] = z / TOP_ROWS
    m[TOP_ROWS:FACE_END] = (wall_h - 2 * z) / (FACE_END - TOP_ROWS)
    m[FACE_END:] = z / (HH - FACE_END)
    return m


def row_metres(wall_h=9.0):
    mpr = metres_per_row(wall_h)
    return np.cumsum(mpr) - 0.5 * mpr


# ---------------------------------------------------------------- authored layout
def make_widths(rng, n):
    for _ in range(400000):
        w = rng.lognormal(0, 0.55, n)
        w = w / w.sum() * MAP_M
        if w.min() < P["width_min"] or w.max() > P["width_max"]:
            continue
        if w.max() / w.min() < P["width_ratio"]:
            continue
        r = w / np.roll(w, -1)
        if np.any(np.maximum(r, 1 / r) < 1.15):
            continue
        if (w < 0.8).sum() < 2 or (w > 1.7).sum() < 2:
            continue
        return w
    raise RuntimeError("no width set found")


def make_layout(seed):
    rng = np.random.default_rng(seed)
    n = P["nbutt"]
    widths = make_widths(rng, n)
    edges = np.concatenate([[0.0], np.cumsum(widths)])[:n] + 0.8
    butt = []
    for i in range(n):
        butt.append(dict(
            width=widths[i], amp=rng.uniform(*P["face_amp"]), lean=rng.uniform(-1, 1), e=rng.uniform(*P["super_e"]),
            swell=rng.uniform(-1, 1), swell_z=rng.uniform(0.3, 0.7),
            dd=0.0,
            reach=rng.uniform(*P["toe_reach"]), toe_len=rng.uniform(*P["toe_len"]),
            toe_off=rng.uniform(-0.35, 0.35), toe_e=rng.uniform(1.6, 3.0)))
    # Fuller pillars (more protrusion x width) get deeper domes; ranks spread evenly so every pillar differs clearly.
    depth_levels = np.linspace(P["dome_depth"][0], P["dome_depth"][1], n)
    # rank stride 5 around the ring: cyclic neighbours always differ by 5 or 6 ranks (>= 0.5 m for n = 11)
    order = (np.arange(n) * 5 + int(rng.integers(0, n))) % n
    d_try = depth_levels[order]
    assert np.all(np.abs(d_try - np.roll(d_try, -1)) >= 0.5 - 1e-9)
    for i in range(n):
        butt[i]["dd"] = float(d_try[i])
    kinds = ["full"] * 4 + ["late"] * 3 + ["early"] * 4
    rng.shuffle(kinds)
    grooves = []
    for i in range(n):
        kind = kinds[i]
        if kind == "full":
            z0, z1 = rng.uniform(-0.5, 0.4), 11.0
        elif kind == "late":
            z0, z1 = rng.uniform(2.5, 5.0), 11.0
        else:
            z0, z1 = rng.uniform(-0.5, 0.4), rng.uniform(3.5, 6.0)
        grooves.append(dict(u0=edges[i], lean=rng.uniform(-1, 1) * 0.8, z0=z0, z1=z1, hair=False,
                            w_base=float(rng.choice([0.015, 0.03, 0.07, 0.12])), w_amp=0.03, depth=P["groove_depth"],
                            pinch=[rng.uniform(1.0, 8.0) for _ in range(int(rng.integers(1, 3)))]))
    wide = [i for i in range(n) if widths[i] > 1.2]
    rng.shuffle(wide)
    for i in wide[:6]:
        z0 = rng.uniform(1.5, 5.5)
        slope = rng.choice([-1, 1]) * rng.uniform(0.12, 0.28)
        u_start = edges[i] + (0.06 if slope > 0 else widths[i] - 0.06)
        grooves.append(dict(u0=u_start - slope * (z0 - 4.5), lean=slope * 4.5, z0=z0, z1=z0 + rng.uniform(1.2, 2.5), hair=True,
                            w_base=0.022, w_amp=0.006, depth=0.55, pinch=[]))
    for g in grooves:
        g["wig_amp"] = rng.uniform(0.08, 0.20) if not g["hair"] else 0.01
        g["wig_noise"] = knots_noise(rng, 7, HH)
        g["w_noise"] = knots_noise(rng, 12, HH)
        g["asym_noise"] = knots_noise(rng, 8, HH)
    chips = []
    for i in range(n):
        for _ in range(2):
            chips.append(dict(b=i, sc=rng.uniform(-0.4, 0.4), zc=rng.uniform(0.3, 0.8), ss=rng.uniform(0.5, 0.8),
                              sz=rng.uniform(0.10, 0.18), c0=rng.uniform(-1, 0.6), c1=rng.uniform(-1, 1), c2=rng.uniform(-0.5, 0.5)))
    return dict(n=n, butt=butt, grooves=grooves, chips=chips, edges=edges, widths=widths, rng=rng)


def groove_arrays(L):
    ym = row_metres(9.0)
    out = []
    for g in L["grooves"]:
        cent = g["u0"] + g["lean"] * (ym - 4.5) / 4.5 + g["wig_amp"] * g["wig_noise"]
        ramp = 0.35 if g["hair"] else 0.7
        pres = smoothstep(g["z0"] - ramp, g["z0"] + ramp, ym) * (1 - smoothstep(g["z1"] - ramp, g["z1"] + ramp, ym))
        w = g["w_base"] + g["w_amp"] * g["w_noise"]
        for c in g["pinch"]:
            w = w * (1 - 0.85 * np.exp(-((ym - c) / 0.4) ** 2))
        if not g["hair"]:
            w = w * (1 + 1.2 * np.exp(-ym / 1.1))
        w = np.clip(w, 0.006, 0.20)
        asym = 1 + 0.25 * g["asym_noise"]
        out.append((cent, pres, 0.5 * w * asym, 0.5 * w / asym))
    return out


def synth(seed=SEED):
    L = make_layout(seed)
    n = L["n"]
    B = L["butt"]
    GA = groove_arrays(L)
    ym = row_metres(9.0)
    cols_m = (np.arange(W) + 0.5) / PXM
    amp = np.array([b["amp"] for b in B])
    lean = np.array([b["lean"] for b in B])
    ex = np.array([b["e"] for b in B])
    swell = np.array([b["swell"] for b in B])
    swz = np.array([b["swell_z"] for b in B])
    dd = np.array([b["dd"] for b in B])
    reach = np.array([b["reach"] for b in B])
    tlen = np.array([b["toe_len"] for b in B])
    toff = np.array([b["toe_off"] for b in B])
    toe = np.array([b["toe_e"] for b in B])
    rng = L["rng"]
    toe_noise = gauss(knots_noise(rng, 30, W)[None, :].astype(np.float32), 30.0, 1, "wrap")[0]
    toe_noise = 0.5 + 0.5 * toe_noise / (np.abs(toe_noise).max() + 1e-6)
    und = np.array([knots_noise(rng, 10, HH) for _ in range(n)])
    und = gauss(und.astype(np.float32), 40.0, 1, "edge")  # smooth: no per-row structure
    und = und / (np.abs(und).max(axis=1, keepdims=True) + 1e-6)
    cent_b = np.array([GA[g][0] for g in range(n)])
    H = np.zeros((HH, W), np.float32)
    L["gmask"] = np.zeros((HH, W), np.float32)
    L["topwrap"] = np.zeros((HH, W), np.float32)
    L["toe_cols"] = toe_noise
    for r in range(HH):
        E = np.concatenate([cent_b[:, r], [cent_b[0, r] + MAP_M]])
        up = ((cols_m - E[0]) % MAP_M) + E[0]
        i = np.clip(np.searchsorted(E, up, side="right") - 1, 0, n - 1)
        s = 2 * (up - E[i]) / (E[i + 1] - E[i]) - 1
        zf = ym[r] / 9.0
        sc = np.clip(s - (1 - s * s) * (0.6 * lean[i] * (zf - 0.5) + 0.12 * und[i, r]), -1, 1)  # crest drifts, ends stay pinned to the crevices
        e = ex[i]
        cross = (1 - np.abs(sc) ** e) ** (1 / e)
        sw = 1 + 0.15 * swell[i] * np.sin(np.pi * (zf * 1.6 + swz[i]))  # soft waist/swell along the height
        a = amp[i] * sw * (1 + 0.10 * und[i, HH - 1 - r])
        h = a * (P["floor"] + (1 - P["floor"]) * cross)
        if r < TOP_ROWS:
            # per-pillar dome: deepest mid-pillar, rising toward the crevices (scalloped row of caps)
            dome_depth_here = dd[i] * (P["crevice_depth_ratio"] + (1 - P["crevice_depth_ratio"]) * cross)
            t = np.clip((r / PXM) / dome_depth_here, 0, 1)
            h = h * np.sqrt(1 - (1 - t) ** 2)  # exactly 0 at r == 0
            L["topwrap"][r] = 1 - smoothstep(P["dome_hold"], 1.0, t)
        if r >= FACE_END - 128:
            yu = (HH - 1 - r) / PXM
            ts = np.clip(yu / tlen[i], 0, 1)
            st = np.clip((s - toff[i]) * 1.0, -1, 1)
            cross_t = (1 - np.abs(st) ** toe[i]) ** (1 / toe[i])
            h = h + reach[i] * cross_t * (1 - ts) ** 1.8 * float(smoothstep(FACE_END - 128.0, FACE_END + 64.0, float(r)))
        for g, garr in enumerate(GA):
            cent, pres, wl, wr = garr
            du = ((cols_m - cent[r] + MAP_M / 2) % MAP_M) - MAP_M / 2
            w = np.where(du < 0, wl[r], wr[r])
            tg = np.clip(1 - (du / w) ** 2, 0, 1)
            h = h * (1 - L["grooves"][g]["depth"] * pres[r] * tg ** 1.5)
            core = L["grooves"][g]["depth"] * pres[r] * np.exp(-(du / (P["core_k"] * w)) ** 2)
            L["gmask"][r] = np.maximum(L["gmask"][r], core)
        H[r] = h / AMP_M
    return L, np.clip(H, 0, 1).astype(np.float32)


# ---------------------------------------------------------------- filters / derived maps
def amp_for(wall_h):
    return AMP_M * float(np.clip(wall_h / 5.0, 0.04, 1.0))


def normals_from_height(H, wall_h, uscale=1.0):
    amp = amp_for(wall_h)
    du_m = uscale / PXM
    dhdu = (np.roll(H, -1, 1) - np.roll(H, 1, 1)) * 0.5 * amp / du_m
    mpr = metres_per_row(wall_h)
    dhdr = np.gradient(H, axis=0) * amp / mpr[:, None]
    nx, ny, nz = -dhdu, dhdr, np.ones_like(H)
    ln = np.sqrt(nx * nx + ny * ny + nz * nz)
    return np.stack([nx / ln, ny / ln, nz / ln], -1).astype(np.float32)


def cavity_from_height(H, toe_cols, gmask):
    narrow = np.clip((gauss(H, 14.0, 1, "wrap") - H) / 0.22, 0, 1)
    wide = np.clip((gauss(gauss(H, 40.0, 1, "wrap"), 12.0, 0, "edge") - H) / 0.5, 0, 1)
    cav = 1 - np.clip(narrow + 0.35 * wide, 0, 1) ** 0.8
    yu = np.clip((HH - 1 - np.arange(HH)) / PXM, 0, 2)
    edge = 0.12 + 0.35 * toe_cols[None, :]
    contact = 0.72 + 0.28 * smoothstep(0.0, 1.0, yu[:, None] / edge)
    cav = cav * np.where(np.arange(HH)[:, None] >= FACE_END, contact, 1.0)
    cav = cav * (1 - 0.92 * gmask)
    return cav.astype(np.float32)


# ---------------------------------------------------------------- mesh low-pass
def mesh_rows():
    top = np.linspace(0, TOP_ROWS, 6)
    face = np.linspace(TOP_ROWS, FACE_END - 1, 4)[1:]
    bot = np.linspace(FACE_END - 1, HH - 1, 6)[1:]
    return np.concatenate([top, face, bot])


def sample_bilinear(img, rowf, colf):
    rowf = np.clip(rowf, 0, img.shape[0] - 1.001)
    r0 = np.floor(rowf).astype(int)
    fr = rowf - r0
    c0 = np.floor(colf).astype(int)
    fc = colf - c0
    c0 = c0 % img.shape[1]
    c1 = (c0 + 1) % img.shape[1]
    return (img[r0, c0] * (1 - fr) * (1 - fc) + img[r0, c1] * (1 - fr) * fc
            + img[r0 + 1, c0] * fr * (1 - fc) + img[r0 + 1, c1] * fr * fc)


def fold_stats(Hl, wall_h=9.0):
    amp = amp_for(wall_h)
    rows = mesh_rows()
    row_m = np.concatenate([[0], np.cumsum(metres_per_row(wall_h))])
    ymetres = np.interp(rows, np.arange(HH + 1), row_m)
    worst_u, worst_v, slope = 0.0, 0.0, 0.0
    step_px = W / MESH_VERTS_U
    for phase in (0.0, 0.25, 0.5, 0.75):
        cols = (np.arange(MESH_VERTS_U) + phase) * step_px
        h = sample_bilinear(Hl, rows[:, None] * np.ones((1, len(cols))), cols[None, :] * np.ones((len(rows), 1))) * amp
        dxm = step_px / PXM
        ang = np.arctan(np.diff(np.concatenate([h, h[:, :1]], 1), axis=1) / dxm)
        fold = np.abs(np.diff(np.concatenate([ang, ang[:, :1]], 1), axis=1))
        worst_u = max(worst_u, float(np.degrees(fold.max())))
        slope = max(slope, float(np.degrees(np.abs(ang).max())))
        dym = np.diff(ymetres)[:, None]
        angv = np.arctan(np.diff(h, axis=0) / dym)
        foldv = np.abs(np.diff(angv, axis=0))
        worst_v = max(worst_v, float(np.degrees(foldv.max())))
        slope = max(slope, float(np.degrees(np.abs(angv).max())))
    return worst_u, worst_v, slope


def lowpass_for_mesh(H, fast=False):
    if fast:
        Hl = gauss(gauss(H, 30.0, 1, "wrap"), 9.0, 0, "edge")
        wu, wv, slope = fold_stats(Hl)
        return Hl, 30.0, 9.0, wu, wv, slope
    su = 6.0
    while su < 160:
        Hl = gauss(H, su, 1, "wrap")
        if fold_stats(gauss(Hl, 10.0, 0, "edge"))[0] <= MAX_FOLD_DEG:
            break
        su *= 1.1
    sv = 4.0
    Hu = gauss(H, su, 1, "wrap")
    while sv < 160:
        Hl = gauss(Hu, sv, 0, "edge")
        if fold_stats(Hl)[1] <= MAX_FOLD_DEG:
            break
        sv *= 1.1
    Hl = gauss(Hu, sv, 0, "edge")
    wu, wv, slope = fold_stats(Hl)
    return Hl, su, sv, wu, wv, slope


# ---------------------------------------------------------------- preview renderer
COL_ROCK = np.array([0.60, 0.67, 0.78])
COL_PLATEAU = np.array([0.84, 0.86, 0.89])
COL_GROUND = np.array([0.52, 0.55, 0.58])
# Main light toward-the-light direction in the wall frame (x along the wall to the right, y = outward); EdgeRecreationScenes.cs sets no rotation.
KEY_DIR_XZ = (0.5 / math.hypot(0.5, 0.85), 0.85 / math.hypot(0.5, 0.85))
WALL_FACE_SHADE = 0.40
CAVITY_DARK = 0.45


def light(nx, ny, cav=None):
    top = 0.85 * smoothstep(0.05, 0.95, ny)
    shade = 0.46 + 0.54 * top
    key = np.clip(1.0 - 0.9 * nx, 0.55, 1.3)
    v = shade * key
    if cav is not None:
        v = v * (0.45 + 0.55 * cav)
        v = v * (0.35 + 0.65 * smoothstep(0.02, 0.14, cav))
    return v


def render(Hl, Hf, cav, wall_h, ppm, L, mode="full"):
    uscale = float(np.clip(wall_h / 6.0, 0.5, 1.0))
    amp = amp_for(wall_h)
    zone = zone_metres(wall_h)
    kc = float(smoothstep(0.8, 3.0, wall_h))
    if kc < 1.0:
        Hl = kc * Hl + (1 - kc) * gauss(Hl, 90.0, 1, "wrap")
        Hf = kc * Hf + (1 - kc) * gauss(Hf, 90.0, 1, "wrap")
    sn = math.sin(math.radians(CAM_DEG))
    width_px = int(round(MAP_M * uscale * ppm))
    plateau_px, ground_px = int(2.8 * ppm), int(2.6 * ppm)
    face_px = int(wall_h * ppm)  # vertical scale: ppm per metre, camera foreshortening already in the target
    ch = plateau_px + face_px + ground_px + int(amp * ppm)
    r_foot = plateau_px + face_px
    rr, xx = np.mgrid[0:ch, 0:width_px].astype(np.float32)
    colf = (xx + 0.5) / ppm / uscale * PXM
    colw = colf % W
    roff = 0.0  # the domes live in the height map now; the outline is not moved
    if mode == "mesh":
        rows = mesh_rows()
        step_px = W / MESH_VERTS_U
        vh = sample_bilinear(Hl, rows[:, None] * np.ones((1, MESH_VERTS_U + 1)),
                             (np.arange(MESH_VERTS_U + 1) * step_px)[None, :] * np.ones((len(rows), 1))) * amp
        rowm = np.concatenate([[0], np.cumsum(metres_per_row(wall_h))])
        vym = np.interp(rows, np.arange(HH + 1), rowm)

    def row_of(y_up):
        ymap = y_up - roff * np.clip((y_up - (wall_h - 2 * zone)) / zone, 0, 1)
        ymap = np.clip(ymap, 0, wall_h)
        yr = wall_h - ymap
        row = np.where(yr < zone, TOP_ROWS * yr / zone, 0)
        row = np.where((yr >= zone) & (ymap >= zone), TOP_ROWS + (FACE_END - TOP_ROWS) * ((wall_h - zone) - ymap) / max(wall_h - 2 * zone, 1e-6), row)
        row = np.where(ymap < zone, FACE_END + (HH - FACE_END) * (zone - ymap) / zone, row)
        return np.clip(row, 0, HH - 1.001)

    d = np.zeros_like(xx)
    for _ in range(5):
        y_up = (r_foot - rr + d * ppm * sn) / ppm
        rowf = row_of(y_up)
        d = sample_bilinear(Hl, rowf, colf) * amp
    y_up = (r_foot - rr + d * ppm * sn) / ppm
    rowf = row_of(y_up)
    if mode == "full":
        # Engine forward shading (PaintedCliffFace.shader), constant up light, no other terms.
        nrm = normals_from_height(Hf, wall_h, uscale)
        nrm = np.round((nrm * 0.5 + 0.5) * 255.0) / 255.0 * 2.0 - 1.0  # what the 8-bit normal map holds
        mnx = sample_bilinear(nrm[..., 0], rowf, colf)
        mny = sample_bilinear(nrm[..., 1], rowf, colf)
        mnz = sample_bilinear(nrm[..., 2], rowf, colf)
        lean = math.radians(8.0)
        rny = mny * math.cos(lean) + mnz * math.sin(lean)
        rnz = mnz * math.cos(lean) - mny * math.sin(lean)
        ln = np.sqrt(mnx * mnx + rny * rny + rnz * rnz)
        relief_x, relief_z = mnx / ln, rnz / ln
        ref_x, ref_z = 0.0, math.cos(lean)
        cavv = sample_bilinear(np.round(cav * 255.0) / 255.0, rowf, colf)
        cv = 1 - (1 - cavv) * (0.05 + 0.95 * kc)
        roll = sample_bilinear(L["topwrap"], rowf, colf)
        column_wrapped = 0.5 + 0.5 * (ref_x * KEY_DIR_XZ[0] + ref_z * KEY_DIR_XZ[1])
        flank = np.clip(1.0 + 1.4 * ((relief_x - ref_x) * KEY_DIR_XZ[0] + (relief_z - ref_z) * KEY_DIR_XZ[1]), 0.45, 1.6)
        column_tone = np.minimum((0.82 + (1.12 - 0.82) * column_wrapped) * flank, 1.3)
        ct = np.clip((cv - 0.05) / 0.60, 0, 1)
        crevice_tone = CAVITY_DARK + (1.0 - CAVITY_DARK) * ct * ct * (3 - 2 * ct)
        v = WALL_FACE_SHADE * column_tone * crevice_tone
        v = v + (1.0 - v) * roll
    else:
        ci = np.clip((colf // step_px).astype(int), 0, MESH_VERTS_U - 1)
        ri = np.clip(np.searchsorted(rows, rowf, side="right") - 1, 0, len(rows) - 2)
        h00, h10 = vh[ri, ci], vh[ri + 1, ci]
        h01, h11 = vh[ri, ci + 1], vh[ri + 1, ci + 1]
        dxm = step_px / PXM * uscale
        dym = (vym[ri + 1] - vym[ri])
        dhdu = ((h01 - h00) + (h11 - h10)) * 0.5 / dxm
        dhdr = ((h10 - h00) + (h11 - h01)) * 0.5 / dym
        ln = np.sqrt(dhdu ** 2 + dhdr ** 2 + 1)
        v = light(-dhdu / ln, dhdr / ln, None)
    albedo = COL_PLATEAU if mode == "full" else COL_ROCK
    img = albedo[None, None, :] * v[..., None]
    plateau = (y_up > wall_h + roff)
    ground = (y_up < 0)
    img = np.where(plateau[..., None], COL_PLATEAU[None, None, :], img)
    shadow = 1 - 0.22 * np.exp(np.clip(y_up, -3, 0) / 0.25)
    img = np.where(ground[..., None], COL_GROUND[None, None, :] * shadow[..., None], img)
    return Image.fromarray((np.clip(img, 0, 1) * 255).astype(np.uint8))


# ---------------------------------------------------------------- main
def save16(path, a):
    Image.fromarray((np.clip(a, 0, 1) * 65535).astype(np.uint16)).save(path)


def main():
    fast = "--fast" in sys.argv
    os.makedirs(OUT_TEX, exist_ok=True)
    os.makedirs(OUT_PREV, exist_ok=True)
    L, H = synth(SEED)
    Hl, su, sv, wu, wv, slope = lowpass_for_mesh(H, fast)
    cav = cavity_from_height(H, L["toe_cols"], L["gmask"])
    if not fast:
        nrm = normals_from_height(H, 9.0)
        save16(os.path.join(OUT_TEX, "RockRelief_Height.png"), H)
        save16(os.path.join(OUT_TEX, "RockRelief_HeightLow.png"), Hl)
        Image.fromarray(((nrm * 0.5 + 0.5) * 255).astype(np.uint8)).save(os.path.join(OUT_TEX, "..", "RockRelief", "RockRelief_Normal.png"))
        Image.fromarray((cav * 255).astype(np.uint8), "L").save(os.path.join(OUT_TEX, "..", "RockRelief", "RockRelief_Cavity.png"))
        Image.fromarray(np.round(np.clip(L["topwrap"], 0, 1) * 255).astype(np.uint8), "L").save(os.path.join(OUT_TEX, "..", "RockRelief", "RockRelief_TopWrap.png"))
    prev = render(Hl, H, cav, 9.0, 50.0, L, "full")
    prev.save(os.path.join(OUT_PREV, "rock_relief_preview.png"))
    render(Hl, H, cav, 9.0, 50.0, L, "mesh").save(os.path.join(OUT_PREV, "rock_relief_mesh_only.png"))
    render(Hl, H, cav, 4.0, 50.0, L, "full").save(os.path.join(OUT_PREV, "rock_relief_preview_h4m.png"))
    render(Hl, H, cav, 0.6, 100.0, L, "full").save(os.path.join(OUT_PREV, "rock_relief_preview_h0p6m.png"))
    ref_path = os.path.join(REPO, "Assets", "_Vault", "Tasks", "References", "Edges1.png")
    ref = Image.open(ref_path).convert("RGB").resize((2000, 1125), Image.LANCZOS).crop((880, 260, 1680, 900))
    sbs = Image.new("RGB", (800, 640 + prev.height + 8), (20, 20, 20))
    sbs.paste(ref, (0, 0))
    sbs.paste(prev, (0, 648))
    sbs.save(os.path.join(OUT_PREV, "rock_relief_preview_side_by_side.png"))
    widths = L["widths"]
    print("buttresses", L["n"], "width range %.2f-%.2f m, ratio %.1f" % (widths.min(), widths.max(), widths.max() / widths.min()))
    print("widths", np.round(widths, 2).tolist())
    print("H max %.3f" % float(H.max()))
    print("blur sigma_u %.1f px (%.2f m)  sigma_v %.1f rows" % (su, su / PXM, sv))
    print("mesh fold u %.1f deg  v %.1f deg  max slope %.1f deg" % (wu, wv, slope))
    nrm9 = np.round((normals_from_height(H, 9.0) * 0.5 + 0.5) * 255.0) / 255.0 * 2.0 - 1.0
    face = nrm9[TOP_ROWS:FACE_END]
    abs_nx = np.abs(face[..., 0])
    print("face |nx| median %.3f  p10 %.3f  p90 %.3f  (target median 0.30-0.45)" % (
        np.median(abs_nx), np.percentile(abs_nx, 10), np.percentile(abs_nx, 90)))
    row_mean_ny = face[..., 1].mean(axis=1)
    print("step at row", TOP_ROWS + int(np.argmax(np.abs(np.diff(row_mean_ny)))))
    print("row-mean N.y max adjacent-row step %.4f (limit 0.01)" % float(np.abs(np.diff(row_mean_ny)).max()))
    for wall_h in (6.0, 9.0):
        fu, fv, fs = fold_stats(Hl, wall_h)
        print("fold %.0f m wall: u %.1f deg  v %.1f deg  slope %.1f deg" % (wall_h, fu, fv, fs))
    print("key dir (wall frame x, outward) %.3f %.3f" % KEY_DIR_XZ)
    depths = [b["dd"] for b in L["butt"]]
    print("per-pillar dome depth m (centre):", [round(float(d), 2) for d in depths])
    print("top row protrusion max %.6f" % float(H[0].max()))


if __name__ == "__main__":
    main()
