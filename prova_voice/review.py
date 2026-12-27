import json

import numpy as np

from .voice import listen

SAME = 0.006
NEAR = 0.5
APART = 0.05
UNSURE = 0.7


def doubtful_lines(song, voice):
    """Harfleri net duyulmayan ya da kelimeleri sesle birlikte başlamayan satırların sıra numaraları."""
    scores = [np.mean([word["trust"] + voice.peak(word["start"], 5) for word in line["words"]]) for line in song["lines"]]
    return [index for index, score in enumerate(scores) if score < UNSURE]


def read_checks(folder):
    """Elle bakılan satırlar: motorun bulduğu başlangıç ve ona eklenen kaydırma."""
    path = folder / "checks.json"
    return json.loads(path.read_text(encoding="utf-8")) if path.exists() else []


def write_checks(folder, checks):
    (folder / "checks.json").write_text(json.dumps(sorted(checks, key=lambda check: check["start"]), indent=1) + "\n", encoding="utf-8")


def follow_checks(song, checks):
    """Elle verilen kaydırmaları haritaya işler; artık karşılığı olmayanları verir."""
    starts = [line["start"] for line in song["lines"]]
    lost = []
    for check in checks:
        index = min(range(len(starts)), key=lambda index: abs(starts[index] - check["start"]))
        if abs(starts[index] - check["start"]) > NEAR or not shift_line(song, index, check["by"]):
            lost.append(check)
    return lost


def find_check(checks, start):
    return next((check for check in checks if abs(check["start"] + check["by"] - start) < SAME), None)


def shift_line(song, index, by):
    """Satırı bütün heceleriyle kaydırır; komşu satırın sözüne girecekse dokunmaz ve False verir."""
    lines = song["lines"]
    line = lines[index]
    before = lines[index - 1] if index else None
    after = lines[index + 1] if index + 1 < len(lines) else None
    if by < 0 and line["start"] + by < (before["words"][-1]["syllables"][-1]["start"] + APART if before else 0):
        return False
    if by > 0 and after and line["words"][-1]["syllables"][-1]["start"] + by > after["start"] - APART:
        return False
    for part in (line, *line["words"], *(syllable for word in line["words"] for syllable in word["syllables"])):
        part["start"], part["end"] = round(part["start"] + by, 3), round(part["end"] + by, 3)
    if before:
        cut_end(before, line["start"])
    if after:
        cut_end(line, after["start"])
    return True


def cut_end(line, limit):
    for part in (line, line["words"][-1], line["words"][-1]["syllables"][-1]):
        part["end"] = min(part["end"], limit)


def vocal_shape(folder, rate=50):
    """Vokalin saniyede 50 kareyle gücü, 0 ile 100 arası; ekrandaki ses çizimi bundan çıkar."""
    sound = np.abs(listen(folder / "work/vocals.wav").sound)
    step = 22050 // rate
    peaks = sound[:len(sound) // step * step].reshape(-1, step).max(axis=1)
    return np.clip(100 * peaks / (np.percentile(peaks, 99) + 1e-6), 0, 100).astype(int).tolist()
