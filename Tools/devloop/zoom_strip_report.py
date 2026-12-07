"""Report on a zoom strip: per-step frame difference, and which steps are pops (a jump far above their neighbours).
  python Tools/devloop/zoom_strip_report.py <strip_folder> [--sheet out.png] [--ignore-top-fraction 0.0] [--pop-ratio 2.5]
      [--block 24] [--block-floor 6.0] [--min-pop-share 0.5] [--ignore-rect x0,y0,x1,y1 ...] [--pop-map out.png]
A POP is a step where blocks differ far more than the same blocks do on neighbouring steps (local appearance), not a whole-frame jump.
Reads strip_*.png in name order and strip_mixes.tsv if present. Exit code is always 0; the caller reads the numbers."""
import argparse
import glob
import os
import numpy as np
from PIL import Image, ImageDraw

THUMB_WIDTH = 480
ABSOLUTE_FLOOR = 1.0
OVER_THRESHOLD = 24

parser = argparse.ArgumentParser()
parser.add_argument("folder")
parser.add_argument("--sheet")
parser.add_argument("--ignore-top-fraction", type=float, default=0.0)
parser.add_argument("--pop-ratio", type=float, default=2.5)
parser.add_argument("--block", type=int, default=24)
parser.add_argument("--block-floor", type=float, default=6.0)
parser.add_argument("--min-pop-share", type=float, default=0.5)
parser.add_argument("--ignore-rect", action="append", default=[])
parser.add_argument("--pop-map")
arguments = parser.parse_args()

paths = sorted(glob.glob(os.path.join(arguments.folder, "strip_*.png")))
if len(paths) < 2:
    print("need at least two strip_*.png in %s" % arguments.folder)
    raise SystemExit(0)

thumbs = []
for path in paths:
    image = Image.open(path).convert("RGB")
    height = max(1, round(image.height * THUMB_WIDTH / image.width))
    thumbs.append(image.resize((THUMB_WIDTH, height), Image.BILINEAR))

mixes = []
mixes_path = os.path.join(arguments.folder, "strip_mixes.tsv")
if os.path.exists(mixes_path):
    with open(mixes_path) as mixes_file:
        for line in mixes_file.read().splitlines()[1:]:
            fields = line.split("\t")
            if len(fields) >= 2:
                mixes.append(float(fields[1]))

skip_rows = int(thumbs[0].height * arguments.ignore_top_fraction)
arrays = [np.asarray(thumb, dtype=np.int16)[skip_rows:] for thumb in thumbs]
means = []
overs = []
for index in range(len(arrays) - 1):
    difference = np.abs(arrays[index] - arrays[index + 1])
    means.append(float(difference.mean()))
    overs.append(float((difference.max(axis=2) > OVER_THRESHOLD).mean()) * 100.0)

ratios = []
for index, mean in enumerate(means):
    neighbours = [means[other] for other in (index - 2, index - 1, index + 1, index + 2) if 0 <= other < len(means)]
    median = float(np.median(neighbours)) if neighbours else 0.0
    ratios.append(mean / median if median > 1e-9 else (float("inf") if mean > 0 else 0.0))

luminances = [array.astype(np.float32) @ np.array([0.299, 0.587, 0.114], dtype=np.float32) for array in arrays]
block = max(1, arguments.block)
block_rows = luminances[0].shape[0] // block
block_cols = luminances[0].shape[1] // block
block_diffs = []
for index in range(len(luminances) - 1):
    absolute = np.abs(luminances[index] - luminances[index + 1])[: block_rows * block, : block_cols * block]
    block_diffs.append(absolute.reshape(block_rows, block, block_cols, block).mean(axis=(1, 3)))

active = np.ones((block_rows, block_cols), dtype=bool)
centre_y = (np.arange(block_rows) + 0.5) / block_rows
centre_x = (np.arange(block_cols) + 0.5) / block_cols
for rect_text in arguments.ignore_rect:
    x0, y0, x1, y1 = [float(field) for field in rect_text.split(",")]
    inside = ((centre_y[:, None] >= y0) & (centre_y[:, None] <= y1)) & ((centre_x[None, :] >= x0) & (centre_x[None, :] <= x1))
    active &= ~inside
active_count = max(1, int(active.sum()))

pop_flags = []
pop_blocks = []
pop_shares = []
max_excesses = []
step_count = len(block_diffs)
for index in range(step_count):
    neighbour_stack = [block_diffs[other] for other in (index - 2, index - 1, index + 1, index + 2) if 0 <= other < step_count]
    expected = np.median(np.stack(neighbour_stack), axis=0) if neighbour_stack else np.zeros_like(block_diffs[index])
    excess = block_diffs[index] - expected
    popping = (block_diffs[index] > arguments.pop_ratio * expected + arguments.block_floor) & active
    share = 100.0 * float(popping.sum()) / active_count
    pop_blocks.append(popping)
    pop_shares.append(share)
    max_excesses.append(float(excess[active].max()) if active.any() else 0.0)
    pop_flags.append(share >= arguments.min_pop_share and bool(popping.any()))

pop_count = 0
for index, mean in enumerate(means):
    pop_count += int(pop_flags[index])
    mix_text = ""
    if len(mixes) > index + 1:
        mix_text = "  mix %.2f->%.2f" % (mixes[index], mixes[index + 1])
    print("step %03d->%03d%s  mean %.2f  blocks %d (%.1f%%)  max excess %.1f%s" % (index, index + 1, mix_text, mean, int(pop_blocks[index].sum()), pop_shares[index], max_excesses[index], "  <-- POP" if pop_flags[index] else ""))

worst = max(range(step_count), key=lambda index: (pop_shares[index], max_excesses[index]))
print("steps %d  pops %d  worst step %d->%d (share %.1f%%, max excess %.1f)" % (step_count, pop_count, worst, worst + 1, pop_shares[worst], max_excesses[worst]))

if arguments.pop_map:
    later = thumbs[worst + 1].copy()
    draw = ImageDraw.Draw(later)
    for row, column in zip(*np.nonzero(pop_blocks[worst])):
        left, top = column * block, row * block + skip_rows
        draw.rectangle([left, top, left + block - 1, top + block - 1], outline=(255, 0, 0))
    later.save(arguments.pop_map)
    print("pop map written: %s" % arguments.pop_map)

if arguments.sheet:
    columns = 6
    rows = (len(thumbs) + columns - 1) // columns
    cell_height = thumbs[0].height
    sheet = Image.new("RGB", (columns * THUMB_WIDTH, rows * cell_height))
    for index, thumb in enumerate(thumbs):
        column, row = index % columns, index // columns
        sheet.paste(thumb, (column * THUMB_WIDTH, row * cell_height))
        label = "%d" % index + ("  mix %.2f" % mixes[index] if index < len(mixes) else "")
        draw = ImageDraw.Draw(sheet)
        corner = (column * THUMB_WIDTH + 4, row * cell_height + 4)
        draw.rectangle([corner[0] - 2, corner[1] - 2, corner[0] + 8 * len(label) + 2, corner[1] + 12], fill=(0, 0, 0))
        draw.text(corner, label, fill=(255, 255, 0))
    sheet.save(arguments.sheet)
    print("sheet written: %s" % arguments.sheet)
