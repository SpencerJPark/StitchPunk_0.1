# Draws the burlap sack into its cell of Assets/Art/WorldCards/WorldCards.png. Run: python Tools/world_card_art/draw_body_sack.py  (needs Pillow)
# Red = burlap, green = patch, blue = rope, black = ink. The outlines here match the "Sack" cuts in WorldCardArtLayouts.cs.
import random
from PIL import Image, ImageDraw

SHEET = 'Assets/Art/WorldCards/WorldCards.png'
CELL, COLUMN, ROW, PIXELS_PER_METRE, SMOOTH = 1024, 2, 3, 512, 2
BURLAP, PATCH, ROPE, INK = (255, 0, 0, 255), (0, 255, 0, 255), (0, 0, 255, 255), (0, 0, 0, 255)
# Heights up a strip where one card ends and the next begins: foot, body, shoulder, ruffle.
STRIP_FOOT, STRIP_HIP, STRIP_SHOULDER, STRIP_NECK, STRIP_TOP = 0.05, 0.3208, 1.3208, 1.6762, 1.8453
STRIP_CENTRES, STRIP_HALF_WIDTH = (0.25, 0.75, 1.25), 0.2

cell = Image.new('RGBA', (CELL * SMOOTH, CELL * SMOOTH), (0, 0, 0, 0))
pen = ImageDraw.Draw(cell)
dice = random.Random(7)


def at(x, y):
    return (x * PIXELS_PER_METRE * SMOOTH, (CELL - y * PIXELS_PER_METRE) * SMOOTH)


def fill(colour, *corners):
    pen.polygon([at(*corner) for corner in corners], fill=colour)


def ink(width_metres, *points):
    width = int(width_metres * PIXELS_PER_METRE * SMOOTH)
    pen.line([at(*point) for point in points], fill=INK, width=width, joint='curve')
    for x, y in (at(*points[0]), at(*points[-1])):
        pen.ellipse((x - width / 2, y - width / 2, x + width / 2, y + width / 2), fill=INK)


def box(colour, left, bottom, right, top):
    fill(colour, (left, bottom), (right, bottom), (right, top), (left, top))


def weave(left, bottom, right, top, count):
    for _ in range(count):
        x, y = dice.uniform(left, right - 0.03), dice.uniform(bottom, top)
        ink(0.007, (x, y), (x + dice.uniform(0.025, 0.05), y + dice.uniform(-0.004, 0.004)))
        if dice.random() < 0.6:
            ink(0.007, (x + 0.015, y - 0.022), (x + 0.015, y - 0.022 - dice.uniform(0.015, 0.03)))


for strip_index, centre in enumerate(STRIP_CENTRES):
    left, right = centre - STRIP_HALF_WIDTH, centre + STRIP_HALF_WIDTH
    box(BURLAP, left, 0.0, right, 1.95)
    weave(centre - 0.13, STRIP_FOOT + 0.06, centre + 0.13, STRIP_SHOULDER - 0.03, 34)
    # Folds gather toward the neck.
    for offset in (-0.09, -0.03, 0.035, 0.095):
        ink(0.011, (centre + offset, STRIP_SHOULDER + dice.uniform(-0.06, 0.05)), (centre + offset * 0.3, STRIP_NECK - 0.03))
        ink(0.010, (centre + offset * 0.4, STRIP_NECK + 0.06), (centre + offset * 0.8, STRIP_TOP - 0.02))
    # A bulge across the body, so it reads as somebody in there.
    sag = STRIP_HIP + 0.3 + strip_index * 0.17
    ink(0.011, (centre - 0.12, sag), (centre - 0.03, sag - 0.03), (centre + 0.06, sag - 0.015))
    for y in (STRIP_NECK - 0.02, STRIP_NECK + 0.025):
        box(INK, left, y - 0.03, right, y + 0.03)
    for y in (STRIP_NECK - 0.02, STRIP_NECK + 0.025):
        box(ROPE, left, y - 0.016, right, y + 0.016)
    box(INK, left, STRIP_TOP - 0.02, right, STRIP_TOP + 0.05)

# One strip carries a patch, sewn on with big stitches.
patch_centre, patch_bottom, patch_top = STRIP_CENTRES[1], 0.72, 1.0
fill(INK, (patch_centre - 0.113, patch_bottom - 0.013), (patch_centre + 0.103, patch_bottom - 0.004), (patch_centre + 0.113, patch_top + 0.008), (patch_centre - 0.103, patch_top + 0.015))
fill(PATCH, (patch_centre - 0.1, patch_bottom), (patch_centre + 0.09, patch_bottom + 0.009), (patch_centre + 0.1, patch_top - 0.005), (patch_centre - 0.09, patch_top))
for step in range(4):
    along = patch_bottom + 0.045 + step * 0.063
    ink(0.011, (patch_centre - 0.125, along), (patch_centre - 0.07, along + 0.006))
    ink(0.011, (patch_centre + 0.07, along), (patch_centre + 0.125, along + 0.006))

# The foot end.
box(BURLAP, 1.5, 0.05, 1.95, 0.55)
weave(1.6, 0.17, 1.82, 0.42, 14)
ink(0.013, (1.6, 0.29), (1.7, 0.3), (1.82, 0.295))
for step in range(5):
    ink(0.010, (1.615 + step * 0.045, 0.275), (1.625 + step * 0.045, 0.32))

cell = cell.resize((CELL, CELL), Image.LANCZOS)
sheet = Image.open(SHEET)
sheet.paste(cell, (COLUMN * CELL, ROW * CELL))
sheet.save(SHEET, optimize=True)
