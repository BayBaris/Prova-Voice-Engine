"""Nota bulmayı, notaları bilinen parçalarla ölçer ve tablo yazar."""
import argparse
import json
import os
import sys
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

sys.path[:0] = [str(Path(__file__).resolve().parent.parent), str(Path(__file__).resolve().parent)]
os.environ.setdefault("OMP_NUM_THREADS", "2")

import librosa
import numpy as np
import soundfile

import pieces
from prova_voice.notes import chart, find_song, hearing
from prova_voice.notes.song import STEMS, load

NEAR = 0.05


def match(truth, heard, near=NEAR, same=None):
    """Birebir eşleşen anlar; en yakından başlar."""
    pairs = sorted((abs(a["start"] - b["start"]), i, j) for i, a in enumerate(truth) for j, b in enumerate(heard) if abs(a["start"] - b["start"]) <= near and (same is None or same(a, b)))
    left, right, kept = set(), set(), []
    for _, i, j in pairs:
        if i not in left and j not in right:
            left.add(i)
            right.add(j)
            kept.append((i, j))
    return kept


def share(part, whole):
    return round(100 * part / whole, 1) if whole else None


def together(tones):
    """Aynı anda çalınanları tek ana indirir."""
    starts = []
    for tone in sorted(tones, key=lambda tone: tone["start"]):
        if not starts or tone["start"] - starts[-1]["start"] > 0.03:
            starts.append(tone)
    return starts


def score(piece, song):
    tones = [vars(tone) for tone in piece.tones]
    melody = [tone for tone in tones if tone["melody"]]
    front = [note for note in song["notes"] if note["lead"] and note["melody"]]
    pairs = match(melody, front)
    slips = np.array([front[j]["start"] - melody[i]["start"] for i, j in pairs]) * 1000
    pitched = [(melody[i], front[j]) for i, j in pairs if melody[i]["source"] != "drums"]
    sung = [(a, b) for a, b in pitched if a["source"] == b["source"]]
    long_true = [(a, b) for a, b in sung if a["end"] - a["start"] >= chart.LONG + 0.1]
    long_heard = [(a, b) for a, b in sung if b["long"]]
    end = piece.beats[-1] + 0.1
    beats = [{"start": at} for at in song["beats"] if piece.beats[0] - 0.1 < at < end]
    truth = [{"start": at} for at in piece.beats]
    hits = len(match(truth, beats, 0.07))
    bars = [{"start": at} for at in song["bars"] if piece.beats[0] - 0.1 < at < end]
    bar_hits = len(match([{"start": at} for at in piece.bars], bars, 0.07))
    bar = np.median(np.diff(piece.bars))
    cuts, true_cuts = [one for one in song["sections"][1:]], [{"start": at} for at in piece.sections[1:]]
    at = np.arange(piece.beats[0], piece.beats[-1], 0.1)
    name_at = lambda spans, t: next((source for a, b, source in spans if a <= t < b), None)
    heard_leads = [(one["start"], one["end"], one["source"]) for one in song["leads"]]
    row = {
        "case": piece.name, "melody": len(melody),
        "recall": share(len(pairs), len(melody)), "precision": share(len(pairs), len(front)),
        "slip": round(float(np.median(slips)), 1) if len(slips) else None, "slip90": round(float(np.percentile(np.abs(slips), 90)), 1) if len(slips) else None,
        "pitch": share(sum(abs(a["pitch"] - b["pitch"]) < 0.6 for a, b in sung), len(sung)),
        "length": round(float(np.median([abs((b["end"] - b["start"]) - (a["end"] - a["start"])) for a, b in sung])) * 1000) if sung else None,
        "longRecall": share(sum(b["long"] for _, b in long_true), len(long_true)), "longPrecision": share(sum(a["end"] - a["start"] >= chart.LONG - 0.1 for a, _ in long_heard), len(long_heard)),
        "beatTrust": song["beatTrust"], "beat": share(2 * hits, len(truth) + len(beats)), "bar": share(2 * bar_hits, len(piece.bars) + len(bars)),
        "section": share(len(match(true_cuts, cuts, bar * 1.1)), len(true_cuts)), "sectionExtra": len(cuts) - len(match(true_cuts, cuts, bar * 1.1)),
        "lead": share(sum(name_at(piece.leads, t) == name_at(heard_leads, t) for t in at), len(at)),
    }
    anything = together(tones)
    for one in song["charts"]:
        found = match(anything, one["presses"])
        row[one["level"]] = share(len(found), len(one["presses"]))
        row[one["level"] + "Rate"] = round(len(one["presses"]) / (piece.beats[-1] - piece.beats[0]), 2)
        row[one["level"] + "Melody"] = share(len(match(melody, one["presses"])), len(melody))
    return row


def run_case(task):
    name, seed, split, folder = task
    piece = pieces.make_case(name, seed)
    if split:
        from prova_voice.separate import separate
        from prova_voice.song_folder import WORDLESS_STEMS
        place = Path(folder) / f"{list(pieces.CASES).index(name):02d}-{seed}"
        place.mkdir(parents=True, exist_ok=True)
        soundfile.write(place / "mix.wav", piece.mix, pieces.RATE)
        separate(place / "mix.wav", place, WORDLESS_STEMS)
        stems = {source: load(place / f"{file}.wav") for file, source in STEMS.items()}
    else:
        stems = {source: librosa.resample(sound.astype(np.float32), orig_sr=pieces.RATE, target_sr=hearing.RATE, res_type="soxr_hq") for source, sound in piece.stems.items()}
    song = find_song(stems, name)
    return {**score(piece, song), "seed": seed}


COLUMNS = ("recall", "precision", "slip", "slip90", "pitch", "length", "longRecall", "longPrecision", "beat", "beatTrust", "bar", "section", "sectionExtra", "lead", "easy", "medium", "hard", "easyRate", "mediumRate", "hardRate")


def summary(rows):
    lines = [f"{'':18s}" + "".join(f"{name[:9]:>10s}" for name in COLUMNS)]
    names = list(dict.fromkeys(row["case"] for row in rows))
    for name in [*names, "HEPSİ"]:
        own = [row for row in rows if name in (row["case"], "HEPSİ")]
        means = [[row[column] for row in own if row[column] is not None] for column in COLUMNS]
        lines.append(f"{name:18s}" + "".join(f"{np.mean(values):10.2f}" if values else f"{'-':>10s}" for values in means))
    return "\n".join(lines)


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    parser = argparse.ArgumentParser(description="Nota bulmayı üretilmiş parçalarla ölçer.")
    parser.add_argument("--seeds", type=int, nargs="+", default=[101, 102, 103])
    parser.add_argument("--cases", nargs="+", default=list(pieces.CASES))
    parser.add_argument("--split", type=Path, help="kanalları gerçekten ayırarak ölç; ara dosyalar bu klasöre yazılır")
    parser.add_argument("--json", type=Path, help="satırları bu dosyaya yaz")
    asked = parser.parse_args()
    tasks = [(name, seed, bool(asked.split), str(asked.split)) for seed in asked.seeds for name in asked.cases]
    if asked.split:
        rows = [run_case(task) for task in tasks]
    else:
        with ProcessPoolExecutor(4) as pool:
            rows = list(pool.map(run_case, tasks))
    if asked.json:
        asked.json.write_text(json.dumps(rows, ensure_ascii=False, indent=1), encoding="utf-8")
    print(summary(rows))


if __name__ == "__main__":
    main()
