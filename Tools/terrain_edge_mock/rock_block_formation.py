"""Blocky rock formation for cliff walls: ONE block layout drives the mesh relief and the drawn face atlas.

Replaces the pillar relief (rock_relief_map.py) after the owner's Edges2ZoomOutline.png: broad upright blocks with
flat fronts, a few cracks, rounded heads and boulder toes, not draped folds.

Outputs (Assets/PaintedGround/Textures/Cliffs):
  RockRelief_HeightLow.png   16-bit L 2048x1024, the mesh displacement (same layout the C# TerrainRockReliefMap reads).
  CliffFormation_Drawn.png   RGBA 4096x2048, same layout at 2x:
        R = flat facet tone (0.5 = the face colour), G = ink, B = lip mask (pale rock head), A = foot mask (dirt climbing the toe).

Layout (unchanged from rock_relief_map.py): u wraps over 16 map-metres; rows are three zones, top zone = metres below the
rim over Z, face zone stretched, bottom zone = metres above the foot over Z, with Z = min(2.0, 0.3 * wallHeight).

Run:  python rock_block_formation.py            writes textures + previews/formation_preview.png
Deterministic. numpy + PIL only. No reference pixel enters any output.
"""
import math
import os
import random

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
OUT_TEX = os.path.join(REPO, "Assets", "PaintedGround", "Textures", "Cliffs")
OUT_PREV = os.path.join(HERE, "previews")

MAP_W, MAP_H = 2048, 1024
MAP_M = 16.0
PXM = MAP_W / MAP_M            # 128 px per map-metre in the height map
ZONE_M = 2.0                   # a zone's rows span 2 map-metres on a tall wall
DRAWN_SCALE = 2                # drawn atlas is 2x the height map
INK_SUPERSAMPLE = 2

# ---------------------------------------------------------------- the one block layout
# width m, face depth 0..1, head (shoulder) depth m, tilt, toe reach, toe height m, ledge depth m (0 = none), tone delta
BLOCKS = [
    dict(width=3.6, depth=0.42, head=0.60, tilt=0.05, toe=0.30, toe_height=1.1, ledge=0.0, tone=0.03),
    dict(width=1.6, depth=0.24, head=0.35, tilt=-0.03, toe=0.18, toe_height=0.7, ledge=0.0, tone=-0.05),
    dict(width=2.9, depth=0.54, head=0.85, tilt=-0.04, toe=0.42, toe_height=1.4, ledge=1.15, tone=0.05),
    dict(width=3.3, depth=0.32, head=0.65, tilt=0.06, toe=0.34, toe_height=1.2, ledge=0.0, tone=-0.01),
    dict(width=1.9, depth=0.56, head=0.50, tilt=-0.02, toe=0.46, toe_height=1.5, ledge=1.45, tone=0.06),
    dict(width=2.7, depth=0.26, head=0.75, tilt=0.03, toe=0.22, toe_height=0.9, ledge=0.0, tone=-0.04),
]
assert abs(sum(block["width"] for block in BLOCKS) - MAP_M) < 1e-6
GROOVE_BELOW_LOWER_NEIGHBOUR = 0.07
CHAMFER_M = 0.60
# Boulders at the foot: centre u m, half width m, height m, protrusion 0..1
BOULDERS = [
    (1.4, 0.95, 0.85, 0.40), (4.3, 1.15, 1.05, 0.48), (7.2, 0.95, 0.80, 0.38), (9.9, 1.25, 1.15, 0.50),
    (12.6, 1.05, 0.95, 0.44), (15.0, 0.95, 0.75, 0.36),
]


def block_edges():
    edges = [0.0]
    for block in BLOCKS:
        edges.append(edges[-1] + block["width"])
    return edges


def smoothstep(low, high, value):
    t = np.clip((value - low) / (high - low), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def build_height_map():
    """Full-resolution protrusion map, 0..1, rows top to foot."""
    edges = block_edges()
    u = (np.arange(MAP_W) + 0.5) / PXM
    block_index = np.searchsorted(np.array(edges[1:]), u, side="right").clip(0, len(BLOCKS) - 1)
    start = np.array(edges)[block_index]
    width = np.array([block["width"] for block in BLOCKS])[block_index]
    local = u - start
    edge_distance = np.minimum(local, width - local)
    chamfer = smoothstep(0.0, CHAMFER_M, edge_distance)
    depth = np.array([block["depth"] for block in BLOCKS])[block_index]
    tilt = np.array([block["tilt"] for block in BLOCKS])[block_index]
    # The crack between two blocks sits just below the lower of the two, so a proud block steps down to its neighbour, not into a trench.
    all_depths = np.array([block["depth"] for block in BLOCKS])
    nearer_neighbour = np.where(local < width - local, (block_index - 1) % len(BLOCKS), (block_index + 1) % len(BLOCKS))
    groove_floor = np.minimum(depth, all_depths[nearer_neighbour]) - GROOVE_BELOW_LOWER_NEIGHBOUR
    face_depth = groove_floor + (depth + tilt * (local / width - 0.5) * 2.0 - groove_floor) * chamfer

    head = np.array([block["head"] for block in BLOCKS])[block_index]
    ledge = np.array([block["ledge"] for block in BLOCKS])[block_index]
    toe = np.array([block["toe"] for block in BLOCKS])[block_index]
    toe_height = np.array([block["toe_height"] for block in BLOCKS])[block_index]
    # Toes run on through the block edges (blurred over half a metre), so the foot swells and never notches at a crack.
    toe = blur_wrapped(toe[None, :], 0.5 * PXM, 1.0)[0]
    toe_height = blur_wrapped(toe_height[None, :], 0.5 * PXM, 1.0)[0]

    height = np.zeros((MAP_H, MAP_W), dtype=np.float64)
    zone_rows = MAP_H // 4

    # top zone: metres below the rim
    for row in range(zone_rows):
        below_rim = row / zone_rows * ZONE_M
        head_factor = np.sin(np.clip(below_rim / head, 0.0, 1.0) * np.pi * 0.5)
        ledge_factor = np.where(ledge > 0.0, 0.5 + 0.5 * smoothstep(ledge - 0.3, ledge + 0.3, below_rim), 1.0)
        height[row] = face_depth * head_factor * ledge_factor
    # face zone
    height[zone_rows:3 * zone_rows] = face_depth[None, :]
    # bottom zone: metres above the foot
    for row in range(3 * zone_rows, MAP_H):
        above_foot = (1.0 - (row - 3 * zone_rows) / (zone_rows - 1)) * ZONE_M
        toe_extra = toe * (1.0 - np.clip(above_foot / toe_height, 0.0, 1.0)) ** 1.6
        boulder_extra = np.zeros(MAP_W)
        for (centre, half_width, boulder_height, protrusion) in BOULDERS:
            for wrap in (-MAP_M, 0.0, MAP_M):
                inside = 1.0 - ((u - centre - wrap) / half_width) ** 2 - (above_foot / boulder_height) ** 2
                boulder_extra = np.maximum(boulder_extra, protrusion * np.clip(inside, 0.0, 1.0))
        height[row] = face_depth + 0.38 * np.maximum(toe_extra, boulder_extra)
    return np.clip(height, 0.0, 1.0)


def blur_wrapped(values, sigma_u_px, sigma_v_px):
    def kernel(sigma):
        radius = max(1, int(3 * sigma))
        offsets = np.arange(-radius, radius + 1)
        weights = np.exp(-0.5 * (offsets / sigma) ** 2)
        return weights / weights.sum(), radius
    weights, radius = kernel(sigma_u_px)
    padded = np.concatenate([values[:, -radius:], values, values[:, :radius]], axis=1)
    blurred = np.zeros_like(values)
    for index, weight in enumerate(weights):
        blurred += weight * padded[:, index:index + values.shape[1]]
    weights, radius = kernel(sigma_v_px)
    padded = np.concatenate([np.repeat(blurred[:1], radius, 0), blurred, np.repeat(blurred[-1:], radius, 0)], axis=0)
    result = np.zeros_like(values)
    for index, weight in enumerate(weights):
        result += weight * padded[index:index + values.shape[0]]
    return result


# ---------------------------------------------------------------- drawn atlas
DRAWN_W, DRAWN_H = MAP_W * DRAWN_SCALE, MAP_H * DRAWN_SCALE
DPXM = PXM * DRAWN_SCALE
DZONE = DRAWN_H // 4


def top_y(below_rim_m):
    return below_rim_m / ZONE_M * DZONE


def foot_y(above_foot_m):
    return DRAWN_H - 1 - above_foot_m / ZONE_M * DZONE


class WrappedCanvas:
    """An L canvas drawn three times across the u wrap so strokes crossing the seam tile."""

    def __init__(self, scale, background=0):
        self.scale = scale
        self.image = Image.new("L", (DRAWN_W * scale, DRAWN_H * scale), background)
        self.draw = ImageDraw.Draw(self.image)

    def polygon(self, points, value):
        for wrap in (-DRAWN_W, 0, DRAWN_W):
            self.draw.polygon([((x + wrap) * self.scale, y * self.scale) for (x, y) in points], fill=value)

    def stroke(self, points, width_start_px, width_end_px, value=255):
        """Tapered round-capped stroke through the points."""
        count = len(points)
        for wrap in (-DRAWN_W, 0, DRAWN_W):
            for index in range(count - 1):
                (x0, y0), (x1, y1) = points[index], points[index + 1]
                steps = max(2, int(math.hypot(x1 - x0, y1 - y0) * self.scale / 1.5))
                for step in range(steps + 1):
                    t = step / steps
                    overall = (index + t) / max(1, count - 1)
                    radius = 0.5 * self.scale * (width_start_px + (width_end_px - width_start_px) * overall)
                    cx = (x0 + (x1 - x0) * t + wrap) * self.scale
                    cy = (y0 + (y1 - y0) * t) * self.scale
                    self.draw.ellipse([cx - radius, cy - radius, cx + radius, cy + radius], fill=value)

    def downsampled(self):
        return self.image.resize((DRAWN_W, DRAWN_H), Image.LANCZOS)


def wobbly_line(rng, start, end, wobble_px, segment_px=60.0):
    (x0, y0), (x1, y1) = start, end
    length = math.hypot(x1 - x0, y1 - y0)
    count = max(2, int(length / segment_px))
    normal = (-(y1 - y0) / max(length, 1e-6), (x1 - x0) / max(length, 1e-6))
    points = []
    for index in range(count + 1):
        t = index / count
        offset = rng.uniform(-wobble_px, wobble_px) if 0 < index < count else 0.0
        points.append((x0 + (x1 - x0) * t + normal[0] * offset, y0 + (y1 - y0) * t + normal[1] * offset))
    return points


def build_drawn_atlas():
    rng = random.Random(11)
    edges = block_edges()
    tone = WrappedCanvas(1, background=128)
    ink = WrappedCanvas(INK_SUPERSAMPLE)
    lip = WrappedCanvas(1)
    foot = WrappedCanvas(1)
    centimetre = DPXM / 100.0

    for index, block in enumerate(BLOCKS):
        x0 = edges[index] * DPXM
        x1 = edges[index + 1] * DPXM
        block_width = x1 - x0
        base_tone = 128 + int(block["tone"] * 255)
        tone.polygon([(x0, 0), (x1, 0), (x1, DRAWN_H), (x0, DRAWN_H)], base_tone)

        # Facet planes: two or three large flat polygons spanning the block, each a slightly different value.
        facet_count = 2 if block["width"] < 1.6 else 3
        cut_rows = sorted(rng.uniform(0.18, 0.86) * DRAWN_H for _ in range(facet_count))
        previous_left, previous_right = 0.0, 0.0
        for facet_index, cut_row in enumerate(cut_rows + [DRAWN_H]):
            slant = rng.choice([-1, 1]) * rng.uniform(0.12, 0.34) * DRAWN_H
            left_row = min(DRAWN_H, cut_row - slant)
            right_row = min(DRAWN_H, cut_row + slant)
            facet_tone = base_tone + rng.choice([-16, -9, 7, 13]) if facet_index % 2 == 1 else base_tone
            tone.polygon([(x0, previous_left), (x1, previous_right), (x1, right_row), (x0, left_row)], facet_tone)
            if facet_index < len(cut_rows) and DZONE * 0.5 < cut_row < DRAWN_H - DZONE * 0.6:
                # A fracture line along part of the facet boundary.
                span_start = rng.uniform(0.05, 0.35)
                span_end = rng.uniform(0.6, 0.95)
                start = (x0 + block_width * span_start, left_row + (right_row - left_row) * span_start)
                end = (x0 + block_width * span_end, left_row + (right_row - left_row) * span_end)
                ink.stroke(wobbly_line(rng, start, end, 2.0 * centimetre), 2.4 * centimetre, 0.8 * centimetre)
            previous_left, previous_right = left_row, right_row

        # Drawn value steps down the face: a lighter band under the head, a darker damp band above the toe, each with a jagged edge.
        # Each block gets its own heights and slope so the steps never line up into strata across the wall.
        upper_base = rng.uniform(0.8, 1.9)
        upper_slope = rng.uniform(-0.5, 0.5)
        upper_edge = [(x0 + block_width * step / 8, DZONE * (upper_base + upper_slope * step / 8 + rng.uniform(-0.12, 0.12))) for step in range(9)]
        tone.polygon([(x0, top_y(block["head"] * 0.5)), (x1, top_y(block["head"] * 0.5))] + list(reversed(upper_edge)), base_tone + 12)
        lower_base = rng.uniform(0.5, 1.5)
        lower_slope = rng.uniform(-0.5, 0.5)
        lower_edge = [(x0 + block_width * step / 10, DRAWN_H - DZONE * (lower_base + lower_slope * step / 10 + rng.uniform(-0.14, 0.14))) for step in range(11)]
        tone.polygon(lower_edge + [(x1, DRAWN_H), (x0, DRAWN_H)], base_tone - 18)

        # Chamfer sides: both darker (turning into the crack), the right one more.
        chamfer_px = CHAMFER_M * DPXM * 0.8
        left_inner = [(x0 + chamfer_px + rng.uniform(-6, 6), row) for row in np.linspace(0, DRAWN_H, 9)]
        tone.polygon([(x0, 0)] + left_inner + [(x0, DRAWN_H)], base_tone - 14)
        right_inner = [(x1 - chamfer_px + rng.uniform(-6, 6), row) for row in np.linspace(0, DRAWN_H, 9)]
        tone.polygon([(x1, 0)] + right_inner + [(x1, DRAWN_H)], base_tone - 24)

        # The crack between this block and the next: a broken, tapered ink line, heavier toward the foot.
        crack_top = top_y(block["head"] * rng.uniform(0.5, 0.9))
        crack_points = wobbly_line(rng, (x1, crack_top), (x1 + rng.uniform(-10, 10), DRAWN_H - 4), 4.0 * centimetre, 110.0)
        gap_index = rng.randrange(2, max(3, len(crack_points) - 2))
        ink.stroke(crack_points[:gap_index], 1.8 * centimetre, 4.4 * centimetre)
        ink.stroke(crack_points[gap_index + 1:], 4.0 * centimetre, 5.6 * centimetre)

        # Lip: the pale rounded head. Its lower boundary scallops across the block.
        lip_depth = top_y(block["head"] * 1.05)
        scallops = max(2, int(block["width"] / 0.9))
        lip_boundary = []
        for step in range(scallops * 6 + 1):
            t = step / (scallops * 6)
            arc = abs(math.sin(t * scallops * math.pi))
            lip_boundary.append((x0 + block_width * t, lip_depth * (0.55 + 0.45 * arc) + rng.uniform(-3, 3)))
        lip.polygon([(x0, 0)] + lip_boundary + [(x1, 0)], 255)
        # Lip contour: broken ink under the head.
        for run_start in range(0, len(lip_boundary) - 4, 7):
            run = lip_boundary[run_start + 1:run_start + rng.randint(4, 6)]
            if len(run) >= 2:
                ink.stroke([(x, y + 3) for (x, y) in run], 0.8 * centimetre, 1.8 * centimetre)

        # Ledge: a step in the upper part of the block with hatching under it.
        if block["ledge"] > 0.0:
            ledge_row = top_y(block["ledge"])
            tone.polygon([(x0 + chamfer_px, top_y(block["head"] * 0.62)), (x1 - chamfer_px, top_y(block["head"] * 0.62)),
                          (x1 - chamfer_px, ledge_row), (x0 + chamfer_px, ledge_row)], base_tone - 12)
            ink.stroke(wobbly_line(rng, (x0 + chamfer_px * 0.7, ledge_row), (x1 - chamfer_px * 0.7, ledge_row + rng.uniform(-8, 8)), 2.0 * centimetre),
                       2.6 * centimetre, 1.4 * centimetre)
            hatch_start = x0 + block_width * rng.uniform(0.15, 0.3)
            hatch_count = int(block_width * rng.uniform(0.35, 0.55) / (6.0 * centimetre))
            for hatch_index in range(hatch_count):
                hatch_x = hatch_start + hatch_index * 6.0 * centimetre + rng.uniform(-3, 3)
                hatch_length = rng.uniform(10.0, 26.0) * centimetre
                ink.stroke([(hatch_x, ledge_row + 4), (hatch_x - rng.uniform(0, 6), ledge_row + 4 + hatch_length)], 1.3 * centimetre, 0.4 * centimetre)

        # Hatch group beside the right crack, in the face zone.
        if block["width"] > 1.2:
            group_row = rng.uniform(DZONE * 1.2, DZONE * 2.6)
            for hatch_index in range(rng.randint(4, 6)):
                hatch_x = x1 - chamfer_px * 0.5 - hatch_index * 5.0 * centimetre
                hatch_length = rng.uniform(40.0, 110.0)
                ink.stroke([(hatch_x, group_row + hatch_index * 9), (hatch_x - 8, group_row + hatch_index * 9 + hatch_length)], 1.2 * centimetre, 0.4 * centimetre)

        # A short loose crack inside wide blocks.
        if block["width"] > 2.4:
            crack_x = x0 + block_width * rng.uniform(0.3, 0.7)
            crack_row = rng.uniform(DZONE * 0.9, DZONE * 2.2)
            ink.stroke(wobbly_line(rng, (crack_x, crack_row), (crack_x + rng.uniform(-40, 40), crack_row + rng.uniform(160, 420)), 5.0 * centimetre, 70.0),
                       1.8 * centimetre, 0.5 * centimetre)

        # Foot: dirt climbing the toe, a jagged drawn boundary; full strength low, a lighter step above it.
        for (level, scale) in ((150, 1.0), (255, 0.55)):
            spikes = max(3, int(block["width"] / 0.35))
            boundary = []
            for step in range(spikes * 2 + 1):
                t = step / (spikes * 2)
                base_height = (0.16 + 0.55 * block["toe"]) * scale
                spike = (rng.uniform(0.05, 0.22) if step % 2 == 1 else rng.uniform(-0.03, 0.04)) * scale
                boundary.append((x0 + block_width * t, foot_y(base_height + spike)))
            foot.polygon([(x0, DRAWN_H)] + boundary + [(x1, DRAWN_H)], level)

    # Boulders: their own lighter cap, dark underside and an ink outline over the top.
    for (centre, half_width, boulder_height, protrusion) in BOULDERS:
        centre_px = centre * DPXM
        outline = []
        for step in range(13):
            angle = math.pi * step / 12
            outline.append((centre_px - math.cos(angle) * half_width * DPXM * rng.uniform(0.92, 1.05),
                            foot_y(math.sin(angle) * boulder_height * rng.uniform(0.9, 1.05))))
        tone.polygon(outline, 128 + int(protrusion * 40))
        foot.polygon([(x, min(DRAWN_H - 1, y + boulder_height * DPXM * 0.55)) for (x, y) in outline] + [(outline[-1][0], DRAWN_H), (outline[0][0], DRAWN_H)], 255)
        ink.stroke(outline[1:9], 1.2 * centimetre, 2.6 * centimetre)

    tone_image = tone.image.filter(ImageFilter.GaussianBlur(0.8))
    ink_image = ink.downsampled()
    lip_image = lip.image.filter(ImageFilter.GaussianBlur(1.2))
    foot_image = foot.image.filter(ImageFilter.GaussianBlur(1.2))
    return Image.merge("RGBA", (tone_image, ink_image, lip_image, foot_image))


# ---------------------------------------------------------------- preview: the wall rectified for one height
def rectified_preview(drawn, height_map, wall_height_m, pixels_per_metre=110):
    zone = min(2.0, 0.3 * wall_height_m)
    u_scale = min(1.0, max(0.75, wall_height_m / 4.0))
    length_m = MAP_M * u_scale * 1.5
    out_w, out_h = int(length_m * pixels_per_metre), int(wall_height_m * pixels_per_metre)
    xs = (np.arange(out_w) + 0.5) / pixels_per_metre
    ys = (np.arange(out_h) + 0.5) / pixels_per_metre  # metres below the rim
    u = ((xs / u_scale) / MAP_M) % 1.0
    above_foot = wall_height_m - ys
    row01 = np.where(ys <= zone, 0.25 * ys / zone,
                     np.where(above_foot <= zone, 0.75 + 0.25 * (zone - above_foot) / zone,
                              0.25 + 0.5 * ((wall_height_m - zone) - above_foot) / max(wall_height_m - 2 * zone, 1e-3)))
    atlas = np.asarray(drawn).astype(np.float64) / 255.0
    px = (u * DRAWN_W).astype(int).clip(0, DRAWN_W - 1)
    py = (row01 * DRAWN_H).astype(int).clip(0, DRAWN_H - 1)
    sample = atlas[py[:, None], px[None, :]]
    face = np.array([0.52, 0.47, 0.40])
    lip_colour = np.array([0.66, 0.62, 0.54])
    foot_colour = np.array([0.22, 0.19, 0.16])
    ink_colour = np.array([0.10, 0.08, 0.07])
    colour = face[None, None, :] * (sample[..., 0:1] / 0.5)
    colour = colour * (1 - sample[..., 2:3]) + lip_colour * sample[..., 2:3]
    colour = colour * (1 - sample[..., 3:4]) + foot_colour * sample[..., 3:4]
    colour = colour * (1 - sample[..., 1:2]) + ink_colour * sample[..., 1:2]
    # light flank shading from the relief so the preview shows the block steps
    relief = height_map[(py // DRAWN_SCALE)[:, None], (px // DRAWN_SCALE)[None, :]]
    slope = np.gradient(relief, axis=1) * pixels_per_metre
    colour = colour * np.clip(1.0 - 0.10 * slope, 0.8, 1.2)[..., None]
    return Image.fromarray((np.clip(colour, 0, 1) * 255).astype(np.uint8))


def main():
    os.makedirs(OUT_PREV, exist_ok=True)
    height_map = build_height_map()
    low_passed = blur_wrapped(height_map, 0.16 * PXM, 0.10 * PXM)
    low_passed[0, :] = 0.0
    Image.fromarray((np.clip(low_passed, 0, 1) * 65535).astype(np.uint16)).save(os.path.join(OUT_TEX, "RockRelief_HeightLow.png"))
    drawn = build_drawn_atlas()
    drawn.save(os.path.join(OUT_TEX, "CliffFormation_Drawn.png"))

    previews = [rectified_preview(drawn, low_passed, wall_height) for wall_height in (3.2, 6.0)]
    sheet = Image.new("RGB", (max(p.size[0] for p in previews), sum(p.size[1] for p in previews) + 10), (30, 30, 30))
    offset = 0
    for preview in previews:
        sheet.paste(preview, (0, offset))
        offset += preview.size[1] + 10
    sheet.save(os.path.join(OUT_PREV, "formation_preview.png"))
    relief_preview = Image.fromarray((np.clip(low_passed, 0, 1) * 255).astype(np.uint8)).resize((1024, 512))
    relief_preview.save(os.path.join(OUT_PREV, "formation_relief.png"))
    print("face mean", float(low_passed[256:768].mean()), "bottom row mean", float(low_passed[-1].mean()), "max", float(low_passed.max()))


if __name__ == "__main__":
    main()
