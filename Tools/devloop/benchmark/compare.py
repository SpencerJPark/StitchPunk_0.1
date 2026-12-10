import sys, os, csv, collections
perf = os.path.expandvars(r"%USERPROFILE%\AppData\LocalLow\DefaultCompany\StitchPunkv0\perf")
progress = sys.argv[1]
columns = sys.argv[2].split(",") if len(sys.argv) > 2 else ["mean_ms", "gpu_ms", "job_wait_ms"]
groups = collections.OrderedDict()
with open(progress, encoding="utf-8-sig") as handle:
    for row in csv.DictReader(handle, delimiter="\t"):
        if not row.get("table"):
            continue
        groups.setdefault(row["label"].rsplit("_", 1)[0], []).append(row["table"])
def load(table):
    rows = collections.OrderedDict()
    with open(os.path.join(perf, table), encoding="utf-8-sig") as handle:
        lines = [line.rstrip("\n") for line in handle if line.strip() and not line.startswith("#")]
    header = lines[0].split("\t")
    for line in lines[1:]:
        cells = line.split("\t")
        if len(cells) != len(header):
            continue
        rows[cells[0]] = dict(zip(header, cells))
    return rows
loaded = {name: [load(table) for table in tables] for name, tables in groups.items()}
legs = []
for runs in loaded.values():
    for run in runs:
        for leg in run:
            if leg not in legs:
                legs.append(leg)
for column in columns:
    print("\n== " + column + " (mean of runs; n) ==")
    print("leg".ljust(24) + "".join(name.rjust(16) for name in loaded))
    for leg in legs:
        line = leg.ljust(24)
        for name, runs in loaded.items():
            values = []
            for run in runs:
                try:
                    values.append(float(run[leg][column]))
                except (KeyError, ValueError):
                    pass
            line += (("%.1f (%d)" % (sum(values) / len(values), len(values))) if values else "-").rjust(16)
        print(line)
print("\ntables:", {name: tables for name, tables in groups.items()})
