"""Smooth look-outline polylines (rim and foot) per scene and merge them into look_outlines.json, in 2000x1125 reference space."""
import json
import os
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
OUTLINES_JSON = os.path.join(HERE, "look_outlines.json")
CHAIKIN_ITERATIONS = 3

# control points chosen by eye from the reference, geometry only
# {scene: {"rim": [[(x, y), ...], ...], "foot": [[(x, y), ...], ...], "closed": False}}
CONTROL_POINTS = {
    "Edges1": {
        "rim": [[(0, 268), (250, 275), (500, 285), (700, 290), (755, 293)],
                [(765, 335), (850, 343), (930, 360), (1000, 385), (1071, 405), (1150, 425), (1200, 442),
                 (1300, 470), (1400, 495), (1450, 512), (1500, 530), (1550, 518), (1600, 500), (1650, 480),
                 (1700, 468), (1750, 470), (1800, 462), (1850, 478), (1900, 488), (2000, 505)]],
        "foot": [[(0, 722), (100, 722), (200, 725), (250, 785), (290, 805), (330, 815), (370, 812), (400, 795), (450, 770),
                  (500, 756), (550, 741), (600, 718), (650, 705), (700, 693), (750, 685), (800, 680), (850, 678),
                  (900, 668), (1000, 702), (1065, 749), (1147, 778), (1230, 818), (1285, 832), (1375, 905),
                  (1420, 920), (1480, 925), (1530, 910), (1670, 880), (1725, 878), (1835, 903), (1945, 925), (2000, 940)]],
        "closed": False,
    },
    "Edges2": {
        "rim": [[(1232, 0), (1236, 60), (1240, 110), (1290, 172), (1300, 232), (1350, 212), (1400, 207), (1450, 230),
                 (1500, 250), (1550, 226), (1600, 224), (1700, 238), (1760, 265), (1820, 300)]],
        "foot": [[(1295, 335), (1340, 365), (1400, 400), (1460, 432), (1520, 448), (1580, 455), (1650, 452),
                  (1700, 445), (1760, 420), (1800, 400)]],
        "closed": False,
    },
    "WideWorld": {
        "rim": [[(875, 484), (888, 542), (933, 580), (1027, 590), (1093, 587), (1153, 613), (1200, 680), (1267, 667),
                 (1333, 580), (1420, 527), (1467, 500)]],
        "foot": [[(1560, 740), (1533, 767), (1467, 787), (1400, 827), (1333, 867), (1267, 900), (1220, 953),
                  (1173, 1007), (1133, 1047), (1067, 1080), (1013, 1100)],
                 [(600, 653), (667, 740), (733, 760), (820, 767), (887, 813), (920, 860), (960, 940), (1000, 1007)]],
        "closed": False,
    },
}


def chaikin_once(points, closed):
    count = len(points)
    result = []
    segment_count = count if closed else count - 1
    for index in range(segment_count):
        start = points[index]
        end = points[(index + 1) % count]
        result.append(0.75 * start + 0.25 * end)
        result.append(0.25 * start + 0.75 * end)
    if not closed:
        result.insert(0, points[0])
        result.append(points[-1])
    return np.array(result)


def smooth_polyline(points, closed=False, spacing=10.0):
    """Returns [x, y] floats rounded to 1 decimal; a closed result repeats its first point at the end."""
    array = np.array(points, dtype=float)
    if closed and len(array) > 1 and np.allclose(array[0], array[-1]):
        array = array[:-1]
    if len(array) < 3:
        return [[round(float(x), 1), round(float(y), 1)] for x, y in array]
    for _ in range(CHAIKIN_ITERATIONS):
        array = chaikin_once(array, closed)
    if closed:
        array = np.vstack([array, array[:1]])
    segment_lengths = np.hypot(*np.diff(array, axis=0).T)
    arc = np.concatenate([[0.0], np.cumsum(segment_lengths)])
    total = float(arc[-1])
    sample_count = max(2, int(round(total / spacing)) + 1)
    samples = np.linspace(0.0, total, sample_count)
    xs = np.interp(samples, arc, array[:, 0])
    ys = np.interp(samples, arc, array[:, 1])
    return [[round(float(x), 1), round(float(y), 1)] for x, y in zip(xs, ys)]


# Edges3 foot: where the sand plateau's front wall meets the shelf/water (Edges3.png); the shelf contour lives under key "shelf"
EDGES3_FOOT_CONTROL_POINTS = [(585, 560), (640, 567), (725, 570), (785, 582), (820, 577), (870, 572), (920, 562), (980, 551),
                              (1020, 557), (1090, 565), (1140, 572), (1190, 562), (1240, 570), (1320, 582), (1400, 592)]


def merge_scene_outlines(scene_name, rim_polylines, foot_polylines, **extra_polylines):
    data = {}
    if os.path.exists(OUTLINES_JSON):
        with open(OUTLINES_JSON, "r", encoding="utf-8") as handle:
            data = json.load(handle)
    data[scene_name] = {"rim": rim_polylines, "foot": foot_polylines}
    data[scene_name].update(extra_polylines)
    with open(OUTLINES_JSON, "w", encoding="utf-8") as handle:
        json.dump(data, handle, indent=1, sort_keys=True)


def main():
    for scene_name, entry in CONTROL_POINTS.items():
        closed = bool(entry.get("closed", False))
        rim = [smooth_polyline(points, closed) for points in entry.get("rim", [])]
        foot = [smooth_polyline(points, closed) for points in entry.get("foot", [])]
        merge_scene_outlines(scene_name, rim, foot)
        print("%s: %d rim polylines, %d foot polylines" % (scene_name, len(rim), len(foot)))


if __name__ == "__main__":
    main()
