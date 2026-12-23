"""
Refresh the PassMark benchmark CSVs that the scorer uses (CPU Mark + single-thread rating / G3D Mark).

PROVENANCE (thesis/defense): data is the public PassMark "mega page" dataset, fetched live from the
same JSON endpoint the page's DataTables grid uses (`/data/`). PassMark blocks naive requests, so we
send a browser User-Agent and first load the mega page to obtain the session cookie, exactly as a
browser would. No values are altered — we only project the name and mark columns into the CSV shape
`BenchmarkScores.FromCsvFiles` reads.

Run: ./venv/bin/python fetch_benchmarks.py [cpu] [gpu]   (no argument refreshes both)
Output: data/benchmarks/{CPU_benchmark_v4.csv, GPU_benchmarks_v7.csv}. data/ is git-ignored and must stay so:
PassMark's terms do not allow publishing this data without permission.
"""
import csv
import json
import os
import sys
import urllib.request
from http.cookiejar import CookieJar

UA = ("Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36 "
      "(KHTML, like Gecko) Chrome/124.0 Safari/537.36")
OUT_DIR = os.path.join("..", "data", "benchmarks")

SOURCES = {
    # (mega page used to prime the cookie, data endpoint, out file, name header,
    #  [(json mark field, csv header)] — the first mark is required, the rest are written blank when missing)
    "cpu": ("https://www.cpubenchmark.net/CPU_mega_page.html",
            "https://www.cpubenchmark.net/data/", "CPU_benchmark_v4.csv", "cpuName",
            [("cpumark", "cpuMark"), ("thread", "threadMark")]),
    "gpu": ("https://www.videocardbenchmark.net/GPU_mega_page.html",
            "https://www.videocardbenchmark.net/data/", "GPU_benchmarks_v7.csv", "gpuName",
            [("g3d", "G3Dmark")]),
}


def parse_mark(value):
    try:
        mark = float(str(value).replace(",", ""))
    except (TypeError, ValueError):
        return None
    return int(mark) if mark > 0 else None


def complete_rows(path):
    """Rows of an existing table with every mark present; 0 when there is no table."""
    if not os.path.exists(path):
        return 0
    with open(path, newline="", encoding="utf-8") as f:
        return sum(1 for row in list(csv.reader(f))[1:] if row and all(row))


def fetch(kind):
    page, data_url, out_file, name_col, marks = SOURCES[kind]
    jar = CookieJar()
    opener = urllib.request.build_opener(urllib.request.HTTPCookieProcessor(jar))
    opener.addheaders = [("User-Agent", UA)]

    opener.open(page, timeout=60).read()  # prime session cookie like a browser
    req = urllib.request.Request(data_url, headers={
        "User-Agent": UA, "Referer": page,
        "X-Requested-With": "XMLHttpRequest",
        "Accept": "application/json, text/javascript, */*; q=0.01",
    })
    rows = json.loads(opener.open(req, timeout=90).read().decode())["data"]

    table = []
    for r in rows:
        name = (r.get("name") or "").strip()
        values = [parse_mark(r.get(field)) for field, _ in marks]
        if name and values[0] is not None:
            table.append([name] + ["" if v is None else v for v in values])

    out_path = os.path.join(OUT_DIR, out_file)
    old, new = complete_rows(out_path), sum(1 for row in table if all(row))
    if not new or new < old / 2:
        raise SystemExit(f"{kind.upper()}: the response has {new} complete rows, {out_file} has {old}. Nothing written.")
    with open(out_path + ".tmp", "w", newline="", encoding="utf-8") as f:
        w = csv.writer(f)
        w.writerow([name_col] + [header for _, header in marks])
        w.writerows(table)
    os.replace(out_path + ".tmp", out_path)
    print(f"  {kind.upper()}: {len(rows)} rows -> {len(table)} written to {out_file}")
    return len(table)


def main(kinds):
    print("=== Refreshing PassMark benchmark CSVs (live, current) ===")
    os.makedirs(OUT_DIR, exist_ok=True)
    for kind in kinds or ("cpu", "gpu"):
        fetch(kind)
    print("=== DONE ===")


if __name__ == "__main__":
    main(sys.argv[1:])
