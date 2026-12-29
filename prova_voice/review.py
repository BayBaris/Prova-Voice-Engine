import json

import numpy as np

from .ends import set_end, settle_ends
from .voice import listen

NEAR = 0.5
APART = 0.05
UNSURE = 0.8


def doubtful_lines(song, voice):
    """Harfleri net duyulmayan ya da kelimeleri sesle birlikte başlamayan satırların sıra numaraları."""
    scores = [np.mean([2 * word["trust"] + voice.peak(word["start"], 5) for word in line["words"]]) for line in song["lines"]]
    return [index for index, score in enumerate(scores) if score < UNSURE]


def read_checks(folder):
    """Elle bakılan satırlar: motorun bulduğu başlangıç ve ona eklenen kaydırma."""
    path = folder / "checks.json"
    return json.loads(path.read_text(encoding="utf-8")) if path.exists() else []


def write_checks(folder, checks):
    (folder / "checks.json").write_text(json.dumps(sorted(checks, key=lambda check: check["start"]), indent=1) + "\n", encoding="utf-8")


def match_checks(song, checks):
    """Kayıtları, motorun yerleştirdiği haritada başlangıcı en yakın olan satırlarla eşler."""
    return match_starts([line["start"] for line in song["lines"]], checks)


def match_starts(starts, checks):
    """Her başlangıca en yakın kaydı verir; hiçbirine yakın olmayan kayıt dışarıda kalır."""
    found = {}
    for check in checks:
        away = [abs(start - check["start"]) for start in starts]
        index = int(np.argmin(away))
        if away[index] <= NEAR and (index not in found or away[index] < abs(starts[index] - found[index]["start"])):
            found[index] = check
    return found


def follow_checks(song, checks):
    """Elle verilen kaydırmaları haritaya işler; yerine oturmayan her kaydırmanın kaydını verir.

    Bakılan satır, motor sonradan başka yere koysa bile elle verilen anda başlar."""
    found = match_checks(song, checks)
    lost = [check for check in checks if not any(check is each for each in found.values())]
    away = {index: round(check["start"] + check["by"] - song["lines"][index]["start"], 3) for index, check in found.items()}
    moves = [(check, shift_line, (song, index, away[index])) for index, check in found.items() if away[index]]
    moves += [(check, shift_word, (song, index, move["word"], move["by"], move["text"])) for index, check in found.items() for move in check.get("words", []) if move["by"]]
    lost += [check for check, *_ in settle_moves(moves)]
    return [check for check in checks for each in lost if each is check]


def settle_moves(moves):
    """Kaydırmaları (kayıt, işlev, değerleri) uygular, yerine oturmayanları verir; komşusu kayınca yer açılabildiği için sığmayan yeniden denenir."""
    while moves:
        waiting = [move for move in moves if not move[1](*move[2])]
        if len(waiting) == len(moves):
            break
        moves = waiting
    return moves


def apply_checks(song, checks, voice):
    """Kaydırmaları işler, bitişleri yeniden bulur, elle verilen bitişleri koyar; yerine oturmayan kaydırmaları verir."""
    found = match_checks(song, checks)
    lost = follow_checks(song, checks)
    settle_ends(song, voice)
    for index, check in found.items():
        words = song["lines"][index]["words"]
        for move in check.get("words", []):
            if "long" in move and move["word"] < len(words) and words[move["word"]]["text"] == move["text"]:
                set_end(song, index, move["word"], move["long"])
    return lost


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
    for part in word["syllables"]:
        part["start"], part["end"] = round(part["start"] + by, 3), round(part["end"] + by, 3)
    word["start"], word["trust"] = word["syllables"][0]["start"], 1.0
    lines[index]["start"] = words[0]["start"]
    return True


def vocal_shape(folder, rate=50):
    """Vokalin saniyede 50 kareyle gücü, 0 ile 100 arası; ekrandaki ses çizimi bundan çıkar."""
    sound = np.abs(listen(folder / "work/vocals.wav").sound)
    step = 22050 // rate
    peaks = sound[:len(sound) // step * step].reshape(-1, step).max(axis=1)
    return np.clip(100 * peaks / (np.percentile(peaks, 99) + 1e-6), 0, 100).astype(int).tolist()
