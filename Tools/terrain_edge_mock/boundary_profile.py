"""Luminance profiles across each judged texture boundary, reference against capture.

A painted boundary is a smooth ramp; ink lines, wall ribbons and cobble edges show as sharp steps. For every line the
tool counts steps (luminance change over 2 samples above STEP_THRESHOLD) in both images and plots them. Pass = the
capture has no more steps than the reference on that line.

Run: python Tools/terrain_edge_mock/boundary_profile.py <N> <capture.png> <label>
Writes profile_edgesN_<label>.png next to the capture and prints the step counts.
"""
import os
import sys

import numpy
from PIL import Image, ImageDraw

from recreation_compare import FRAME_HEIGHT, FRAME_WIDTH, REFERENCE_FOLDER, load_font

# (name, start xy, end xy) in the 2000 x 1125 frame; each line runs from the upper surface across the boundary.
PROFILE_LINES = {
    1: [("rim_a", (1150, 390), (1150, 560)), ("rim_b", (1300, 390), (1300, 560)), ("rim_c", (1450, 390), (1450, 560)),
        ("foot_a", (800, 620), (800, 860)), ("foot_b", (1000, 620), (1000, 860)), ("foot_c", (1200, 620), (1200, 860))],
    2: [("rim_a", (1350, 60), (1350, 300)), ("rim_b", (1500, 60), (1500, 300)), ("rim_c", (1650, 60), (1650, 300))],
    3: [("sand_a", (1380, 300), (1580, 460)), ("sand_b", (1450, 250), (1640, 380)), ("sand_c", (1290, 400), (1450, 540))],
}
SAMPLE_COUNT = 200
STEP_THRESHOLD = 0.08
PLOT_WIDTH = 600
PLOT_HEIGHT = 160


def frame_luminance(path):
    image = Image.open(path).convert("RGB").resize((FRAME_WIDTH, FRAME_HEIGHT), Image.LANCZOS)
    rgb = numpy.asarray(image, numpy.float32) / 255.0
    return rgb[..., 0] * 0.2126 + rgb[..., 1] * 0.7152 + rgb[..., 2] * 0.0722


def sample_line(luminance, start, end):
    along = numpy.linspace(0.0, 1.0, SAMPLE_COUNT)
    direction = numpy.array(end, numpy.float32) - numpy.array(start, numpy.float32)
    across = numpy.array([-direction[1], direction[0]]) / max(numpy.linalg.norm(direction), 1e-6)
    values = numpy.zeros(SAMPLE_COUNT, numpy.float32)
    # Average three parallel pixels so single-pixel noise in the fill does not count as a step.
    for offset in (-1.0, 0.0, 1.0):
        sample_x = numpy.clip(start[0] + direction[0] * along + across[0] * offset, 0, FRAME_WIDTH - 1).astype(int)
        sample_y = numpy.clip(start[1] + direction[1] * along + across[1] * offset, 0, FRAME_HEIGHT - 1).astype(int)
        values += luminance[sample_y, sample_x]
    return values / 3.0


def count_steps(values):
    change = numpy.abs(values[2:] - values[:-2])
    above = change > STEP_THRESHOLD
    # Consecutive samples above threshold are one step.
    return int(numpy.count_nonzero(above[1:] & ~above[:-1]) + (1 if above[0] else 0))


def draw_plot(reference_values, capture_values, title):
    plot = Image.new("RGB", (PLOT_WIDTH, PLOT_HEIGHT + 24), (28, 28, 28))
    draw = ImageDraw.Draw(plot)
    draw.text((6, 4), title, fill=(220, 220, 220), font=load_font(14))
    for values, colour in ((reference_values, (240, 170, 40)), (capture_values, (90, 200, 255))):
        points = [(index * (PLOT_WIDTH - 1) / (SAMPLE_COUNT - 1), 24 + PLOT_HEIGHT * (1.0 - value)) for index, value in enumerate(values)]
        draw.line(points, fill=colour, width=2)
    return plot


def boundary_step_counts(scene_number, reference_luminance, capture_luminance):
    step_counts = {}
    for line_name, start, end in PROFILE_LINES.get(scene_number, []):
        reference_steps = count_steps(sample_line(reference_luminance, start, end))
        capture_steps = count_steps(sample_line(capture_luminance, start, end))
        step_counts[line_name] = (reference_steps, capture_steps)
    return step_counts


def main():
    if len(sys.argv) != 4:
        print(__doc__)
        sys.exit(2)
    scene_number = int(sys.argv[1])
    capture_path = sys.argv[2]
    label = sys.argv[3]
    reference_luminance = frame_luminance(os.path.join(REFERENCE_FOLDER, "Edges%d.png" % scene_number))
    capture_luminance = frame_luminance(capture_path)
    plots = []
    extra_step_total = 0
    for line_name, start, end in PROFILE_LINES[scene_number]:
        reference_values = sample_line(reference_luminance, start, end)
        capture_values = sample_line(capture_luminance, start, end)
        reference_steps = count_steps(reference_values)
        capture_steps = count_steps(capture_values)
        extra_step_total += max(0, capture_steps - reference_steps)
        verdict = "PASS" if capture_steps <= reference_steps else "FAIL"
        print("Edges%d %-7s steps reference %d capture %d  %s" % (scene_number, line_name, reference_steps, capture_steps, verdict))
        plots.append(draw_plot(reference_values, capture_values,
                               "%s  ref(orange) %d steps | capture(blue) %d steps  %s" % (line_name, reference_steps, capture_steps, verdict)))
    sheet = Image.new("RGB", (PLOT_WIDTH, sum(plot.height for plot in plots)), (20, 20, 20))
    offset_y = 0
    for plot in plots:
        sheet.paste(plot, (0, offset_y))
        offset_y += plot.height
    output_path = os.path.join(os.path.dirname(os.path.abspath(capture_path)), "profile_edges%d_%s.png" % (scene_number, label))
    sheet.save(output_path)
    print("extra steps over reference: %d -> %s" % (extra_step_total, output_path))


if __name__ == "__main__":
    main()
