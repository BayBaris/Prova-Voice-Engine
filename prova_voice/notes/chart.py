"""Notalardan üç zorluk için basılacak yerleri ve tuşlarını seçer."""
from dataclasses import dataclass

import numpy as np

LONG = 0.8
RELEASE = 0.12
SAME_KEY = 0.2
CLEAR = 0.25
LOUD = 0.3
AT_ONCE = 0.02
REACH = 0.3
SURE = 0.5
# Zor, Orta'nın bu kadar katından az basış istiyorsa ikisi oynarken ayırt edilmiyor.
APART = 1.4
# Orta seyrelirken en az Kolay'ın bu kadar katı kalır.
ABOVE_EASY = 1.15
FAINT = (1.4, 1.2, 1.0)


@dataclass(frozen=True)
class Level:
    name: str
    keys: str
    gap: float
    beats: float
    holds: bool
    least: float
    fill: float


LEVELS = (
    Level("easy", "FJ", 0.42, 0.9, False, 0.5, 4),
    Level("medium", "DFJK", 0.26, 0.45, True, 0.45, 4),
    Level("hard", "DFJK", 0.14, 0, True, 0.4, 2),
)


def beat_place(at, beats):
    """Anın vuruşa göre ağırlığı: vuruşta 1, yarımda 0,5, arada 0."""
    if len(beats) < 2:
        return 0.0
    i = int(np.clip(np.searchsorted(beats, at) - 1, 0, len(beats) - 2))
    part = (at - beats[i]) / (beats[i + 1] - beats[i])
    near = lambda place: abs(part - place) * (beats[i + 1] - beats[i]) < 0.05
    return 1.0 if near(0) or near(1) else 0.5 if near(0.5) else 0.0


def make_charts(notes, beats, attacks):
    """Üç zorluğun basışları, kolaydan zora. Zor Orta'ya fazla yakın çıkarsa Zor'a ara notalar eklenir, Orta'nın zayıf notaları çıkar."""
    easy, medium, hard = (make_chart(notes, beats, level, attacks) for level in LEVELS)
    size = lambda chart: len(chart["presses"])
    if size(hard) < APART * size(medium):
        hard = make_chart(notes, beats, LEVELS[2], attacks, full=True)
        thinner = (make_chart(notes, beats, LEVELS[1], attacks, faint) for faint in FAINT)
        medium = next((chart for chart in thinner if size(chart) >= ABOVE_EASY * size(easy)), medium)
    return [easy, medium, hard]


def make_chart(notes, beats, level, attacks, faint=0, full=False):
    """Basılacak yerler: hangi nota, hangi tuş, basılı tutma varsa ne zamana kadar.

    attacks her notanın başındaki vuruşun belirginliğidir; ağırlığı faint'i geçmeyen nota seçilmez, full ise boşluklara ara notalar eklenir.
    """
    pace = float(np.median(np.diff(beats))) if len(beats) > 1 else 0.5
    gap = max(level.gap, level.beats * pace)
    weigh = lambda note: note["power"] + 0.8 * beat_place(note["start"], beats) + 0.4 * min(1.5, note["end"] - note["start"]) + 0.8 * note["trust"]
    front = [i for i, note in enumerate(notes) if note["lead"] and note["melody"] and note["trust"] >= level.least and weigh(note) > faint]
    picked = pick(front, notes, gap, lambda note: weigh(note) - faint)
    picked = fill_gaps(picked, notes, gap, weigh, level.fill * pace)
    picked = swap_unheard(picked, notes, gap, weigh, attacks)
    if full:
        picked = add_between(picked, notes, weigh, attacks)
    lanes = lay_out([notes[i] for i in picked], len(level.keys))
    presses = []
    for order, (i, lane) in enumerate(zip(picked, lanes)):
        following = notes[picked[order + 1]]["start"] if order + 1 < len(picked) else np.inf
        end = min(notes[i]["end"], following - RELEASE)
        held = level.holds and notes[i]["long"] and end - notes[i]["start"] >= LONG
        presses.append({"note": i, "lane": lane, "start": notes[i]["start"], "end": round(float(end), 3) if held else notes[i]["start"]})
    return {"level": level.name, "keys": level.keys, "presses": presses}


def pick(order, notes, gap, weigh):
    """Aralarında en az gap kalacak biçimde toplam ağırlığı en yüksek notaları seçer."""
    if not order:
        return []
    starts = np.array([notes[i]["start"] for i in order])
    best, took = np.zeros(len(order) + 1), []
    for k, i in enumerate(order):
        free = int(np.searchsorted(starts, starts[k] - gap + 1e-6, side="right"))
        with_it = weigh(notes[i]) + best[free]
        took.append(free if with_it > best[k] else None)
        best[k + 1] = max(best[k], with_it)
    chosen, k = [], len(order)
    while k > 0:
        if took[k - 1] is None:
            k -= 1
        else:
            chosen.append(order[k - 1])
            k = took[k - 1]
    return chosen[::-1]


def fill_gaps(picked, notes, gap, weigh, silence):
    """Öndeki ses uzun süre susarsa araya öbür kaynakların belirgin seslerini koyar; tutulan notanın üstüne koymaz."""
    if not notes:
        return picked
    edges, extra = [None, *picked, None], []
    for a, b in zip(edges, edges[1:]):
        start = notes[a]["start"] if a is not None else notes[0]["start"] - gap
        stop = notes[b]["start"] if b is not None else notes[-1]["end"] + gap
        if a is not None and notes[a]["long"]:
            start = max(start, min(notes[a]["end"], stop))
        if stop - start < silence:
            continue
        spare = [i for i, note in enumerate(notes) if start + gap <= note["start"] <= stop - gap and note["melody"] and note["power"] > LOUD and note["trust"] > 0.4]
        extra += pick(spare, notes, max(gap, silence / 8), weigh)
    return sorted({*picked, *extra}, key=lambda i: notes[i]["start"])


def swap_unheard(picked, notes, gap, weigh, attacks):
    """Vuruşu duyulmayan basışın yerine yakındaki net vuruşu koyar; başka bir kaynak tam o anda vuruyorsa ya da araya sığan net vuruş yoksa basış kalır."""
    starts = np.array([note["start"] for note in notes])
    clear = np.array([attack >= CLEAR and note["power"] > LOUD for note, attack in zip(notes, attacks)], bool)
    tuneful = np.array([note["melody"] for note in notes], bool)
    kept = list(picked)
    for k, i in enumerate(kept):
        if attacks[i] >= CLEAR or (clear & (np.abs(starts - starts[i]) <= AT_ONCE)).any():
            continue
        first = max(starts[i] - REACH, starts[kept[k - 1]] + gap if k else 0)
        last = min(starts[i] + REACH, starts[kept[k + 1]] - gap if k + 1 < len(kept) else np.inf)
        spare = np.flatnonzero(clear & tuneful & (starts >= first) & (starts <= last))
        if len(spare):
            kept[k] = int(max(spare, key=lambda j: weigh(notes[j]) + 0.5 * notes[j]["lead"] - 2 * abs(starts[j] - starts[i])))
    return kept


def add_between(picked, notes, weigh, attacks):
    """Ardışık basışların arasına, sığıyorsa, vuruşu net duyulan başka notaları koyar; tutulan notanın üstüne koymaz."""
    clear = [i for i, note in enumerate(notes) if attacks[i] >= CLEAR and note["power"] > LOUD and note["trust"] >= SURE]
    extra = []
    for a, b in zip(picked, picked[1:]):
        start = notes[a]["end"] if notes[a]["long"] else notes[a]["start"]
        extra += pick([i for i in clear if start + SAME_KEY <= notes[i]["start"] <= notes[b]["start"] - SAME_KEY], notes, SAME_KEY, weigh)
    return sorted({*picked, *extra}, key=lambda i: notes[i]["start"])


def lay_out(notes, keys):
    """Tuşları melodinin yönüne göre dağıtır: ses çıkarsa sağa, inerse sola; hızlı yinelemeyi aynı parmağa vermez."""
    if not notes:
        return []
    starts = np.array([note["start"] for note in notes])
    pitches = np.array([note["pitch"] for note in notes], float)
    homes = []
    for at, pitch in zip(starts, pitches):
        near = pitches[np.abs(starts - at) < 5]
        low, high = near.min(), near.max()
        homes.append((pitch - low) / (high - low) * (keys - 1) if high - low >= 1 else (keys - 1) / 2)
    runs = 4
    cost = np.full((keys, runs), np.inf)
    cost[:, 0] = [abs(lane - homes[0]) for lane in range(keys)]
    back = []
    for k in range(1, len(notes)):
        wait, move = starts[k] - starts[k - 1], pitches[k] - pitches[k - 1]
        if notes[k]["source"] != notes[k - 1]["source"]:
            move = 0
        following, came = np.full((keys, runs), np.inf), {}
        for lane in range(keys):
            for old in range(keys):
                step = lane - old
                price = 0.5 * abs(lane - homes[k])
                if step == 0:
                    price += (30 if wait < SAME_KEY else 0) + (1.6 if abs(move) >= 1 else -0.4)
                elif abs(move) < 1:
                    price += 0.8 * abs(step)
                elif step * move < 0:
                    price += 5 if wait < 1.5 else 1.5
                price += 0.35 * max(0, abs(step) - 1) * (abs(move) < 5)
                for run in range(runs):
                    kept = min(run + 1, runs - 1) if step == 0 else 0
                    total = cost[old, run] + price + (2.5 * run if step == 0 else 0)
                    if total < following[lane, kept]:
                        following[lane, kept] = total
                        came[lane, kept] = (old, run)
        cost = following
        back.append(came)
    state = np.unravel_index(int(cost.argmin()), cost.shape)
    lanes = [int(state[0])]
    for came in reversed(back):
        state = came[int(state[0]), int(state[1])]
        lanes.append(int(state[0]))
    return lanes[::-1]
