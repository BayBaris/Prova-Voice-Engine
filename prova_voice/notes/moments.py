"""Aynı anda çalınan notaları tek bir basış anında toplar ve melodiyi eşlikten ayırır."""
import numpy as np
from scipy.signal import butter, sosfilt

from .hearing import RATE, strike_curve, strikes

TOGETHER = 0.04
HITS = {"low": 36, "middle": 50, "high": 64}


def gather(notes, source):
    """Notaları basış anlarına çevirir; her anın perdesi, üstte kalan belirgin sestir."""
    groups = []
    for note in sorted(notes, key=lambda note: note.start):
        if groups and note.start - groups[-1][0].start < TOGETHER:
            groups[-1].append(note)
        else:
            groups.append([note])
    lead = [max(group, key=lambda note: note.power * (1 + 0.05 * (note.pitch - 60))) for group in groups]
    return mark_melody(set_trust([moment_of(group, note, source) for group, note in zip(groups, lead)]))


def moment_of(group, note, source):
    strongest = max(group, key=lambda other: other.power)
    start = note.start if note.attack or not strongest.attack else strongest.start
    return {"start": start, "end": max(note.end, start + 0.05), "pitch": note.pitch, "power": note.power, "attack": note.attack, "trust": 0.0, "source": source, "melody": True}


def set_trust(found):
    """Vurgulu başlayan nota güvenilirdir; vurgusuz başlayana, ancak çevresindeki sesler de yumuşak giriyorsa güvenilir."""
    starts = np.array([moment["start"] for moment in found])
    attacks = np.array([min(1, moment["attack"] / 0.8) for moment in found])
    powers = np.array([moment["power"] for moment in found])
    for moment, attack in zip(found, attacks):
        near = slice(np.searchsorted(starts, moment["start"] - 4), np.searchsorted(starts, moment["start"] + 4, side="right"))
        soft = 1 - np.average(attacks[near], weights=powers[near] + 1e-6)
        full = min(1, moment["power"] / 0.5)
        moment["trust"] = float(np.clip(0.1 + 0.2 * full + 0.7 * max(attack, 0.8 * soft ** 2 * full), 0, 1))
    return found


def mark_melody(found):
    """Çevresindeki melodinin belirgin biçimde altında kalan ya da çok zayıf olan anlar eşliktir."""
    starts = np.array([moment["start"] for moment in found])
    pitches = np.array([moment["pitch"] for moment in found])
    powers = np.array([moment["power"] for moment in found])
    for i, moment in enumerate(found):
        near = slice(np.searchsorted(starts, moment["start"] - 3), np.searchsorted(starts, moment["start"] + 3))
        top = np.average(pitches[near], weights=powers[near] ** 2 * (pitches[near] - pitches[near].min() + 1))
        earlier = found[np.searchsorted(starts, moment["start"] - 6): i]
        held = any(other["melody"] and other["end"] > moment["start"] + 0.2 and other["pitch"] > moment["pitch"] + 7 and other["power"] > 0.7 * moment["power"] for other in earlier)
        moment["melody"] = bool(moment["pitch"] > top - 11 and not held and moment["power"] > 0.3 * np.percentile(powers[near], 75))
    line = [moment for moment in found if moment["melody"]]
    for moment, following in zip(line, line[1:]):
        moment["end"] = max(moment["start"] + 0.05, min(moment["end"], following["start"]))
    return found


def drum_moments(sound):
    """Davuldaki vuruşlar; perde yerine kalın, orta ya da ince ses oluşu yazılır."""
    if np.abs(sound).max(initial=0) < 1e-4:
        return []
    times, clear = strikes(strike_curve(sound))
    bands = {"low": butter(4, 130, fs=RATE, output="sos"), "middle": butter(4, (160, 3500), "bandpass", fs=RATE, output="sos"), "high": butter(4, 6000, "highpass", fs=RATE, output="sos")}
    level = {}
    for name, band in bands.items():
        power = sosfilt(band, sound) ** 2
        level[name] = np.sqrt(np.convolve(power, np.ones(660) / 660, "full")[659:][: len(sound)])
    top = {name: np.percentile(line[::200], 98) + 1e-9 for name, line in level.items()}
    found = []
    for at, strength in zip(times, clear):
        here, before = min(int(at * RATE) + 60, len(sound) - 1), max(0, int((at - 0.05) * RATE))
        rise = {name: max(0, level[name][here] - level[name][before]) / top[name] for name in level}
        kind = "middle" if rise["middle"] > 0.35 else "low" if rise["low"] > 0.3 else "high"
        power = float(max(rise["low"], rise["middle"], 0.35 * rise["high"]))
        found.append({"start": float(at), "end": float(at) + 0.1, "pitch": HITS[kind], "power": min(1.0, power), "attack": float(strength), "trust": float(np.clip(0.3 + strength, 0, 1)), "source": "drums", "melody": kind != "high" and power > 0.3})
    return found
