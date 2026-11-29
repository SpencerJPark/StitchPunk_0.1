import csv
import math
import sys
from collections import defaultdict

path = sys.argv[1]
rows_by_leg = defaultdict(list)
with open(path) as handle:
    for line in handle:
        if line.startswith('#') or line.startswith('leg,'):
            continue
        parts = line.strip().split(',')
        if len(parts) < 11:
            continue
        rows_by_leg[(int(parts[0]), parts[1])].append({
            'frame': int(parts[2]), 'dt': float(parts[3]), 'x': float(parts[4]), 'y': float(parts[5]), 'z': float(parts[6]),
            'grounded': parts[7] == '1', 'vv': float(parts[8]),
            'surface': float(parts[9]) if parts[9] not in ('nan', 'NaN') else math.nan,
            'field': float(parts[10]) if parts[10] not in ('nan', 'NaN', '') else math.nan})

print('leg label frames | horiz_m surfRange | maxRise/frame maxDrop/frame | pops>8cm | airFrames | y-surf min/max | field-surf min/max | fieldSnaps | stuck')
for (leg_index, label), rows in sorted(rows_by_leg.items()):
    if len(rows) < 3:
        print(leg_index, label, 'too few rows')
        continue
    horizontal = math.hypot(rows[-1]['x'] - rows[0]['x'], rows[-1]['z'] - rows[0]['z'])
    surfaces = [row['surface'] for row in rows if not math.isnan(row['surface'])]
    rises, pops, air, field_snaps = [], 0, 0, 0
    for previous, current in zip(rows, rows[1:]):
        rise = current['y'] - previous['y']
        rises.append(rise)
        step = math.hypot(current['x'] - previous['x'], current['z'] - previous['z'])
        # a walk up a 45 degree slope rises one step per step; anything above that + 2 cm is a pop
        if rise > step + 0.02 and rise > 0.08:
            pops += 1
        if not math.isnan(current['field']) and abs(current['y'] - current['field']) < 0.002 and abs(current['y'] - current['surface']) > 0.05:
            field_snaps += 1
    air = sum(1 for row in rows if not row['grounded'])
    offsets = [row['y'] - row['surface'] for row in rows if not math.isnan(row['surface'])]
    field_offsets = [row['field'] - row['surface'] for row in rows if not math.isnan(row['surface']) and not math.isnan(row['field'])]
    stuck = horizontal < 0.8 * (len(rows) * 0.0 + horizontal) if False else ''
    print(f"{leg_index:2d} {label:38s} {len(rows):4d} | {horizontal:5.1f} {max(surfaces) - min(surfaces):5.2f} | "
          f"{max(rises):6.3f} {min(rises):6.3f} | {pops:3d} | {air:3d} | "
          f"{min(offsets):6.3f} {max(offsets):6.3f} | "
          f"{(min(field_offsets) if field_offsets else math.nan):6.2f} {(max(field_offsets) if field_offsets else math.nan):6.2f} | {field_snaps:3d}")

if len(sys.argv) > 2:
    wanted = sys.argv[2]
    for (leg_index, label), rows in sorted(rows_by_leg.items()):
        if str(leg_index) != wanted:
            continue
        for previous, current in zip(rows, rows[1:]):
            print(f"{current['frame']} x={current['x']:.2f} z={current['z']:.2f} y={current['y']:.3f} dy={current['y'] - previous['y']:+.3f} "
                  f"g={int(current['grounded'])} vv={current['vv']:.2f} surf={current['surface']:.3f} field={current['field']:.3f}")
