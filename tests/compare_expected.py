"""Örnek şarkıların haritasını, klasörlerindeki expected.json ile karşılaştırır."""
import json
import sys
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(ROOT))
from prova_voice.mapper import map_song

SLACK = 0.0011


def compare(folder):
    expected = json.loads((folder / "expected.json").read_text(encoding="utf-8"))
    song, faults, _ = map_song(folder)
    words = [[word["text"], word["start"], word["end"]] for line in song["lines"] for word in line["words"]]
    parts = [[part["text"], part["start"], part["end"]] for line in song["lines"] for word in line["words"] for part in word["syllables"]]
    pairs = {"kelime": (words, [word[:3] for line in expected["lines"] for word in line]),
             "hece": (parts, expected["syllables"]), "vuruş": (song["beats"], expected["beats"])}
    report = []
    for name, (made, wanted) in pairs.items():
        wrong = [(a, b) for a, b in zip(made, wanted) if not same(a, b)]
        report.append((name, len(made), len(wanted), wrong))
    return folder.name, report, faults


def same(a, b):
    if isinstance(a, list):
        return all(same(x, y) for x, y in zip(a, b))
    return a == b if isinstance(a, str) else abs(a - b) < SLACK


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    folders = sorted(path.parent for path in (ROOT / "songs").glob("*/expected.json"))
    if not folders:
        sys.exit("songs/ altında expected.json taşıyan şarkı yok")
    failed = False
    with ProcessPoolExecutor(4) as pool:
        for name, report, faults in pool.map(compare, folders):
            for part, made, wanted, wrong in report:
                failed |= made != wanted or bool(wrong)
                print(f"{name}: {part} {made}/{wanted}, farklı {len(wrong)}", *wrong[:3])
            for fault in faults:
                print(f"{name}: kusur: {fault}")
    sys.exit(failed)


if __name__ == "__main__":
    main()
