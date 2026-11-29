"""Judge a Movable Cliffs recreation capture against its reference.

Writes, next to the capture:
  sheet_edgesN_<label>.png    reference left, capture right
  overlay_edgesN_<label>.png  reference and capture blended 50/50 at 2000 x 1125, with a 100 px grid and the
                              reference's rim / foot / shore lines traced by eye (yellow) for judging silhouettes
and prints the mean sRGB luminance (0-1) of each named region in both images.

The traced lines are judged-by-eye coordinates in the 2000 x 1125 frame, never pixels lifted from the reference.

Run: python Tools/terrain_edge_mock/recreation_compare.py <N> <capture.png> <label>
"""
import os
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFont

FRAME_WIDTH = 2000
FRAME_HEIGHT = 1125
REFERENCE_FOLDER = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "_Vault", "Tasks", "References")

# Lines traced by eye from Edges1-3.png on a 100 px grid (2000 x 1125 frame).
REFERENCE_LINES = {
    1: {
        "rim": [(0, 262), (300, 272), (520, 262), (700, 240), (760, 250), (770, 300), (860, 330), (940, 395), (990, 430),
                (1080, 455), (1200, 472), (1400, 482), (1600, 488), (1800, 492), (2000, 497)],
        "foot": [(0, 700), (150, 690), (300, 715), (500, 690), (700, 662), (880, 660), (1000, 700), (1100, 755), (1200, 785),
                 (1400, 815), (1550, 850), (1700, 845), (1850, 870), (2000, 895)],
    },
    2: {
        "rim": [(1228, 0), (1236, 110), (1290, 175), (1300, 235), (1390, 205), (1500, 250), (1560, 222), (1700, 238),
                (1790, 285), (1835, 300)],
        "foot": [(1300, 330), (1380, 380), (1460, 435), (1560, 458), (1680, 448), (1780, 405), (1840, 330)],
        "bank": [(505, 0), (480, 120), (420, 230), (330, 320), (240, 400), (170, 500), (110, 620), (40, 720), (0, 790)],
    },
    3: {
        "sand": [(860, 0), (780, 80), (700, 130), (690, 250), (625, 330), (600, 420), (610, 490), (800, 488), (1000, 480),
                 (1300, 470), (1450, 430), (1550, 350), (1600, 280), (1500, 200), (1450, 120), (1400, 0)],
        "foam": [(580, 560), (800, 585), (1000, 570), (1200, 580), (1400, 560), (1600, 470), (1800, 455), (2000, 450)],
        "shelf": [(880, 610), (1000, 600), (1500, 565), (1700, 600), (1830, 720), (1840, 860), (1300, 885), (900, 870), (870, 740)],
        "needles": [(1440, 0), (1500, 100), (1600, 200), (1700, 300), (2000, 335)],
    },
}

# Regions (x0, y0, x1, y1) chosen on plain ground in the reference, away from characters and props.
# Edges2 "face" moved in round 9 to a patch that is wall in both images (the old box measured a pine in front of the wall).
REGIONS = {
    1: {"top_snow": (1100, 320, 1500, 420), "top_left": (100, 120, 500, 220), "face": (300, 400, 700, 600),
        "lower": (1400, 950, 1900, 1080)},
    2: {"ground": (300, 850, 700, 1100), "ground_left": (20, 300, 150, 600), "face": (1420, 300, 1520, 400),
        "outcrop_top": (1320, 20, 1450, 150)},
    3: {"sand": (750, 380, 1250, 470), "wet_band": (700, 505, 950, 555), "shelf": (1050, 700, 1450, 850),
        "water": (1500, 950, 1900, 1100)},
}


# Regions measured on wall pixels only: the capture side reads <capture>_notrees.png (same camera, Trees root hidden) when it
# exists, since pines in front of the Edges2 face leaked into every face box (round 10). The reference box is tree-free.
WALL_ONLY_REGIONS = {2: {"face"}}


def luminance(rgb):
    return (0.2126 * rgb[..., 0] + 0.7152 * rgb[..., 1] + 0.0722 * rgb[..., 2]) / 255.0


def load_font(size):
    try:
        return ImageFont.truetype("arial.ttf", size)
    except OSError:
        return ImageFont.load_default()


def build_sheet(reference, capture, title, capture_label):
    panel_width = 990
    panel_height = int(panel_width * FRAME_HEIGHT / FRAME_WIDTH)
    gutter = 8
    title_height = 38
    label_height = 30
    sheet = Image.new("RGB", (panel_width * 2 + gutter * 3, title_height + panel_height + label_height + gutter), (30, 30, 30))
    draw = ImageDraw.Draw(sheet)
    font = load_font(16)
    draw.text((gutter, 10), title, fill=(235, 235, 235), font=font)
    for panel_index, (image, text, label_colour, text_colour) in enumerate([
            (reference, "REFERENCE", (200, 140, 20), (20, 20, 20)),
            (capture, capture_label, (45, 45, 45), (235, 235, 235))]):
        left = gutter + panel_index * (panel_width + gutter)
        sheet.paste(image.resize((panel_width, panel_height), Image.LANCZOS), (left, title_height))
        draw.rectangle([left, title_height + panel_height, left + panel_width, title_height + panel_height + label_height], fill=label_colour)
        draw.text((left + 6, title_height + panel_height + 6), text, fill=text_colour, font=font)
    return sheet


def build_overlay(reference, capture, reference_number):
    overlay = Image.blend(reference, capture, 0.5)
    draw = ImageDraw.Draw(overlay)
    font = load_font(18)
    for grid_x in range(0, FRAME_WIDTH + 1, 100):
        draw.line([(grid_x, 0), (grid_x, FRAME_HEIGHT)], fill=(255, 90, 90), width=1)
        draw.text((grid_x + 3, 3), str(grid_x), fill=(255, 255, 0), font=font)
    for grid_y in range(0, FRAME_HEIGHT + 1, 100):
        draw.line([(0, grid_y), (FRAME_WIDTH, grid_y)], fill=(255, 90, 90), width=1)
        draw.text((3, grid_y + 3), str(grid_y), fill=(255, 255, 0), font=font)
    for line_name, points in REFERENCE_LINES[reference_number].items():
        draw.line(points, fill=(255, 230, 0), width=4)
        draw.text((points[0][0] + 6, points[0][1] + 6), "ref " + line_name, fill=(255, 230, 0), font=font)
    return overlay


def main():
    if len(sys.argv) != 4:
        print(__doc__)
        sys.exit(2)
    reference_number = int(sys.argv[1])
    capture_path = sys.argv[2]
    label = sys.argv[3]
    reference = Image.open(os.path.join(REFERENCE_FOLDER, "Edges%d.png" % reference_number)).convert("RGB").resize((FRAME_WIDTH, FRAME_HEIGHT), Image.LANCZOS)
    capture = Image.open(capture_path).convert("RGB").resize((FRAME_WIDTH, FRAME_HEIGHT), Image.LANCZOS)
    output_folder = os.path.dirname(os.path.abspath(capture_path))

    sheet = build_sheet(reference, capture, "Edges%d look %s" % (reference_number, label), "Edges%d_%s" % (reference_number, label))
    sheet.save(os.path.join(output_folder, "sheet_edges%d_%s.png" % (reference_number, label)))
    build_overlay(reference, capture, reference_number).save(os.path.join(output_folder, "overlay_edges%d_%s.png" % (reference_number, label)))

    reference_pixels = np.asarray(reference, dtype=np.float64)
    capture_pixels = np.asarray(capture, dtype=np.float64)
    no_trees_path = os.path.splitext(capture_path)[0] + "_notrees.png"
    no_trees_pixels = None
    if os.path.exists(no_trees_path):
        no_trees_pixels = np.asarray(Image.open(no_trees_path).convert("RGB").resize((FRAME_WIDTH, FRAME_HEIGHT), Image.LANCZOS), dtype=np.float64)
    print("Edges%d %s  region: capture / reference (sRGB luminance 0-1; spread = p90-p10)" % (reference_number, label))
    for region_name, (left, top, right, bottom) in REGIONS[reference_number].items():
        wall_only = region_name in WALL_ONLY_REGIONS.get(reference_number, set())
        region_source = no_trees_pixels if wall_only and no_trees_pixels is not None else capture_pixels
        if wall_only:
            region_name = region_name + ("(wall)" if no_trees_pixels is not None else "(TREES IN)")
        capture_luminance = luminance(region_source[top:bottom, left:right])
        reference_luminance = luminance(reference_pixels[top:bottom, left:right])
        capture_mean_rgb = region_source[top:bottom, left:right].reshape(-1, 3).mean(axis=0)
        reference_mean_rgb = reference_pixels[top:bottom, left:right].reshape(-1, 3).mean(axis=0)
        print("  %-12s %.3f / %.3f   spread %.3f / %.3f   rgb (%d,%d,%d) / (%d,%d,%d)" % (
            region_name, capture_luminance.mean(), reference_luminance.mean(),
            np.percentile(capture_luminance, 90) - np.percentile(capture_luminance, 10),
            np.percentile(reference_luminance, 90) - np.percentile(reference_luminance, 10),
            capture_mean_rgb[0], capture_mean_rgb[1], capture_mean_rgb[2],
            reference_mean_rgb[0], reference_mean_rgb[1], reference_mean_rgb[2]))


if __name__ == "__main__":
    main()
