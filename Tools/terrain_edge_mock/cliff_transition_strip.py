"""Drawn transition strips for cliff walls (Painted/CliffTransitionStrip, mesh from TerrainCliffTransitionStripBuilder).

One RGBA atlas 4096 x 1024, tiling along u over 8 metres:
  top half    = FOOT SKIRT: image top is the wall side, the drawn edge into the lower ground is toward the image middle.
  bottom half = RIM LIP:    image middle is the rim, the drawn edge under the top's grass is toward the image bottom.
  R = tone (0.5 = the strip's base colour), G = ink, A = cutout (the ground fill shows where A = 0).

The edges are drawn shapes that follow the wall: lobes, tongues and grass bites with broken ink and blade ticks, never a grid
and never per-pixel noise. Deterministic. numpy + PIL only. No reference pixel enters the output.

Run:  python cliff_transition_strip.py     writes the texture + previews/transition_strip_preview.png
"""
import math
import os
import random

from PIL import Image, ImageDraw, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
OUT_TEX = os.path.join(REPO, "Assets", "PaintedGround", "Textures", "Cliffs", "CliffTransition_Drawn.png")
OUT_PREV = os.path.join(HERE, "previews")

WIDTH, HEIGHT = 4096, 1024
HALF = HEIGHT // 2
METRES_ALONG = 8.0
PX_PER_METRE = WIDTH / METRES_ALONG
SUPERSAMPLE = 2
CM = PX_PER_METRE / 100.0


class Layer:
    def __init__(self, background=0):
        self.image = Image.new("L", (WIDTH * SUPERSAMPLE, HEIGHT * SUPERSAMPLE), background)
        self.draw = ImageDraw.Draw(self.image)

    def polygon(self, points, value):
        for wrap in (-WIDTH, 0, WIDTH):
            self.draw.polygon([((x + wrap) * SUPERSAMPLE, y * SUPERSAMPLE) for (x, y) in points], fill=value)

    def ellipse(self, centre_x, centre_y, radius_x, radius_y, value):
        for wrap in (-WIDTH, 0, WIDTH):
            self.draw.ellipse([(centre_x + wrap - radius_x) * SUPERSAMPLE, (centre_y - radius_y) * SUPERSAMPLE,
                               (centre_x + wrap + radius_x) * SUPERSAMPLE, (centre_y + radius_y) * SUPERSAMPLE], fill=value)

    def stroke(self, points, width_start, width_end, value=255):
        count = len(points)
        for wrap in (-WIDTH, 0, WIDTH):
            for index in range(count - 1):
                (x0, y0), (x1, y1) = points[index], points[index + 1]
                steps = max(2, int(math.hypot(x1 - x0, y1 - y0) * SUPERSAMPLE / 1.5))
                for step in range(steps + 1):
                    t = step / steps
                    overall = (index + t) / max(1, count - 1)
                    radius = 0.5 * SUPERSAMPLE * (width_start + (width_end - width_start) * overall)
                    cx = (x0 + (x1 - x0) * t + wrap) * SUPERSAMPLE
                    cy = (y0 + (y1 - y0) * t) * SUPERSAMPLE
                    self.draw.ellipse([cx - radius, cy - radius, cx + radius, cy + radius], fill=value)

    def finished(self, blur=0.0):
        image = self.image.resize((WIDTH, HEIGHT), Image.LANCZOS)
        return image.filter(ImageFilter.GaussianBlur(blur)) if blur > 0 else image


def lobed_boundary(rng, base_row, lobe_px, tongue_px, bite_px, toward_sign):
    """A drawn edge along u: slow lobes, pointed tongues past the edge and rounded bites back into it.
    toward_sign = +1 when larger rows are 'outward' (the direction tongues point)."""
    phases = [rng.uniform(0, 2 * math.pi) for _ in range(3)]
    points = []
    x = 0.0
    while x < WIDTH:
        u = x / WIDTH
        lobe = (math.sin(2 * math.pi * 2 * u + phases[0]) * 0.55 + math.sin(2 * math.pi * 5 * u + phases[1]) * 0.30
                + math.sin(2 * math.pi * 9 * u + phases[2]) * 0.15) * lobe_px
        row = base_row + lobe
        feature = rng.random()
        if feature < 0.28:
            # tongue: a pointed spike outward, slightly bent
            width = rng.uniform(10, 26) * CM
            length = rng.uniform(0.45, 1.0) * tongue_px
            bend = rng.uniform(-0.3, 0.3) * width
            points.append((x, row))
            points.append((x + width * 0.5 + bend, row + toward_sign * length))
            points.append((x + width, row))
            x += width + rng.uniform(4, 16) * CM
        elif feature < 0.62:
            # bite: a rounded scallop back toward the rock, where a clump of the ground fill overlaps it
            width = rng.uniform(22, 55) * CM
            depth = rng.uniform(0.4, 1.0) * bite_px
            for step in range(7):
                t = step / 6
                points.append((x + width * t, row - toward_sign * depth * math.sin(math.pi * t)))
            x += width + rng.uniform(3, 12) * CM
        else:
            points.append((x, row + rng.uniform(-4, 4)))
            x += rng.uniform(14, 34) * CM
    # Close the wrap: the edge ends at the row it started on.
    points = [point for point in points if point[0] < WIDTH - 20 * CM]
    points.append((WIDTH, points[0][1]))
    return points


def blade_ticks(rng, ink, alpha, boundary, toward_sign, coverage, length_cm):
    """Grass blade ticks drawn over the edge, in small fans, pointing 'toward_sign' rows."""
    index = 0
    while index < len(boundary) - 1:
        if rng.random() < coverage:
            (x, y) = boundary[index]
            for blade in range(rng.randint(2, 4)):
                blade_x = x + blade * rng.uniform(2.5, 4.5) * CM
                blade_length = rng.uniform(length_cm[0], length_cm[1]) * CM
                lean = rng.uniform(-0.45, 0.45) * blade_length
                points = [(blade_x, y - toward_sign * 0.15 * blade_length), (blade_x + lean * 0.4, y + toward_sign * blade_length * 0.5),
                          (blade_x + lean, y + toward_sign * blade_length)]
                ink.stroke(points, 2.2 * CM, 0.5 * CM)
                alpha.stroke(points, 2.6 * CM, 0.9 * CM)
        index += rng.randint(1, 3)


def broken_outline(rng, ink, boundary, keep, width_cm):
    run = []
    for point in boundary:
        if rng.random() < keep:
            run.append(point)
        else:
            if len(run) >= 2:
                ink.stroke(run, width_cm[0] * CM, width_cm[1] * CM)
            run = []
    if len(run) >= 2:
        ink.stroke(run, width_cm[0] * CM, width_cm[1] * CM)


def build():
    rng = random.Random(23)
    tone = Layer(128)
    ink = Layer(0)
    alpha = Layer(0)

    # ------------------------------------------------------------ foot skirt (rows 0 .. HALF)
    foot_edge = lobed_boundary(rng, HALF * 0.70, HALF * 0.10, HALF * 0.20, HALF * 0.14, +1)
    foot_edge = [(x, min(HALF * 0.97, max(HALF * 0.4, y))) for (x, y) in foot_edge]
    # The top edge lies on the wall face: small rock chips, so the skirt does not start on a ruled line.
    top_edge = []
    x = 0.0
    while x < WIDTH:
        top_edge.append((x, rng.uniform(0.0, 0.035) * HALF))
        top_edge.append((x + rng.uniform(6, 14) * CM, rng.uniform(0.04, 0.10) * HALF))
        x += rng.uniform(16, 40) * CM
    top_edge = [point for point in top_edge if point[0] < WIDTH - 20 * CM] + [(WIDTH, top_edge[0][1])]
    alpha.polygon(top_edge + list(reversed(foot_edge)), 255)

    # No darker band against the wall: the skirt is the wall's rock at the wall's own value (owner 2026-11-29).
    # The boundary is still rolled so the rest of the art keeps its shapes.
    shade_edge = lobed_boundary(rng, HALF * 0.30, HALF * 0.06, HALF * 0.08, HALF * 0.05, +1)
    tone.polygon([(0, 0), (WIDTH, 0)] + list(reversed(shade_edge)), 128)
    # Lighter worn patches and pebbles on the apron.
    for _ in range(26):
        centre_x = rng.uniform(0, WIDTH)
        centre_y = rng.uniform(HALF * 0.36, HALF * 0.66)
        tone.ellipse(centre_x, centre_y, rng.uniform(18, 60) * CM, rng.uniform(5, 12) * CM * 2, 142)
    for _ in range(22):
        centre_x = rng.uniform(0, WIDTH)
        centre_y = rng.uniform(HALF * 0.25, HALF * 0.66)
        radius_x = rng.uniform(3.0, 7.0) * CM
        radius_y = radius_x * rng.uniform(0.9, 1.3)
        tone.ellipse(centre_x, centre_y, radius_x, radius_y, 170)
        arc = [(centre_x - radius_x * math.cos(a), centre_y + radius_y * math.sin(a)) for a in [0.2 + 0.35 * k for k in range(8)]]
        ink.stroke(arc, 1.2 * CM, 0.5 * CM)
    # A few detached specks of dirt past the edge.
    for _ in range(16):
        centre_x = rng.uniform(0, WIDTH)
        centre_y = rng.uniform(HALF * 0.80, HALF * 0.95)
        alpha.ellipse(centre_x, centre_y, rng.uniform(2, 5) * CM, rng.uniform(2, 4) * CM * 2, 255)
    broken_outline(rng, ink, foot_edge, 0.62, (1.6, 0.7))
    blade_ticks(rng, ink, alpha, foot_edge, -1, 0.34, (6, 15))
    # Short earth hatches inside the edge.
    for _ in range(20):
        centre_x = rng.uniform(0, WIDTH)
        centre_y = rng.uniform(HALF * 0.40, HALF * 0.60)
        for hatch in range(rng.randint(2, 4)):
            start = (centre_x + hatch * 3.5 * CM, centre_y)
            ink.stroke([start, (start[0] + rng.uniform(-3, 3) * CM, start[1] + rng.uniform(6, 13) * CM)], 1.0 * CM, 0.4 * CM)

    # ------------------------------------------------------------ rim lip (rows HALF .. HEIGHT)
    lip_edge = lobed_boundary(rng, HALF + HALF * 0.58, HALF * 0.22, HALF * 0.16, HALF * 0.26, +1)
    lip_edge = [(x, min(HALF + HALF * 0.96, max(HALF + HALF * 0.12, y))) for (x, y) in lip_edge]
    alpha.polygon([(0, HALF), (WIDTH, HALF)] + list(reversed(lip_edge)), 255)
    # The rim's own lit edge, and a few worn darker patches behind it.
    tone.polygon([(0, HALF), (WIDTH, HALF), (WIDTH, HEIGHT)] + [(0, HEIGHT)], 128)
    for _ in range(22):
        tone.ellipse(rng.uniform(0, WIDTH), rng.uniform(HALF * 1.25, HALF * 1.6), rng.uniform(15, 50) * CM, rng.uniform(4, 9) * CM * 2, 114)
    # Rim contour, broken.
    rim_line = [(x, HALF + 5 + 4 * math.sin(x / 90.0)) for x in range(0, WIDTH + 1, 48)]
    broken_outline(rng, ink, rim_line, 0.25, (1.2, 0.6))
    # Small cracks running in from the rim.
    for _ in range(18):
        start_x = rng.uniform(0, WIDTH)
        length = rng.uniform(10, 30) * CM
        ink.stroke([(start_x, HALF + 6), (start_x + rng.uniform(-6, 6) * CM, HALF + 6 + length * 0.5), (start_x + rng.uniform(-10, 10) * CM, HALF + 6 + length)],
                   1.4 * CM, 0.4 * CM)
    # The top's grass hangs over the lip: dark hatched fringe along the drawn edge, blades pointing at the rim.
    broken_outline(rng, ink, lip_edge, 0.5, (1.5, 0.7))
    blade_ticks(rng, ink, alpha, lip_edge, -1, 0.55, (7, 18))

    atlas = Image.merge("RGBA", (tone.finished(0.6), ink.finished(), Image.new("L", (WIDTH, HEIGHT), 0), alpha.finished()))
    atlas.save(OUT_TEX)

    # Preview on stand-in colours: dark earth skirt over green, pale lip over dark top grass.
    os.makedirs(OUT_PREV, exist_ok=True)
    preview = Image.new("RGB", (WIDTH, HEIGHT))
    pixels_tone, pixels_ink, pixels_alpha = tone.finished(0.6).load(), ink.finished().load(), alpha.finished().load()
    out = preview.load()
    for y in range(HEIGHT):
        base = (64, 54, 46) if y < HALF else (150, 140, 122)
        under = (74, 82, 52) if y < HALF else (40, 54, 50)
        for x in range(WIDTH):
            if pixels_alpha[x, y] < 128:
                out[x, y] = under
                continue
            tone_scale = pixels_tone[x, y] / 128.0
            ink_weight = pixels_ink[x, y] / 255.0 * 0.9
            out[x, y] = tuple(int(base[c] * tone_scale * (1 - ink_weight) + 18 * ink_weight) for c in range(3))
    preview.resize((2048, 512), Image.LANCZOS).save(os.path.join(OUT_PREV, "transition_strip_preview.png"))


if __name__ == "__main__":
    build()
