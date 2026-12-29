"""Sözsüz şarkının dört ölçülük parçaları, dinlenmesi iyi olacak yerleri ve elle verilen düzeltmeleri."""
from copy import deepcopy

import numpy as np

from ..review import APART, match_starts, settle_moves
from .chart import LONG, RELEASE

BARS = 4
BLIND_BAR = 2.0
EARLY = 0.02
NEAR_NOTE = 0.05
UNSURE = 0.7
MOST = 8
FEWEST = 4


def cut_phrases(song):
    """Şarkıyı dört ölçülük parçalara böler; ölçüsü bulunamayan şarkıda parçalar eşit uzunluktadır."""
    bars, length = song["bars"], song["duration"]
    bar = float(np.median(np.diff(bars))) if len(bars) > 1 else BLIND_BAR
    edges = [0.0]
    for at in bars[::BARS] if len(bars) > 1 else np.arange(0, length, BARS * bar).tolist():
        if at - edges[-1] >= bar and length - at >= bar:
            edges.append(at)
    kind = lambda at: next((one["kind"] for one in reversed(song["sections"]) if one["start"] <= at + EARLY), "A")
    return [{"start": start, "end": end, "kind": kind(start)} for start, end in zip(edges, edges[1:] + [length])]


def homes_of(song, phrases):
    """Her notanın içinde kaldığı parçanın sırası; ölçü başından az önce başlayan nota o ölçünündür."""
    found = np.searchsorted([phrase["start"] for phrase in phrases], [note["start"] + EARLY for note in song["notes"]], side="right") - 1
    return np.maximum(found, 0).tolist()


def pressed_notes(song):
    return {press["note"] for chart in song["charts"] for press in chart["presses"]}


def doubtful_phrases(song):
    """Basılan notalarının başı en az net duyulan parçalar; en çok MOST tanesi, şarkıdaki sırasıyla."""
    phrases = cut_phrases(song)
    homes, trusts = homes_of(song, phrases), [[] for _ in phrases]
    for chart in song["charts"]:
        if chart["level"] == "medium":
            for press in chart["presses"]:
                trusts[homes[press["note"]]].append(song["notes"][press["note"]]["trust"])
    scores = {index: np.mean(own) for index, own in enumerate(trusts) if len(own) >= FEWEST}
    return sorted(sorted((index for index in scores if scores[index] < UNSURE), key=scores.get)[:MOST])


def match_phrases(song, checks):
    return match_starts([phrase["start"] for phrase in cut_phrases(song)], checks)


def open_doubts(song, checks):
    """Dinlenmesi iyi olacak ama henüz bakılmamış parçalar."""
    seen = match_phrases(song, checks)
    return [index for index in doubtful_phrases(song) if index not in seen]


def find_gone(song, own, check):
    """Parçada elle kaldırılan basışların notaları ve artık karşılığı olmayan kayıtların sayısı."""
    if check.get("silent"):
        return set(own), 0
    gone, missing = set(), 0
    for entry in check.get("gone", []):
        away = {i: abs(song["notes"][i]["start"] - entry["at"]) for i in own if song["notes"][i]["source"] == entry["source"]}
        nearest = min(away, key=away.get, default=None)
        if nearest is None or away[nearest] > NEAR_NOTE:
            missing += 1
        else:
            gone.add(nearest)
    return gone, missing


def toggle_press(song, index, check, note):
    """Notanın basışını kaldırır, kalkmışsa geri koyar; bütün parça susmuşsa yalnız o basış döner."""
    homes = homes_of(song, cut_phrases(song))
    own = [i for i in pressed_notes(song) if homes[i] == index]
    if note not in own:
        raise ValueError("Böyle bir basış yok.")
    gone, _ = find_gone(song, own, check)
    check.pop("silent", None)
    check["gone"] = [{"at": song["notes"][i]["start"], "source": song["notes"][i]["source"]} for i in sorted(gone ^ {note})]


def set_silent(check, silent):
    """Parçanın bütün basışlarını susturur ya da geri koyar; tek tek kaldırılanlar unutulur."""
    check.pop("gone", None)
    check["silent"] = bool(silent)


def correct(placed, checks):
    """Motorun yerleştirdiği haritaya elle verilen düzeltmeleri işler.

    Düzeltilmiş haritayı, kaldırılan basışları da gösteren parçaları ve uygulanamayan kayıtları verir."""
    song = deepcopy(placed)
    notes, phrases = song["notes"], cut_phrases(song)
    homes, pressed = homes_of(song, phrases), pressed_notes(song)
    found = match_phrases(song, checks)
    lost = [check for check in checks if not any(check is each for each in found.values())]
    gone = set()
    for index, check in found.items():
        own, missing = find_gone(song, [i for i in pressed if homes[i] == index], check)
        gone |= own
        lost += [check] * missing
    kept = [[press["note"] for press in chart["presses"] if press["note"] not in gone] for chart in song["charts"]]

    shifts = [0.0] * len(phrases)
    starts = lambda own: [placed["notes"][i]["start"] + shifts[homes[i]] for i in own]

    def shift_phrase(index, by):
        shifts[index] = by
        if all(fits(starts(own), song["duration"]) for own in kept):
            return True
        shifts[index] = 0.0
        return False

    lost += [check for check, *_ in settle_moves([(check, shift_phrase, (index, check["by"])) for index, check in found.items() if check["by"]])]

    for i, note in enumerate(notes):
        by = shifts[homes[i]]
        if by and (i in pressed or note["lead"] and note["melody"]):
            note["start"], note["end"] = round(note["start"] + by, 3), round(note["end"] + by, 3)
    rows = [phrase | {"presses": {chart["level"]: [] for chart in song["charts"]}} for phrase in phrases]
    for chart in song["charts"]:
        place_presses(chart, notes, gone, [shifts[home] for home in homes])
        for press in chart["presses"]:
            rows[homes[press["note"]]]["presses"][chart["level"]].append(press | {"height": notes[press["note"]]["height"], "off": press["note"] in gone})
        chart["presses"] = [press for press in chart["presses"] if press["note"] not in gone]
    put_in_order(song)
    return song, rows, lost


def fits(starts, length):
    return not starts or starts[0] >= 0 and starts[-1] <= length and all(b - a >= APART for a, b in zip(starts, starts[1:]))


def place_presses(chart, notes, gone, shifts):
    """Basışları notalarının başına koyar; tutuş, sıradaki basışa yer bırakacak kadar kısalır."""
    following = np.inf
    for press in reversed(chart["presses"]):
        start, held = notes[press["note"]]["start"], press["end"] > press["start"]
        end = round(min(press["end"] + shifts[press["note"]], following - RELEASE), 3)
        press["start"], press["end"] = start, end if held and end - start >= LONG / 2 else start
        if press["note"] not in gone:
            following = start


def put_in_order(song):
    """Notaları başlangıcına göre dizer, basışların gösterdiği sırayı da buna uydurur."""
    order = sorted(range(len(song["notes"])), key=lambda i: song["notes"][i]["start"])
    places = {old: new for new, old in enumerate(order)}
    song["notes"] = [song["notes"][i] for i in order]
    for chart in song["charts"]:
        for press in chart["presses"]:
            press["note"] = places[press["note"]]
