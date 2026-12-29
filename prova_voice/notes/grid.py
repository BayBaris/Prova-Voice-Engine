"""Vuruşları, ölçü başlarını ve şarkının bölümlerini bulur; hızlanan ya da yavaşlayan şarkıyı izler."""
import librosa
import numpy as np
from scipy.ndimage import gaussian_filter1d

from ..voice import HOP, RATE, SEC

PACES = np.geomspace(55, 210, 120)


def flux(sound):
    return librosa.onset.onset_strength(y=sound, sr=RATE, hop_length=HOP, aggregate=np.mean)


def beat_cue(sounds, found):
    """Vuruş arayan eğri: seslerdeki ani girişlerle bulunan notaların başlangıçları."""
    lines = [flux(sound) for sound in sounds]
    size = min(len(line) for line in lines)
    cue = sum(line[:size] / (line.std() + 1e-9) for line in lines)
    struck = np.zeros(size)
    for moment in found:
        at = int(moment["start"] / SEC)
        if at < size:
            struck[at] += min(1, moment["power"]) * (0.5 + min(1, moment["end"] - moment["start"]))
    struck = gaussian_filter1d(struck, 1.5)
    return cue / (cue.std() + 1e-9) + struck / (struck.std() + 1e-9)


def pace_curve(strength):
    """Her karede dakikadaki vuruş sayısı; komşu kareler arasında yavaş değişir."""
    size = round(6 / SEC)
    gram = librosa.feature.tempogram(onset_envelope=strength, sr=RATE, hop_length=HOP, win_length=size)[:, ::20]
    lags = 60 / PACES / SEC
    pick = lambda scale: np.array([np.interp(lags * scale, np.arange(len(gram)), column) for column in gram.T])
    score = pick(1) + 0.5 * pick(2) + 0.25 * pick(0.5) + 0.25 * pick(4)
    score = score * np.exp(-0.5 * (np.log2(PACES / 112) / 0.75) ** 2)
    score = score / (score.max(axis=1, keepdims=True) + 1e-9)
    jump = 0.09 * np.abs(np.arange(len(PACES))[:, None] - np.arange(len(PACES))[None])
    path = gaussian_filter1d(np.log(PACES[best_path(score, jump)]), 6)
    return np.exp(np.interp(np.arange(len(strength)), np.arange(len(path)) * 20, path))


def best_path(score, jump):
    """Her satırda bir sütun seçer; puanların toplamından geçiş bedelleri çıkınca en yüksek kalan yolu verir."""
    best, back = score[0], []
    for row in score[1:]:
        whole = best[None] - jump
        back.append(whole.argmax(axis=1))
        best = whole.max(axis=1) + row
    path = [int(best.argmax())]
    for row in reversed(back):
        path.append(int(row[path[-1]]))
    return path[::-1]


def hold_pace(paces):
    """Şarkının çoğu tek hızdaysa ondan sapan yerleri o hıza çeker; hızlanan şarkıyı olduğu gibi bırakır."""
    near = lambda pace: np.abs(np.log(paces / pace)) < 0.04
    main = max(PACES, key=lambda pace: near(pace).sum())
    if near(main).mean() < 0.4:
        return paces
    at = np.flatnonzero(near(main))
    return np.interp(np.arange(len(paces)), at, paces[at])


def fit_of(beats, starts):
    """Girişler vuruşu üçe ve dörde bölen yerlere ne kadar oturuyor (0-1)."""
    beats, starts = np.array(beats), np.array(starts)
    starts = starts[(starts > beats[0]) & (starts < beats[-1])] if len(beats) > 1 else starts[:0]
    if len(starts) < 8:
        return {3: 0.0, 4: 0.0}
    index = np.searchsorted(beats, starts, side="right") - 1
    place = (starts - beats[index]) / np.diff(beats)[index]
    return {parts: float(abs(np.exp(2j * np.pi * place * parts).mean())) for parts in (3, 4)}


def find_beats(strength, length, starts):
    """Vuruşlar, düzenleri (0-1) ve vuruşun kaça bölündüğü; noktalı ritme kanan tempoyu girişlere bakarak düzeltir."""
    heard, best = pace_curve(strength), None
    held = hold_pace(heard)
    for paces, turn in ((held, 1), (heard, 1), (held, 3 / 4), (held, 4 / 3), (held, 2 / 3), (held, 3 / 2)):
        if turn != 1 and not 60 < np.median(paces) * turn < 190:
            continue
        beats, steady = follow(strength, length, paces * turn)
        fit = fit_of(beats, starts)
        firm = np.mean([around(strength, at) for at in beats]) / (strength.mean() + 1e-9) if beats else 0
        worth = firm * (0.5 + max(fit.values()))
        if best is None or worth > 1.15 * best[0]:
            best = worth, beats, steady, 3 if fit[3] > fit[4] + 0.2 else 4
    return best[1:]


def around(line, at):
    """Eğrinin, verilen saniyenin hemen çevresindeki en yüksek değeri."""
    return line[max(0, int(at / SEC) - 4): max(0, int(at / SEC) + 5)].max(initial=0)


def follow(strength, length, paces):
    _, beats = librosa.beat.beat_track(onset_envelope=strength, sr=RATE, hop_length=HOP, bpm=paces, tightness=200, trim=False)
    if len(beats) < 9:
        return [], 0.0
    times = beats * SEC
    smooth = []
    for i in range(len(times)):
        near = np.arange(max(0, i - 4), min(len(times), i + 5))
        smooth.append(np.polyval(np.polyfit(near - i, times[near], 2 if len(near) > 6 else 1), 0))
    smooth = np.array(smooth)
    first, last = np.diff(smooth[:4]).mean(), np.diff(smooth[-4:]).mean()
    whole = np.concatenate([np.arange(smooth[0] - first, 0, -first)[::-1], smooth, np.arange(smooth[-1] + last, length, last)])
    middles = (smooth[1:] + smooth[:-1]) / 2
    on, off = np.mean([around(strength, at) for at in smooth]), np.mean([around(strength, at) for at in middles])
    even = 1 - min(1, 4 * float(np.median(np.abs(times - smooth)) / np.median(np.diff(smooth))))
    return [float(at) for at in whole], float(np.clip(even * (0.4 + 0.6 * np.clip(on / (off + 1e-9) - 0.8, 0, 1)), 0, 1))


def per_beat(values, beats):
    """Kare özelliklerinin her vuruş boyunca ortalaması (vuruş, özellik)."""
    edges = np.clip((np.array(beats) / SEC).astype(int), 0, values.shape[1])
    return np.array([values[:, a: max(a + 1, b)].mean(axis=1) if a < values.shape[1] else np.zeros(len(values)) for a, b in zip(edges, edges[1:])])


def find_bars(beats, harmony, low):
    """Ölçü kaç vuruş ve hangi vuruşla başlıyor: akorun ve basın değiştiği vuruşlar kazanır."""
    chords = per_beat(harmony, beats)
    chords = chords / (np.linalg.norm(chords, axis=1, keepdims=True) + 1e-9)
    change = np.concatenate([[0], 1 - (chords[1:] * chords[:-1]).sum(axis=1)])
    thump = np.array([around(low, at) for at in beats[:-1]])
    even = lambda line: (line - line.mean()) / (line.std() + 1e-9)
    cue = even(change) + 0.5 * even(thump)
    best = (-np.inf, 4, 0)
    for size in (4, 3):
        for first in range(size):
            on = np.arange(first, len(cue), size)
            off = np.setdiff1d(np.arange(len(cue)), on)
            best = max(best, ((cue[on].mean() - cue[off].mean()) * np.sqrt(len(on)) * (1.1 if size == 4 else 1), size, first))
    return best[1], best[2]


def busyness(found, size):
    """Her kaynağın ne sıklıkta çaldığı ve melodisinin ne kadar tiz olduğu (özellik, kare)."""
    rows = []
    for moments in found.values():
        line = [moment for moment in moments if moment["melody"]]
        if len(line) < 4:
            continue
        frames = np.clip([int(moment["start"] / SEC) for moment in line], 0, size - 1)
        often = np.zeros(size)
        np.add.at(often, frames, 1)
        rows.append(gaussian_filter1d(often, 0.6 / SEC))
        rows.append(gaussian_filter1d(np.interp(np.arange(size), frames, [moment["pitch"] for moment in line]), 0.6 / SEC))
    return np.array(rows) if rows else np.zeros((1, size))


def find_sections(beats, size, first, features):
    """Ölçülerin birbirine benzerliğinden bölüm değişimlerini bulur, benzer bölümlere aynı harfi verir."""
    bars = list(range(first, len(beats) - size // 2, size))
    if len(bars) < 9:
        return [{"start": 0.0, "kind": "A"}]
    table = []
    for values, weight, even in features:
        rows = per_beat(values, [beats[at] for at in bars])
        rows = rows - rows.mean(axis=0)
        rows = rows / ((rows.std() if even else rows.std(axis=0)) + 1e-9)
        table.append(weight * rows / np.sqrt(rows.shape[1]))
    table = np.hstack(table)
    apart = ((table[:, None] - table[None]) ** 2).sum(axis=2)
    alike = np.exp(-apart / (np.median(apart) + 1e-9))
    count, reach = len(table), 4
    news = np.zeros(count)
    for at in range(2, count - 1):
        size_here = min(reach, at, count - at)
        a, b = slice(at - size_here, at), slice(at, at + size_here)
        news[at] = alike[a, a].mean() / 2 + alike[b, b].mean() / 2 - alike[a, b].mean()
    limit = max(0.12, news.mean() + 0.5 * news.std())
    cuts = [0]
    for at in np.argsort(-news):
        if news[at] > limit and all(abs(at - cut) >= 4 for cut in cuts) and count - at >= 3:
            cuts.append(int(at))
    cuts = sorted(cuts)
    kinds, means = [], []
    for a, b in zip(cuts, cuts[1:] + [count]):
        mean = table[a:b].mean(axis=0)
        gaps = [((mean - other) ** 2).sum() for other in means]
        if gaps and min(gaps) < 0.3 * np.median(apart):
            kinds.append(int(np.argmin(gaps)))
        else:
            kinds.append(len(means))
            means.append(mean)
    return [{"start": 0.0 if at == 0 else beats[bars[at]], "kind": chr(65 + min(kind, 25))} for at, kind in zip(cuts, kinds)]
