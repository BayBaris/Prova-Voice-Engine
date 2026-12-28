"""Notaları önceden bilinen deneme parçaları üretir."""
from dataclasses import dataclass, field

import numpy as np
from scipy.signal import butter, fftconvolve, sosfilt

RATE = 44100
MAJOR = np.array([0, 2, 4, 5, 7, 9, 11])
CHORDS = {"A": [0, 5, 3, 4], "B": [3, 4, 5, 0]}


@dataclass
class Tone:
    start: float
    end: float
    pitch: float
    loud: float
    source: str
    melody: bool = False


@dataclass
class Piece:
    name: str
    beats: list
    bars: list
    sections: list
    leads: list
    tones: list
    stems: dict = field(default_factory=dict)

    @property
    def mix(self):
        return sum(self.stems.values())


def hertz(pitch):
    return 440 * 2 ** ((pitch - 69) / 12)


def fade(sound, attack, release):
    rise, fall = max(2, int(attack * RATE)), max(2, int(release * RATE))
    sound[:rise] *= 0.5 - 0.5 * np.cos(np.pi * np.arange(rise) / rise)
    sound[-fall:] *= 0.5 + 0.5 * np.cos(np.pi * np.arange(fall) / fall)
    return sound


def piano(pitch, length, rng):
    at = np.arange(int((length + 0.09) * RATE)) / RATE
    base, sound = hertz(pitch), np.zeros(len(at))
    for part in range(1, 14):
        tone = part * base * np.sqrt(1 + 0.0004 * part * part)
        if tone > 15000:
            break
        speed = 0.7 + base / 500 + 0.35 * part
        sound += part ** -1.25 * np.exp(-speed * at) * np.sin(2 * np.pi * tone * at + rng.uniform(0, 6.28))
    knock = rng.normal(size=len(at)) * np.exp(-at / 0.006) * 0.25
    return fade(sound + knock, 0.003, 0.09)


def strings(pitch, length, rng):
    at = np.arange(int((length + 0.12) * RATE)) / RATE
    sway = np.clip((at - 0.2) / 0.3, 0, 1) * 0.12 * np.sin(2 * np.pi * 5.6 * at + rng.uniform(0, 6.28))
    sound = np.zeros(len(at))
    for _ in range(3):
        phase = 2 * np.pi * np.cumsum(hertz(pitch + sway + rng.normal(0, 0.04))) / RATE
        for part in range(1, 16):
            if part * hertz(pitch) > 14000:
                break
            sound += part ** -1.15 * np.sin(part * phase + rng.uniform(0, 6.28))
    return fade(sound / 3, 0.08, 0.12)


def synth(pitch, length, rng):
    at = np.arange(int((length + 0.04) * RATE)) / RATE
    sound = sum(part ** -1.0 * np.sin(2 * np.pi * part * hertz(pitch) * at) for part in range(1, 14, 2) if part * hertz(pitch) < 14000)
    return fade(sound * (0.6 + 0.4 * np.exp(-at * 6)), 0.008, 0.04)


def flute(pitch, length, rng):
    at = np.arange(int((length + 0.08) * RATE)) / RATE
    sway = np.clip((at - 0.25) / 0.3, 0, 1) * 0.1 * np.sin(2 * np.pi * 5 * at)
    phase = 2 * np.pi * np.cumsum(hertz(pitch + sway)) / RATE
    sound = np.sin(phase) + 0.35 * np.sin(2 * phase) + 0.12 * np.sin(3 * phase) + rng.normal(0, 0.02, len(at))
    return fade(sound, 0.045, 0.08)


def guitar(pitch, length, rng):
    at = np.arange(int((length + 0.06) * RATE)) / RATE
    base = hertz(pitch)
    sound = sum(np.sin(np.pi * part * 0.17) / part * np.exp(-(1.2 + 0.5 * part) * at) * np.sin(2 * np.pi * part * base * at) for part in range(1, 18) if part * base < 15000)
    return fade(sound * 1.6, 0.002, 0.06)


def bass(pitch, length, rng):
    at = np.arange(int((length + 0.05) * RATE)) / RATE
    sound = sum(part ** -1.4 * np.sin(2 * np.pi * part * hertz(pitch) * at) for part in range(1, 8))
    return fade(sound * np.exp(-1.1 * at), 0.006, 0.05)


def drum(kind, rng):
    at = np.arange(int(0.3 * RATE)) / RATE
    noise = rng.normal(size=len(at))
    if kind == "kick":
        sound = np.sin(2 * np.pi * (50 * at + 70 * 0.03 * (1 - np.exp(-at / 0.03)))) * np.exp(-at / 0.09) + 0.1 * noise * np.exp(-at / 0.003)
    elif kind == "snare":
        sound = 0.5 * np.sin(2 * np.pi * 190 * at) * np.exp(-at / 0.05) + 0.45 * sosfilt(butter(2, 900, "highpass", fs=RATE, output="sos"), noise) * np.exp(-at / 0.07)
    else:
        sound = 0.35 * sosfilt(butter(4, 7000, "highpass", fs=RATE, output="sos"), noise) * np.exp(-at / 0.03)
    return fade(sound, 0.001, 0.05)


VOICES = {"piano": piano, "strings": strings, "synth": synth, "flute": flute, "guitar": guitar}
BREATH = {"strings": 0.09, "flute": 0.06}
DRUM_PITCH = {"kick": 36, "snare": 50, "hat": 64}
RHYTHMS = {
    "calm": [[2, 1, 1], [1, 1, 2], [2, 2], [3, 1]],
    "plain": [[1, 0.5, 0.5, 1, 1], [0.5, 0.5, 1, 0.5, 0.5, 1], [1, 1, 0.5, 0.5, 1], [1.5, 0.5, 1, 1]],
    "dense": [[0.25] * 16, [0.25] * 8 + [0.5] * 4, [0.5, 0.25, 0.25] * 4],
    "long": [[4], [3, 1], [2, 2]],
    "waltz": [[1, 1, 1], [2, 1], [1, 0.5, 0.5, 1], [3]],
}


def compose(name, seed, voice="piano", tempo=100, tempo_end=None, meter=4, rhythm="plain", backing=(), form="AABBA", human=0.0, high=72, room=0.12, lead=None, section_bars=4):
    """Bölümlerden kurulu bir parça; lead verilirse her bölümde öne çıkan kaynak odur, melodi susar."""
    rng = np.random.default_rng(seed)
    bars = section_bars * len(form)
    count = bars * meter
    pace = np.linspace(60 / tempo, 60 / (tempo_end or tempo), count + 1)
    beats = 0.6 + np.concatenate([[0], np.cumsum(pace)])[: count + 1]
    when = lambda beat: float(np.interp(beat, np.arange(len(beats)), beats))
    key, tones, tunes = int(rng.integers(-4, 4)), [], {}
    scale = lambda step: key + 12 * (step // 7) + MAJOR[step % 7]
    for part, letter in enumerate(form):
        front = (lead or ["other"] * len(form))[part]
        style = {"A": rhythm, "B": "plain" if rhythm in ("dense", "calm", "long") else "dense"}[letter] if meter == 4 else rhythm
        if letter not in tunes:
            tune, step = [], int(rng.integers(0, 7))
            for bar in range(section_bars):
                chord = CHORDS[letter][bar % 4]
                at = bar * meter
                for size in RHYTHMS[style][rng.integers(len(RHYTHMS[style]))]:
                    step = int(np.clip(step + rng.choice([-3, -2, -1, -1, 0, 1, 1, 2, 3]), -3 + 3 * (letter == "B"), 9))
                    if at % meter == 0:
                        step = min((chord + shift for shift in (-7, -5, -3, 0, 2, 4, 7, 9)), key=lambda s: abs(s - step))
                    tune.append((at, size, step))
                    at += size
            tunes[letter] = tune
        first = part * section_bars * meter
        if front == "other":
            for order, (at, size, step) in enumerate(tunes[letter]):
                again = order + 1 < len(tunes[letter]) and tunes[letter][order + 1][2] == step
                start = when(first + at) + rng.normal(0, human)
                end = max(start + 0.05, when(first + at + size) - (BREATH.get(voice, 0.02) if again or voice not in BREATH else 0))
                tones.append(Tone(start, end, high + scale(step), rng.uniform(0.75, 1), "other", True))
        for bar in range(section_bars):
            chord, base = CHORDS[letter][bar % 4], first + bar * meter
            if "chords" in backing and front == "other":
                for beat in range(0, meter, 2 if letter == "A" else 1):
                    for shift in (0, 2, 4):
                        tones.append(Tone(when(base + beat), when(base + beat + (2 if letter == "A" else 1)) - 0.03, high - 19 + scale(chord + shift), 0.3, "other"))
            if "bass" in backing or front == "bass":
                steps = np.arange(0, meter, 0.5 if front == "bass" or letter == "B" else 1)
                for beat in steps:
                    move = int(rng.choice([0, 2, 4, 7])) if front == "bass" else 0
                    tones.append(Tone(when(base + beat), when(base + beat + steps[1]) - 0.02, 36 + scale(chord + move), 1.0 if front == "bass" else 0.55, "bass", front == "bass"))
            if "drums" in backing or front == "drums":
                busy = front == "drums"
                for half in range(meter * (4 if busy else 2)):
                    beat = half / (4 if busy else 2)
                    kinds = ["hat"] * (beat % 0.5 == 0)
                    if beat % 1 == 0:
                        kinds.append("kick" if beat % 2 == 0 or meter == 3 and beat == 0 else "snare")
                    elif busy and rng.random() < 0.45:
                        kinds.append(rng.choice(["kick", "snare"]))
                    for kind in kinds:
                        at = when(base + beat)
                        tones.append(Tone(at, at + 0.1, DRUM_PITCH[kind], (0.9 if kind != "hat" else 0.35) * (1.2 if busy else 0.7), "drums", busy and kind != "hat"))
    parts = [when(index * section_bars * meter) for index in range(len(form))]
    fronts = lead or ["other"] * len(form)
    sections = [parts[i] for i in range(len(form)) if i == 0 or (form[i], fronts[i]) != (form[i - 1], fronts[i - 1])]
    leads = [(parts[i], (parts + [float(beats[-1])])[i + 1], (lead or ["other"] * len(form))[i]) for i in range(len(form))]
    piece = Piece(name, [float(at) for at in beats], [float(at) for at in beats[::meter]], sections, leads, sorted(tones, key=lambda tone: tone.start))
    return render(piece, voice, room, rng)


def render(piece, voice, room, rng):
    length = int((piece.beats[-1] + 2) * RATE)
    for tone in piece.tones:
        if tone.source == "drums":
            sound = drum({pitch: kind for kind, pitch in DRUM_PITCH.items()}[tone.pitch], rng)
        else:
            make = bass if tone.source == "bass" else VOICES[voice] if tone.melody else piano
            sound = make(tone.pitch, tone.end - tone.start, rng)
        track, at = piece.stems.setdefault(tone.source, np.zeros(length)), int(tone.start * RATE)
        sound = sound[: length - at]
        track[at: at + len(sound)] += tone.loud * sound
    if room:
        at = np.arange(int(1.1 * RATE)) / RATE
        echo = sosfilt(butter(1, 5000, fs=RATE, output="sos"), rng.normal(size=len(at))) * np.exp(-at / 0.22)
        echo[: int(0.012 * RATE)] = 0
        echo *= room / np.sqrt((echo ** 2).sum())
        piece.stems = {name: track + fftconvolve(track, echo)[:length] for name, track in piece.stems.items()}
    peak = np.abs(piece.mix).max() / 0.8
    piece.stems = {name: track / peak for name, track in piece.stems.items()}
    return piece


CASES = {
    "piyano, tek ses": dict(voice="piano", tempo=92),
    "piyano, akorlu": dict(voice="piano", tempo=112, backing=("chords",)),
    "yaylı, bağlı": dict(voice="strings", tempo=76, rhythm="calm", high=67),
    "yaylı, akorlu": dict(voice="strings", tempo=88, backing=("chords", "bass"), high=69),
    "flüt": dict(voice="flute", tempo=100, high=76),
    "gitar, akorlu": dict(voice="guitar", tempo=104, backing=("chords",), high=67),
    "uzun nota": dict(voice="strings", tempo=84, rhythm="long", backing=("chords",), high=69),
    "sık nota": dict(voice="synth", tempo=132, rhythm="dense"),
    "hızlanan": dict(voice="piano", tempo=80, tempo_end=150, backing=("chords", "bass")),
    "vals": dict(voice="piano", tempo=126, meter=3, rhythm="waltz", backing=("chords", "bass")),
    "insan eli": dict(voice="piano", tempo=96, human=0.022, backing=("chords",)),
    "davullu karışım": dict(voice="synth", tempo=124, backing=("chords", "bass", "drums")),
    "davullu, yaylı": dict(voice="strings", tempo=108, backing=("chords", "bass", "drums"), high=71),
    "öndeki değişen": dict(voice="synth", tempo=116, backing=("chords", "bass", "drums"), form="ABAA", lead=["other", "drums", "other", "bass"]),
}


def make_case(name, seed):
    return compose(name, seed, **CASES[name])
