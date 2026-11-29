"""Judge one World Look round: contact sheet, zone crops, thumbnails and metrics against the references.

Run: python Tools/terrain_edge_mock/look_round_report.py <roundNumber> [--folder <path>]
Round folder default: Assets/_Vault/Tasks/Captures/WorldLook_Round<NN>/ (Edges1..3_round<NN>.png, WideWorld_round<NN>.png,
optional outlines_round<NN>.json). Writes contact.png (panels only), crops.png (zone pairs), crops/, thumb_<scene>.png and metrics.json into that folder.
"""
import colorsys  # noqa: F401  (kept out of use; hue comes from PIL HSV)
import json
import math
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

import numpy
from PIL import Image, ImageDraw

import boundary_profile
from recreation_compare import FRAME_HEIGHT, FRAME_WIDTH, REFERENCE_FOLDER, load_font

REPO_ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
SCENE_NAMES = ["Edges1", "Edges2", "Edges3", "WideWorld"]
REFERENCE_FILE_NAMES = {"Edges1": "Edges1.png", "Edges2": "Edges2.png", "Edges3": "Edges3.png", "WideWorld": "wide-world.jpg"}
ZONES_PATH = os.path.join(HERE, "look_zones.json")
REFERENCE_OUTLINES_PATH = os.path.join(HERE, "look_outlines.json")

CONTACT_WIDTH = 2400
PANEL_WIDTH = 800
PANEL_HEIGHT = 450
THUMB_WIDTH = 500
CROP_CELL_WIDTH = 280
CROP_CELL_HEIGHT = 200
PAIRS_PER_LINE = 2
BACKGROUND_COLOUR = (24, 24, 24)
TEXT_COLOUR = (225, 225, 225)
REFERENCE_OUTLINE_COLOUR = (255, 220, 0)
OUR_OUTLINE_COLOUR = (0, 220, 255)
OUTLINE_SAMPLE_SPACING = 10.0
SATURATION_THRESHOLD_8BIT = 0.1 * 255.0


def fail(message):
    sys.stderr.write(message + "\n")
    sys.exit(1)


def load_json_if_present(path):
    if not os.path.exists(path):
        return None
    try:
        with open(path, "r", encoding="utf-8") as handle:
            return json.load(handle)
    except (OSError, ValueError):
        return None


def load_frame(path):
    image = Image.open(path).convert("RGB")
    if image.size != (FRAME_WIDTH, FRAME_HEIGHT):
        image = image.resize((FRAME_WIDTH, FRAME_HEIGHT), Image.LANCZOS)
    return image


def luminance_of_pixels(rgb_pixels):
    normalised = rgb_pixels.astype(numpy.float32) / 255.0
    return normalised[..., 0] * 0.2126 + normalised[..., 1] * 0.7152 + normalised[..., 2] * 0.0722


def fit_into(image, cell_width, cell_height):
    scale = min(cell_width / image.width, cell_height / image.height)
    return image.resize((max(1, int(round(image.width * scale))), max(1, int(round(image.height * scale)))), Image.LANCZOS)


SMALL_CROP_SHORT_SIDE = 120
ENLARGED_CROP_MIN_SHORT_SIDE = 240


def enlarge_small_crop(crop):
    short_side = min(crop.width, crop.height)
    if short_side >= SMALL_CROP_SHORT_SIDE or short_side <= 0:
        return crop
    factor = int(math.ceil(ENLARGED_CROP_MIN_SHORT_SIDE / short_side))
    return crop.resize((crop.width * factor, crop.height * factor), Image.LANCZOS)


def resample_polylines(polylines):
    samples = []
    for polyline in polylines or []:
        for index in range(len(polyline) - 1):
            start = numpy.array(polyline[index], numpy.float64)
            end = numpy.array(polyline[index + 1], numpy.float64)
            length = float(numpy.linalg.norm(end - start))
            count = max(1, int(math.ceil(length / OUTLINE_SAMPLE_SPACING)))
            for step in range(count):
                samples.append(start + (end - start) * (step / count))
        if len(polyline) >= 1:
            samples.append(numpy.array(polyline[-1], numpy.float64))
    if not samples:
        return numpy.zeros((0, 2), numpy.float64)
    return numpy.array(samples, numpy.float64)


def mean_nearest_distance(reference_samples, our_samples):
    if len(reference_samples) == 0 or len(our_samples) == 0:
        return None
    total = 0.0
    for start in range(0, len(reference_samples), 512):
        block = reference_samples[start:start + 512]
        differences = block[:, None, :] - our_samples[None, :, :]
        total += float(numpy.sqrt((differences ** 2).sum(axis=2)).min(axis=1).sum())
    return total / len(reference_samples)


OUTLINE_RELEVANCE_RADIUS = 150.0
OUTLINE_NON_KEY_FIELDS = ("closed",)


def nearest_distances(from_samples, to_samples):
    distances = []
    for start in range(0, len(from_samples), 512):
        block = from_samples[start:start + 512]
        differences = block[:, None, :] - to_samples[None, :, :]
        distances.append(numpy.sqrt((differences ** 2).sum(axis=2)).min(axis=1))
    return numpy.concatenate(distances)


def symmetric_outline_error(reference_samples, our_samples):
    """ours_to_ref only counts our samples inside the frame and within 150 px of the reference, so off-screen or unrelated geometry cannot inflate it."""
    if len(reference_samples) == 0 or len(our_samples) == 0:
        return None
    inside = (our_samples[:, 0] >= 0) & (our_samples[:, 0] < FRAME_WIDTH) & (our_samples[:, 1] >= 0) & (our_samples[:, 1] < FRAME_HEIGHT)
    our_inside = our_samples[inside]
    ref_to_ours = float(nearest_distances(reference_samples, our_samples).mean())
    ours_to_ref = None
    if len(our_inside):
        to_reference = nearest_distances(our_inside, reference_samples)
        relevant = to_reference[to_reference <= OUTLINE_RELEVANCE_RADIUS]
        if len(relevant):
            ours_to_ref = float(relevant.mean())
    candidates = [value for value in (ref_to_ours, ours_to_ref) if value is not None]
    return {"ref_to_ours": ref_to_ours, "ours_to_ref": ours_to_ref, "combined": max(candidates)}


def outline_error(reference_entry, our_entry):
    if reference_entry is None or our_entry is None:
        return None
    result = {}
    combined_reference = []
    combined_ours = []
    for group in reference_entry:
        if group in OUTLINE_NON_KEY_FIELDS:
            continue
        reference_samples = resample_polylines(reference_entry.get(group))
        our_samples = resample_polylines(our_entry.get(group))
        result[group] = symmetric_outline_error(reference_samples, our_samples)
        if len(reference_samples):
            combined_reference.append(reference_samples)
        if len(our_samples):
            combined_ours.append(our_samples)
    if combined_reference and combined_ours:
        result["combined"] = symmetric_outline_error(numpy.concatenate(combined_reference), numpy.concatenate(combined_ours))
    else:
        result["combined"] = None
    return result


def zone_statistics(image, zone_rectangle):
    left, top, width, height = [int(value) for value in zone_rectangle]
    crop = image.crop((left, top, left + width, top + height))
    luminance = luminance_of_pixels(numpy.asarray(crop))
    hsv = numpy.asarray(crop.convert("HSV")).reshape(-1, 3).astype(numpy.float64)
    coloured = hsv[hsv[:, 1] > SATURATION_THRESHOLD_8BIT]
    hue_mean = None
    if len(coloured):
        angles = coloured[:, 0] * (2.0 * math.pi / 255.0)
        hue_mean = math.degrees(math.atan2(float(numpy.sin(angles).mean()), float(numpy.cos(angles).mean()))) % 360.0
    return {"luminance_mean": float(luminance.mean()), "luminance_spread": float(luminance.std()), "hue_mean": hue_mean}


def draw_label(draw, position, text, size=16):
    draw.text(position, text, fill=TEXT_COLOUR, font=load_font(size))


def draw_outlines(image, outline_entry, colour, scale):
    if outline_entry is None:
        return
    draw = ImageDraw.Draw(image)
    for group in outline_entry:
        if group in OUTLINE_NON_KEY_FIELDS:
            continue
        for polyline in outline_entry.get(group) or []:
            if len(polyline) >= 2:
                draw.line([(point[0] * scale, point[1] * scale) for point in polyline], fill=colour, width=2)


def build_scene_row(scene_name, reference_image, our_image, reference_outlines, our_outlines, zone_rectangles):
    scale = PANEL_WIDTH / FRAME_WIDTH
    reference_panel = reference_image.resize((PANEL_WIDTH, PANEL_HEIGHT), Image.LANCZOS)
    ours_panel = our_image.resize((PANEL_WIDTH, PANEL_HEIGHT), Image.LANCZOS)
    outlined_panel = ours_panel.copy()
    draw_outlines(outlined_panel, reference_outlines, REFERENCE_OUTLINE_COLOUR, scale)
    draw_outlines(outlined_panel, our_outlines, OUR_OUTLINE_COLOUR, scale)

    header_height = 26
    zone_names = list(zone_rectangles.keys())
    zone_crop_pairs = []
    for zone_name in zone_names:
        left, top, width, height = [int(value) for value in zone_rectangles[zone_name]]
        box = (left, top, left + width, top + height)
        zone_crop_pairs.append((enlarge_small_crop(reference_image.crop(box)), enlarge_small_crop(our_image.crop(box))))
    cell_width = max([CROP_CELL_WIDTH] + [pair[0].width for pair in zone_crop_pairs])
    cell_height = max([CROP_CELL_HEIGHT] + [pair[0].height for pair in zone_crop_pairs])
    pairs_per_line = max(1, min(PAIRS_PER_LINE, CONTACT_WIDTH // (cell_width * 2 + 24)))
    pair_cell_width = CONTACT_WIDTH // pairs_per_line
    pair_cell_height = cell_height + 26
    pair_lines = int(math.ceil(len(zone_names) / pairs_per_line)) if zone_names else 0
    row = Image.new("RGB", (CONTACT_WIDTH, header_height + PANEL_HEIGHT), BACKGROUND_COLOUR)
    draw = ImageDraw.Draw(row)
    panel_labels = [scene_name + " reference", "ours", "ours + outlines (yellow ref, cyan ours)"]
    for index, (panel, label) in enumerate(zip((reference_panel, ours_panel, outlined_panel), panel_labels)):
        draw_label(draw, (index * PANEL_WIDTH + 8, 4), label, 16)
        row.paste(panel, (index * PANEL_WIDTH, header_height))
    if not zone_names:
        return row, None
    crops_header_height = 30
    crops_row = Image.new("RGB", (CONTACT_WIDTH, crops_header_height + pair_lines * pair_cell_height), BACKGROUND_COLOUR)
    draw = ImageDraw.Draw(crops_row)
    draw_label(draw, (8, 2), scene_name, 22)
    for index, zone_name in enumerate(zone_names):
        reference_crop = fit_into(zone_crop_pairs[index][0], cell_width, cell_height)
        our_crop = fit_into(zone_crop_pairs[index][1], cell_width, cell_height)
        cell_x = (index % pairs_per_line) * pair_cell_width + 8
        cell_y = crops_header_height + (index // pairs_per_line) * pair_cell_height
        crops_row.paste(reference_crop, (cell_x, cell_y))
        crops_row.paste(our_crop, (cell_x + cell_width + 8, cell_y))
        draw_label(draw, (cell_x, cell_y + max(reference_crop.height, our_crop.height) + 4), "%s:%s ref | ours" % (scene_name, zone_name), 14)
    return row, crops_row


def main():
    arguments = sys.argv[1:]
    round_folder = None
    if "--folder" in arguments:
        folder_index = arguments.index("--folder")
        if folder_index + 1 >= len(arguments):
            fail("--folder needs a path")
        round_folder = arguments[folder_index + 1]
        del arguments[folder_index:folder_index + 2]
    if len(arguments) != 1:
        fail("usage: look_round_report.py <roundNumber> [--folder <path>]")
    try:
        round_number = int(arguments[0])
    except ValueError:
        fail("bad round number: " + arguments[0])
    if round_number < 0:
        fail("bad round number: " + arguments[0])
    if round_folder is None:
        round_folder = os.path.join(REPO_ROOT, "Assets", "_Vault", "Tasks", "Captures", "WorldLook_Round%02d" % round_number)
    if not os.path.isdir(round_folder):
        fail("round folder missing: " + round_folder)

    all_zones = load_json_if_present(ZONES_PATH) or {}
    all_reference_outlines = load_json_if_present(REFERENCE_OUTLINES_PATH) or {}
    our_outlines_all = load_json_if_present(os.path.join(round_folder, "outlines_round%02d.json" % round_number)) or {}

    notes = []
    rows = []
    crops_rows = []
    metrics = {}
    crops_folder = os.path.join(round_folder, "crops")
    for scene_index, scene_name in enumerate(SCENE_NAMES):
        capture_path = os.path.join(round_folder, "%s_round%02d.png" % (scene_name, round_number))
        reference_path = os.path.join(REFERENCE_FOLDER, REFERENCE_FILE_NAMES[scene_name])
        if not os.path.exists(capture_path):
            notes.append("skipped %s: capture missing" % scene_name)
            continue
        if not os.path.exists(reference_path):
            notes.append("skipped %s: reference missing" % scene_name)
            continue
        our_image = load_frame(capture_path)
        reference_image = load_frame(reference_path)
        scene_zones = all_zones.get(scene_name) or {}
        if not scene_zones:
            notes.append("%s: no zones in look_zones.json, zone content skipped" % scene_name)
        reference_outlines = all_reference_outlines.get(scene_name)
        our_outlines = our_outlines_all.get(scene_name)

        scene_metrics = {"outline_error_px": outline_error(reference_outlines, our_outlines) if reference_outlines is not None else None}
        zone_metrics = {}
        if scene_zones:
            os.makedirs(crops_folder, exist_ok=True)
        for zone_name, rectangle in scene_zones.items():
            left, top, width, height = [int(value) for value in rectangle]
            box = (left, top, left + width, top + height)
            enlarge_small_crop(reference_image.crop(box)).save(os.path.join(crops_folder, "%s_%s_ref.png" % (scene_name, zone_name)))
            enlarge_small_crop(our_image.crop(box)).save(os.path.join(crops_folder, "%s_%s_ours.png" % (scene_name, zone_name)))
            ours_statistics = zone_statistics(our_image, rectangle)
            reference_statistics = zone_statistics(reference_image, rectangle)
            spread_ratio = None
            if reference_statistics["luminance_spread"] > 0.0:
                spread_ratio = ours_statistics["luminance_spread"] / reference_statistics["luminance_spread"]
            zone_metrics[zone_name] = {"ours": ours_statistics, "ref": reference_statistics, "spread_ratio": spread_ratio}
        scene_metrics["zones"] = zone_metrics
        order_ours = sorted(zone_metrics, key=lambda name: -zone_metrics[name]["ours"]["luminance_mean"])
        order_reference = sorted(zone_metrics, key=lambda name: -zone_metrics[name]["ref"]["luminance_mean"])
        scene_metrics["zone_value_order_ours"] = order_ours
        scene_metrics["zone_value_order_ref"] = order_reference
        scene_metrics["value_order_matches"] = order_ours == order_reference

        boundary_ours = None
        boundary_reference = None
        if scene_name.startswith("Edges"):
            scene_number = int(scene_name[-1])
            step_counts = boundary_profile.boundary_step_counts(
                scene_number, boundary_profile.frame_luminance(reference_path), boundary_profile.frame_luminance(capture_path))
            boundary_reference = {line: counts[0] for line, counts in step_counts.items()}
            boundary_ours = {line: counts[1] for line, counts in step_counts.items()}
        rim_error = None if scene_metrics["outline_error_px"] is None else scene_metrics["outline_error_px"].get("rim")
        scene_metrics["outline_headline_px"] = None if rim_error is None else rim_error["ref_to_ours"]
        scene_metrics["boundary_steps_ours"] = boundary_ours
        scene_metrics["boundary_steps_ref"] = boundary_reference
        metrics[scene_name] = scene_metrics

        panel_row, crops_row = build_scene_row(scene_name, reference_image, our_image, reference_outlines, our_outlines, scene_zones)
        rows.append(panel_row)
        if crops_row is not None:
            crops_rows.append(crops_row)
        thumb_reference = fit_into(reference_image, THUMB_WIDTH, 10000)
        thumb_ours = fit_into(our_image, THUMB_WIDTH, 10000)
        thumb = Image.new("RGB", (THUMB_WIDTH * 2, max(thumb_reference.height, thumb_ours.height)), BACKGROUND_COLOUR)
        thumb.paste(thumb_reference, (0, 0))
        thumb.paste(thumb_ours, (THUMB_WIDTH, 0))
        thumb.save(os.path.join(round_folder, "thumb_%s.png" % scene_name))

    if not rows:
        fail("no scene capture found in " + round_folder)

    contact = Image.new("RGB", (CONTACT_WIDTH, sum(row.height for row in rows)), BACKGROUND_COLOUR)
    offset_y = 0
    for row in rows:
        contact.paste(row, (0, offset_y))
        offset_y += row.height
    contact_path = os.path.join(round_folder, "contact.png")
    contact.save(contact_path)
    if crops_rows:
        crops_sheet = Image.new("RGB", (CONTACT_WIDTH, sum(row.height for row in crops_rows)), BACKGROUND_COLOUR)
        offset_y = 0
        for row in crops_rows:
            crops_sheet.paste(row, (0, offset_y))
            offset_y += row.height
        crops_path = os.path.join(round_folder, "crops.png")
        crops_sheet.save(crops_path)
        print("wrote %s (%d x %d px)" % (crops_path, crops_sheet.width, crops_sheet.height))
    metrics_path = os.path.join(round_folder, "metrics.json")
    with open(metrics_path, "w", encoding="utf-8") as handle:
        json.dump(metrics, handle, indent=2)

    for scene_name, scene_metrics in metrics.items():
        error = scene_metrics["outline_error_px"]
        combined_entry = None if error is None else error.get("combined")
        combined = None if combined_entry is None else combined_entry["combined"]
        ratios = [zone["spread_ratio"] for zone in scene_metrics["zones"].values() if zone["spread_ratio"] is not None]
        ratio_text = "%.2f" % (sum(ratios) / len(ratios)) if ratios else "n/a"
        ours_steps = scene_metrics["boundary_steps_ours"]
        reference_steps = scene_metrics["boundary_steps_ref"]
        steps_text = "%d vs %d" % (sum(ours_steps.values()), sum(reference_steps.values())) if ours_steps is not None else "n/a"
        print("%s: outline headline (rim ref_to_ours) %s px, outline err %s px, value order match %s, spread ratio %s, boundary steps ours vs ref %s" % (
            scene_name, "n/a" if scene_metrics["outline_headline_px"] is None else "%.1f" % scene_metrics["outline_headline_px"], "n/a" if combined is None else "%.1f" % combined, scene_metrics["value_order_matches"], ratio_text, steps_text))
    for note in notes[:5]:
        print(note)
    print("wrote " + contact_path)
    print("wrote " + metrics_path)


if __name__ == "__main__":
    main()
