"""Save 2x crops of each rim, foot and shore of a recreation capture, reference beside capture.

Writes crop_edgesN_<region>_<label>.png next to the capture. Boxes are (x0, y0, x1, y1) in the 2000 x 1125 frame,
picked by eye on the edges that the look rounds judge (rims, feet, banks, the Edges3 sand edge, shore and shelf).

Run: python Tools/terrain_edge_mock/recreation_crops.py <N> <capture.png> <label>
"""
import os
import sys

from PIL import Image, ImageDraw

from recreation_compare import FRAME_HEIGHT, FRAME_WIDTH, REFERENCE_FOLDER, load_font

CROP_BOXES = {
    1: {"rim_left": (250, 180, 800, 480), "rim_right": (1000, 380, 1600, 560), "foot": (700, 600, 1300, 880),
        "tjunction": (600, 0, 1050, 350)},
    2: {"rim": (1200, 0, 1850, 330), "foot": (1280, 280, 1900, 500), "bank": (0, 200, 600, 700)},
    3: {"sand_left": (560, 150, 1000, 600), "sand_right": (1200, 250, 1700, 620), "shelf": (850, 500, 1500, 900)},
}
CROP_SCALE = 2


def crop_frame(image, box):
    frame = image.convert("RGB").resize((FRAME_WIDTH, FRAME_HEIGHT), Image.LANCZOS)
    x0, y0, x1, y1 = box
    region = frame.crop(box)
    return region.resize(((x1 - x0) * CROP_SCALE, (y1 - y0) * CROP_SCALE), Image.LANCZOS)


def build_pair(reference_crop, capture_crop, title):
    gutter = 8
    title_height = 32
    width = reference_crop.width * 2 + gutter * 3
    height = reference_crop.height + title_height + gutter
    pair = Image.new("RGB", (width, height), (30, 30, 30))
    pair.paste(reference_crop, (gutter, title_height))
    pair.paste(capture_crop, (reference_crop.width + gutter * 2, title_height))
    ImageDraw.Draw(pair).text((gutter, 6), title, fill=(230, 230, 230), font=load_font(20))
    return pair


def main():
    if len(sys.argv) != 4:
        print(__doc__)
        sys.exit(2)
    scene_number = int(sys.argv[1])
    capture_path = sys.argv[2]
    label = sys.argv[3]
    reference = Image.open(os.path.join(REFERENCE_FOLDER, "Edges%d.png" % scene_number))
    capture = Image.open(capture_path)
    output_folder = os.path.dirname(os.path.abspath(capture_path))
    for region_name, box in CROP_BOXES[scene_number].items():
        pair = build_pair(crop_frame(reference, box), crop_frame(capture, box),
                          "Edges%d %s  reference | %s" % (scene_number, region_name, label))
        output_path = os.path.join(output_folder, "crop_edges%d_%s_%s.png" % (scene_number, region_name, label))
        pair.save(output_path)
        print(output_path)


if __name__ == "__main__":
    main()
