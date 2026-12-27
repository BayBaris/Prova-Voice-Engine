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


def match_checks(song, checks):
    """Kayıtları, motorun yerleştirdiği haritada başlangıcı en yakın olan satırlarla eşler."""
    starts = [line["start"] for line in song["lines"]]
    found = {}
    for check in checks:
        away = [abs(start - check["start"]) for start in starts]
        index = int(np.argmin(away))
        if away[index] <= NEAR and (index not in found or away[index] < abs(starts[index] - found[index]["start"])):
            found[index] = check
    return found


def follow_checks(song, checks):
    """Elle verilen kaydırmaları haritaya işler; yerine oturmayan her kaydırmanın kaydını verir."""
    found = match_checks(song, checks)
    lost = [check for check in checks if not any(check is each for each in found.values())]
    moves = [(check, shift_line, (index, check["by"])) for index, check in found.items() if check["by"]]
    moves += [(check, shift_word, (index, move["word"], move["by"], move["text"])) for index, check in found.items() for move in check.get("words", [])]
    # Bir kaydırmanın yeri, komşusu kaydırılınca açılabilir; bu yüzden sığmayan yeniden denenir.
    while moves:
        waiting = [move for move in moves if not move[1](song, *move[2])]
        if len(waiting) == len(moves):
            break
        moves = waiting
    lost += [check for check, *_ in moves]
    return [check for check in checks for each in lost if each is check]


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


def shift_word(song, index, at, by, text):
    """Kelimeyi heceleriyle kaydırır; komşu kelimeye girecekse ya da kelime artık orada değilse dokunmaz ve False verir."""
    lines = song["lines"]
    words = lines[index]["words"]
    if at >= len(words) or words[at]["text"] != text:
        return False
    word = words[at]
    before = words[at - 1] if at else lines[index - 1]["words"][-1] if index else None
    after = words[at + 1] if at + 1 < len(words) else lines[index + 1]["words"][0] if index + 1 < len(lines) else None
    first, last = word["start"] + by, word["syllables"][-1]["start"] + by
    if first < (before["syllables"][-1]["start"] + APART if before else 0) or last > (after["start"] if after else song["duration"]) - APART:
        return False
    # Bitişik söylenen kelimeler taşınınca da bitişik kalır.
    joined_before = at > 0 and word["start"] - before["end"] < SAME
    joined_after = at + 1 < len(words) and after["start"] - word["end"] < SAME
    for part in word["syllables"]:
        part["start"], part["end"] = round(part["start"] + by, 3), round(part["end"] + by, 3)
    word["start"], word["trust"] = word["syllables"][0]["start"], 1.0
    limit = after["start"] if after else song["duration"]
    end_word(word, limit if joined_after else min(word["syllables"][-1]["end"], limit))
    if before:
        end_word(before, word["start"] if joined_before else min(before["end"], word["start"]))
        lines[index - (at == 0)]["end"] = lines[index - (at == 0)]["words"][-1]["end"]
    lines[index]["start"], lines[index]["end"] = words[0]["start"], words[-1]["end"]
    return True


def end_word(word, end):
    word["end"] = word["syllables"][-1]["end"] = end


def cut_end(line, limit):
    for part in (line, line["words"][-1], line["words"][-1]["syllables"][-1]):
        part["end"] = min(part["end"], limit)


def vocal_shape(folder, rate=50):
    """Vokalin saniyede 50 kareyle gücü, 0 ile 100 arası; ekrandaki ses çizimi bundan çıkar."""
    sound = np.abs(listen(folder / "work/vocals.wav").sound)
    step = 22050 // rate
    peaks = sound[:len(sound) // step * step].reshape(-1, step).max(axis=1)
    return np.clip(100 * peaks / (np.percentile(peaks, 99) + 1e-6), 0, 100).astype(int).tolist()
