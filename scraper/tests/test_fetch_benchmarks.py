import csv
import json

import pytest

import fetch_benchmarks as fb


class FakeResponse:
    def __init__(self, body):
        self.body = body

    def read(self):
        return self.body


class FakeOpener:
    def __init__(self, rows):
        self.body = json.dumps({"data": rows}).encode()
        self.addheaders = []

    def open(self, req, timeout):
        return FakeResponse(self.body)


def test_parse_mark_reads_thousands_separators_and_rejects_junk():
    assert fb.parse_mark("12,345") == 12345
    assert fb.parse_mark(1000.0) == 1000
    assert fb.parse_mark("NA") is None
    assert fb.parse_mark(None) is None
    assert fb.parse_mark("0") is None


def test_fetch_cpu_writes_cpu_mark_and_thread_mark(monkeypatch, tmp_path):
    rows = [
        {"name": " AMD Ryzen 7 9800X3D ", "cpumark": "20,000", "thread": "2,000"},
        {"name": "Old CPU", "cpumark": "1,000", "thread": "NA"},
        {"name": "No Mark CPU", "cpumark": "NA", "thread": "3,000"},
        {"name": "", "cpumark": "5,000", "thread": "2,000"},
    ]
    monkeypatch.setattr(fb.urllib.request, "build_opener", lambda *handlers: FakeOpener(rows))
    monkeypatch.setattr(fb, "OUT_DIR", str(tmp_path))

    assert fb.fetch("cpu") == 2
    with open(tmp_path / "CPU_benchmark_v4.csv", newline="", encoding="utf-8") as f:
        assert list(csv.reader(f)) == [
            ["cpuName", "cpuMark", "threadMark"],
            ["AMD Ryzen 7 9800X3D", "20000", "2000"],  # trimmed name, separators dropped
            ["Old CPU", "1000", ""],                   # optional mark missing -> blank
        ]                                              # no required mark / no name -> skipped


@pytest.mark.parametrize("usable", [0, 1])  # empty, and fewer than half of the 3 rows on disk
def test_fetch_keeps_the_old_table_on_a_bad_response(monkeypatch, tmp_path, usable):
    out = tmp_path / "GPU_benchmarks_v7.csv"
    out.write_text("gpuName,G3Dmark\nA,1\nB,2\nC,3\n", encoding="utf-8")
    rows = [{"name": "New GPU", "g3d": "10"}] * usable
    monkeypatch.setattr(fb.urllib.request, "build_opener", lambda *handlers: FakeOpener(rows))
    monkeypatch.setattr(fb, "OUT_DIR", str(tmp_path))

    with pytest.raises(SystemExit):
        fb.fetch("gpu")

    assert out.read_text(encoding="utf-8") == "gpuName,G3Dmark\nA,1\nB,2\nC,3\n"
    assert list(tmp_path.iterdir()) == [out]


def test_fetch_keeps_the_old_table_when_the_second_mark_is_gone(monkeypatch, tmp_path):
    out = tmp_path / "CPU_benchmark_v4.csv"
    out.write_text("cpuName,cpuMark,threadMark\nA,1,1\nB,2,2\n", encoding="utf-8")
    rows = [{"name": name, "cpumark": "10"} for name in ("C", "D")]
    monkeypatch.setattr(fb.urllib.request, "build_opener", lambda *handlers: FakeOpener(rows))
    monkeypatch.setattr(fb, "OUT_DIR", str(tmp_path))

    with pytest.raises(SystemExit):
        fb.fetch("cpu")

    assert out.read_text(encoding="utf-8") == "cpuName,cpuMark,threadMark\nA,1,1\nB,2,2\n"


def test_fetch_creates_no_table_from_an_empty_first_response(monkeypatch, tmp_path):
    monkeypatch.setattr(fb.urllib.request, "build_opener", lambda *handlers: FakeOpener([]))
    monkeypatch.setattr(fb, "OUT_DIR", str(tmp_path))

    with pytest.raises(SystemExit):
        fb.fetch("gpu")

    assert list(tmp_path.iterdir()) == []


def test_fetch_replaces_the_table_with_half_as_many_rows_or_more(monkeypatch, tmp_path):
    out = tmp_path / "GPU_benchmarks_v7.csv"
    out.write_text("gpuName,G3Dmark\nA,1\nB,2\n", encoding="utf-8")
    monkeypatch.setattr(fb.urllib.request, "build_opener", lambda *handlers: FakeOpener([{"name": "New GPU", "g3d": "10"}]))
    monkeypatch.setattr(fb, "OUT_DIR", str(tmp_path))

    assert fb.fetch("gpu") == 1
    assert out.read_text(encoding="utf-8").splitlines() == ["gpuName,G3Dmark", "New GPU,10"]
    assert list(tmp_path.iterdir()) == [out]


def test_main_refreshes_only_the_kinds_given(monkeypatch, tmp_path):
    fetched = []
    monkeypatch.setattr(fb, "fetch", fetched.append)
    monkeypatch.setattr(fb, "OUT_DIR", str(tmp_path))

    fb.main(["cpu"])
    fb.main([])

    assert fetched == ["cpu", "cpu", "gpu"]
