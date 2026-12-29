"""Bir kaydın içindeki notaları bulur: ne zaman başladıkları, ne kadar sürdükleri ve perdeleri."""
from dataclasses import dataclass
from functools import lru_cache

import librosa
import numpy as np
from scipy.ndimage import maximum_filter1d, median_filter, uniform_filter1d
from scipy.signal import fftconvolve, find_peaks

from ..voice import RATE

HOP = 256
SEC = HOP / RATE
FINE = 64
LOW, HIGH = 28, 98
STEP = 3
BINS = 88 * STEP
ROUNDS = 50
SPARSE = 0.002
LEAST = 1e-6
EARLY = 0.009
RENEWED = 0.035


@dataclass
class Heard:
    """Duyulan bir nota."""
    start: float
    end: float
    pitch: float
    power: float
    attack: float = 0.0


def shape_of(sound):
    return np.abs(librosa.vqt(sound, sr=RATE, hop_length=HOP, fmin=librosa.midi_to_hz(28), n_bins=BINS, bins_per_octave=12 * STEP, gamma=12)).astype(np.float32)


@lru_cache(maxsize=1)
def tone_shapes():
    """Her perdenin üç ayrı tınıdaki izi ve perdesiz gürültünün izleri."""
    size = 64 * HOP
    at, rng, sounds, owners = np.arange(size) / RATE, np.random.default_rng(0), [], []
    for pitch in range(LOW, HIGH + 1):
        base = librosa.midi_to_hz(pitch)
        for slope, evens in ((0.7, 1), (1.4, 1), (2.6, 1), (1.0, 0.1)):
            parts = [n for n in range(1, 20) if n * base < 10500]
            sounds.append(sum(n ** -slope * (1 if n % 2 else evens) * np.sin(2 * np.pi * n * base * at + rng.uniform(0, 6.28)) for n in parts))
            owners.append(pitch - LOW)
    seen = shape_of(np.concatenate(sounds).astype(np.float32))
    shapes = [seen[:, 64 * i + 24: 64 * i + 40].mean(axis=1) for i in range(len(sounds))]
    places = np.arange(BINS) / BINS
    for middle in (0.0, 0.25, 0.5, 0.75, 1.0):
        shapes.append(np.exp(-((places - middle) / 0.18) ** 2))
        owners.append(-1)
    table = np.array(shapes, np.float32).T + 1e-6
    return table / table.sum(axis=0), np.array(owners)


def pitch_powers(sound):
    """Her karede her perdenin gücü (perde, kare)."""
    seen = shape_of(sound)
    seen = seen / (np.percentile(seen.sum(axis=0), 95) + 1e-9)
    table, owners = tone_shapes()
    power = np.maximum(table.T @ seen, LEAST)
    whole = table.sum(axis=0)[:, None] + SPARSE
    made, turn = np.empty_like(seen), np.empty_like(power)
    for _ in range(ROUNDS):
        np.matmul(table, power, out=made)
        made += LEAST
        np.divide(seen, made, out=made)
        np.matmul(table.T, made, out=turn)
        turn /= whole
        power *= turn
    joined = np.zeros((HIGH - LOW + 1, seen.shape[1]), np.float32)
    for row, owner in zip(power, owners):
        if owner >= 0:
            joined[owner] += row
    return joined


def strike_curve(sound):
    """Titreşimden etkilenmeyen, yeni ses girişlerini gösteren eğri; kare aralığı FINE örnek."""
    seen = librosa.feature.melspectrogram(y=sound, sr=RATE, n_fft=1024, hop_length=FINE, n_mels=96, fmin=60, fmax=10000, power=1)
    seen = np.log1p(200 * seen / (np.percentile(seen, 99.5) + 1e-9))
    wide = maximum_filter1d(seen, 3, axis=0)
    lag = 8
    rise = np.maximum(0, seen[:, lag:] - wide[:, :-lag]).mean(axis=0)
    return uniform_filter1d(np.pad(rise, (lag // 2, lag - lag // 2)), 3)


def strikes(curve):
    """Girişlerin saniyesi ve belirginliği (0-1)."""
    span = FINE / RATE
    floor = median_filter(curve, int(0.5 / span) | 1, mode="nearest")
    scale = np.maximum(maximum_filter1d(uniform_filter1d(curve, 5), int(6 / span)), max(0.12, 0.25 * curve.max()))
    clear = (curve - floor) / scale
    peaks, _ = find_peaks(clear, height=0.12, distance=int(0.05 / span), prominence=0.08)
    return peaks * span + EARLY, np.clip(clear[peaks], 0, 1)


def pitch_lines(sound, start, end, pitch):
    """Tek bir perdenin ilk beş harmoniğinin kısa pencereyle ölçülen güçleri ve ilk karenin saniyesi."""
    first, last = max(0, int(start * RATE)), min(len(sound), int(end * RATE))
    piece = sound[first:last]
    if len(piece) < 400:
        return np.zeros((1, 1)), start
    at = np.arange(len(piece)) / RATE
    size = int(0.036 * RATE)
    window = np.hanning(size) / size
    tones = 440 * 2 ** ((pitch - 69) / 12) * np.arange(1, 6)
    waves = piece * np.exp(-2j * np.pi * tones[tones < RATE * 0.45][:, None] * at)
    return np.abs(fftconvolve(waves, window[None], "same", axes=1)[:, ::FINE]), first / RATE


def renewed(sound, curve, at, pitch):
    """Süren bir perde bu anda yeniden mi çalındı; titreşen seste harmonikler ayrı ayrı oynadığı için ortalamaları çukurlaşmaz."""
    lines, first = pitch_lines(sound, at - 0.12, at + 0.12, pitch)
    middle = int((at - first) * RATE / FINE)
    if middle < 5 or lines.shape[1] < middle + 15:
        return False
    after = lines[:, middle: middle + 27].max(axis=1)
    heard = after > 0.04 * after.max()
    line = (lines[heard] / after[heard][:, None]).mean(axis=0)
    dip = 1 - line[max(0, middle - 16): middle + 5].min() / line[middle: middle + 27].max()
    frame = int(at * RATE / FINE)
    return dip > 0.25 and dip * curve[max(0, frame - 12): frame + 12].max(initial=0) > RENEWED


def birth_of(sound, about, pitch):
    """Notanın sesinin gerçekten yükselmeye başladığı an."""
    lines, first = pitch_lines(sound, about - 0.09 - 0.05, about + 0.09 + 0.05, pitch)
    line = np.sqrt((lines ** 2).sum(axis=0))
    if len(line) < 12:
        return about
    span = FINE / RATE
    edge = int(0.03 / span)
    line = line[edge:-edge] if len(line) > 3 * edge else line
    offset = first + edge * span
    middle = np.clip(int((about - offset) / span), 1, len(line) - 1)
    before, after = line[: middle + int(0.03 / span)].min(), line[middle:].max()
    if after <= before * 1.15:
        return about
    top = middle + int(np.argmax(line[middle:] >= before + 0.6 * (after - before)))
    level = before + 0.15 * (after - before)
    low = top
    while low > 0 and line[low] > level:
        low -= 1
    return offset + low * span


def find_notes(sound):
    """Kayıttaki bütün notaları, aynı anda çalınanlar dahil, bulur."""
    if np.abs(sound).max(initial=0) < 1e-4:
        return []
    power = pitch_powers(sound)
    top = np.percentile(power.max(axis=0), 95) + 1e-9
    power = power / top
    curve = strike_curve(sound)
    times, clear = strikes(curve)
    smooth = uniform_filter1d(power, 3, axis=1)
    found = []
    for row in range(len(power)):
        line = smooth[row]
        if line.max() < 0.08:
            continue
        found += row_notes(sound, curve, line, row + LOW, times, clear, smooth)
    found += repeats(sound, curve, found, times, clear, smooth)
    return drop_ghosts(sorted(found, key=lambda note: note.start))


def repeats(sound, curve, notes, times, clear, power):
    """Aynı perdede hızla yinelenen notalar perde gücünde birleşir; ses girişinde gücü yeniden yükselen perdeye yeni nota açar."""
    fresh = []
    starts, powers = np.array([note.start for note in notes]), np.array([note.power for note in notes])
    for at, strength in zip(times, clear):
        if strength < 0.15:
            continue
        frame = min(int((at + 0.03) / SEC), power.shape[1] - 1)
        level = power[:, frame]
        known = powers[np.abs(starts - at) < 0.045].max(initial=0)
        if known > 0.5 * level.max():
            continue
        best = None
        for row in np.argsort(-level)[:4]:
            if level[row] < max(0.12, 0.4 * level.max()):
                continue
            if renewed(sound, curve, at, int(row) + LOW):
                best = int(row)
                break
        if best is None:
            continue
        pitch, end = best + LOW, float(at) + 0.05
        for note in notes + fresh:
            if note.pitch == pitch and note.start < at < note.end:
                end, note.end = max(end, note.end), float(at)
        fresh.append(Heard(float(at), end, pitch, float(level[best]), float(strength)))
    return fresh


def row_notes(sound, curve, line, pitch, times, clear, power):
    notes, lag = [], 4
    rise = np.pad(np.maximum(0, line[lag:] - line[:-lag]), (lag // 2, lag - lag // 2))
    peaks, _ = find_peaks(rise, height=0.05, distance=5)
    row = pitch - LOW
    for peak in peaks:
        ahead = line[peak: peak + 9].max()
        behind = line[max(0, peak - 6): peak + 1].min()
        if ahead < 0.08 or ahead - behind < 0.35 * ahead:
            continue
        about = peak * SEC
        near = np.flatnonzero(np.abs(times - about) < 0.06)
        strike = near[np.argmax(clear[near] - 3 * np.abs(times[near] - about))] if len(near) else None
        struck = strike is not None and clear[strike] > 0.25
        before = power[max(0, row - 1): row + 2, max(0, peak - 24): max(1, peak - 2)].max(axis=1)
        if not struck and before.max(initial=0) > 0.45 * ahead and not is_step(power, row, peak, ahead):
            continue
        end = peak + 4
        floor = max(0.04, 0.1 * ahead)
        while end < len(line) and line[end] > floor:
            end += 1
        start = float(times[strike]) if struck else birth_of(sound, about, pitch)
        if notes and (start - notes[-1].start < 0.07 or notes[-1].end > start - 0.02 and line[max(0, peak - 12): peak].max() > 0.3 * ahead and not renewed(sound, curve, start, pitch)):
            continue
        if notes:
            notes[-1].end = min(notes[-1].end, start)
        attack = float(clear[strike]) if strike is not None else 0.0
        notes.append(Heard(start, max(end * SEC, start + 0.05), pitch, float(line[peak: max(peak + 9, min(end, peak + 30))].max()), attack))
    return notes


def is_step(power, row, peak, ahead):
    """Ses bu perdeye yandakinden kalıcı olarak mı geçti, yoksa titreşip geri mi dönüyor."""
    if power[row, max(0, peak - 24): max(1, peak - 2)].max() > 0.45 * ahead:
        return False
    after = power[max(0, row - 1): row + 2, min(peak + 4, power.shape[1] - 1): peak + 20].mean(axis=1)
    own = 1 if row else 0
    return len(after) > own and after[own] >= 0.8 * after.max() and after[own] > 0.6 * ahead


def drop_ghosts(notes):
    """Daha güçlü bir notanın harmoniği ya da alt katı gibi duran zayıf notaları atar."""
    kept = []
    starts = np.array([note.start for note in notes])
    for i, note in enumerate(notes):
        near = notes[np.searchsorted(starts, note.start - 0.05): np.searchsorted(starts, note.start + 0.05)]
        rivals = [other for other in near if other is not note and other.power > note.power]
        ghost = any(note.pitch - other.pitch in (12, 19, 24, 28, 31, 34, 36) and note.power < 0.35 * other.power for other in rivals)
        ghost |= any(other.pitch - note.pitch in (12, 19, 24) and note.power < 0.3 * other.power for other in rivals)
        ghost |= any(abs(note.pitch - other.pitch) <= 1 and note.power < 0.6 * other.power for other in rivals)
        if note.attack < 0.25 and not ghost:
            sounding = notes[np.searchsorted(starts, note.start - 8): np.searchsorted(starts, note.start - 0.05)]
            ghost = any(note.pitch - other.pitch in (12, 19, 24, 28) and other.end > note.start + 0.05 and other.power > 2.5 * note.power for other in sounding)
        if not ghost:
            kept.append(note)
    return kept
