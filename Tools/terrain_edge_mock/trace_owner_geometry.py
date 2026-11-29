"""Trace the owner's yellow ground-geometry strokes into 2000x1125 reference-space polygons (C# Vector2 lists)."""
import os
import sys
import cv2
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
SHEET = os.path.join(HERE, "..", "..", "Assets", "_Vault", "Tasks", "References", "sheet_edges3_groundGeometry.png")
OUT = os.path.join(HERE, "previews", "owner_geometry_trace.png")
PANEL_X0, PANEL_X1, PANEL_Y0, PANEL_Y1 = 8, 996, 38, 593
REF_W, REF_H = 2000, 1125
sys.path.insert(0, HERE)
from look_outlines import smooth_polyline, merge_scene_outlines
# name -> (a point known to be inside the region in panel pixels, simplify epsilon)
# Existing C# arrays: sand runs counter-clockwise on screen, shelf clockwise; connector follows the shelf.
WANT_CLOCKWISE = {"sand": False, "connector": True, "shelf": True}
REGIONS = {
    "sand": ((500, 150), 2.2),
    "connector": ((740, 250), 2.5),
    "shelf": ((650, 400), 2.2),
}

sheet = cv2.imread(SHEET)
panel = sheet[PANEL_Y0:PANEL_Y1, PANEL_X0:PANEL_X1].copy()
hsv = cv2.cvtColor(panel, cv2.COLOR_BGR2HSV)
region_points = {}
stroke = cv2.inRange(hsv, (10, 150, 170), (25, 255, 255))
stroke = cv2.morphologyEx(stroke, cv2.MORPH_CLOSE, np.ones((5, 5), np.uint8))
height, width = stroke.shape
scale = REF_W / float(width)
debug = panel.copy()
debug[stroke > 0] = (0, 150, 255)

for name, (seed, epsilon) in REGIONS.items():
    flood = stroke.copy()
    mask = np.zeros((height + 2, width + 2), np.uint8)
    cv2.floodFill(flood, mask, seed, 128)
    region = (flood == 128).astype(np.uint8) * 255
    # grow by about half the stroke width so the contour runs along the stroke centre
    region = cv2.dilate(region, cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (7, 7)))
    contours, _ = cv2.findContours(region, cv2.RETR_EXTERNAL, cv2.CHAIN_APPROX_NONE)
    contour = max(contours, key=cv2.contourArea)
    approx = cv2.approxPolyDP(contour, epsilon, True)[:, 0, :]
    cv2.polylines(debug, [approx.reshape(-1, 1, 2)], True, (0, 0, 255), 1)
    cv2.putText(debug, "%s %d" % (name, len(approx)), tuple(int(v) for v in approx[0]), cv2.FONT_HERSHEY_SIMPLEX, 0.5, (0, 0, 255), 1)
    pts = [(int(round(px * scale)), int(round(py * scale))) for px, py in approx]
    def signed_area(points):
        total = 0.0
        for index in range(len(points)):
            x0, y0 = points[index]
            x1, y1 = points[(index + 1) % len(points)]
            total += x0 * y1 - x1 * y0
        return total
    if (signed_area(pts) > 0) != WANT_CLOCKWISE[name]:
        pts.reverse()
    area = signed_area(pts)
    print("// %s: %d points, signed area %.0f (positive = clockwise on screen)" % (name, len(pts), area / 2))
    print(", ".join("new Vector2(%d, %d)" % p for p in pts))
    print()
    region_points[name] = pts

cv2.imwrite(OUT, cv2.resize(debug, None, fx=2, fy=2, interpolation=cv2.INTER_NEAREST))

if "--json" in sys.argv:
    rim_polylines = [smooth_polyline(region_points["sand"], closed=True)]
    shelf_polylines = [smooth_polyline(region_points["shelf"], closed=True), smooth_polyline(region_points["connector"], closed=True)]
    from look_outlines import EDGES3_FOOT_CONTROL_POINTS
    foot_polylines = [smooth_polyline(EDGES3_FOOT_CONTROL_POINTS, closed=False)]
    merge_scene_outlines("Edges3", rim_polylines, foot_polylines, shelf=shelf_polylines)
    print("// wrote Edges3: rim %s, foot %s points" % ([len(line) for line in rim_polylines], [len(line) for line in foot_polylines]))
