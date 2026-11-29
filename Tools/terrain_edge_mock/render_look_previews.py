"""Render look zone and outline previews over the owner reference images."""
import json
import os
import sys

from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from recreation_compare import load_font  # noqa: E402

REPO_ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
REFERENCE_DIR = os.path.join(REPO_ROOT, "Assets", "_Vault", "Tasks", "References")
PREVIEW_DIR = os.path.join(HERE, "previews")
FRAME_SIZE = (2000, 1125)
LINE_WIDTH = 3

REFERENCE_FILES = {
    "Edges1": "Edges1.png",
    "Edges2": "Edges2.png",
    "Edges3": "Edges3.png",
    "WideWorld": "wide-world.jpg",
}
ZONE_COLORS = [
    (255, 64, 64), (64, 200, 255), (80, 255, 80), (255, 160, 0),
    (200, 100, 255), (255, 255, 0), (0, 255, 200), (255, 90, 180),
    (160, 255, 0), (255, 255, 255),
]
RIM_COLOR = (255, 220, 0)
FOOT_COLOR = (255, 0, 255)


def load_json(file_name):
    path = os.path.join(HERE, file_name)
    if not os.path.exists(path):
        print("missing " + path)
        return {}
    with open(path, "r", encoding="utf-8") as handle:
        return json.load(handle)


def load_reference(scene):
    path = os.path.join(REFERENCE_DIR, REFERENCE_FILES[scene])
    if not os.path.exists(path):
        print("missing reference " + path)
        return None
    return Image.open(path).convert("RGB").resize(FRAME_SIZE, Image.LANCZOS)


def draw_tag(draw, text, left, top, color, font):
    box = draw.textbbox((0, 0), text, font=font)
    text_width = box[2] - box[0]
    text_height = box[3] - box[1]
    tag_top = max(0, top - text_height - 8)
    draw.rectangle([left, tag_top, left + text_width + 10, tag_top + text_height + 8], fill=color)
    draw.text((left + 5, tag_top + 2 - box[1]), text, fill=(0, 0, 0), font=font)


def render_zones(scene, zones):
    image = load_reference(scene)
    if image is None:
        return None
    draw = ImageDraw.Draw(image)
    font = load_font(22)
    for index, (zone_name, rect) in enumerate(zones.items()):
        color = ZONE_COLORS[index % len(ZONE_COLORS)]
        left, top, width, height = rect
        draw.rectangle([left, top, left + width, top + height], outline=color, width=LINE_WIDTH)
        draw_tag(draw, zone_name, left, top, color, font)
    return image


def render_outlines(scene, outlines):
    image = load_reference(scene)
    if image is None:
        return None
    draw = ImageDraw.Draw(image)
    for key, color in (("rim", RIM_COLOR), ("foot", FOOT_COLOR)):
        for polyline in outlines.get(key, []):
            points = [(point[0], point[1]) for point in polyline]
            if len(points) >= 2:
                draw.line(points, fill=color, width=LINE_WIDTH, joint="curve")
    font = load_font(18)
    draw.rectangle([8, 8, 150, 62], fill=(0, 0, 0))
    draw.text((16, 12), "rim", fill=RIM_COLOR, font=font)
    draw.text((16, 34), "foot", fill=FOOT_COLOR, font=font)
    return image


def main():
    os.makedirs(PREVIEW_DIR, exist_ok=True)
    zones_by_scene = load_json("look_zones.json")
    outlines_by_scene = load_json("look_outlines.json")
    written = []
    for scene in REFERENCE_FILES:
        if scene in zones_by_scene:
            image = render_zones(scene, zones_by_scene[scene])
            if image is not None:
                path = os.path.join(PREVIEW_DIR, "look_zones_" + scene + ".png")
                image.save(path)
                written.append(path)
        if scene in outlines_by_scene:
            image = render_outlines(scene, outlines_by_scene[scene])
            if image is not None:
                path = os.path.join(PREVIEW_DIR, "look_outlines_" + scene + ".png")
                image.save(path)
                written.append(path)
    for path in written:
        print("wrote " + path)


if __name__ == "__main__":
    main()
