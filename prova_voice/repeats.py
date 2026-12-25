import re

import librosa
import numpy as np

from .voice import HOP, RATE, SEC
from .words import cut_overlaps, same_lines


def is_chant(line):
    """Satır yalnız "oh", "la la" gibi tek bir sesin yinelenmesi mi."""
    return len({word.text.lower() for word in line}) == 1 and re.fullmatch(r"(o+h*|a+h*|la|na|hey)([-\s](o+h*|a+h*|la|na|hey))*", line[0].text.lower()) is not None


def place_chants(lines, marks, beats, voice):
    """Yalnız "oh" gibi seslerden oluşan ardışık satırları, eşit aralıkla yinelenen ses doğuşlarına yerleştirir."""
    beat = float(np.median(np.diff(beats)))
    cue = voice.cue
    index = 0
    while index < len(lines):
        last = index
        while last < len(lines) and is_chant(lines[last]):
            last += 1
        words = [word for line in lines[index:last] for word in line]
        if len(words) > 1:
            best = max(((sum(cue[max(0, round((start + i * every) / SEC) - 5): round((start + i * every) / SEC) + 6].max(initial=0) for i in range(len(words))) / len(words)
                         - 0.3 * abs(start - marks[index]), start, every)
                        for every in (beat * 2, beat * 4) for start in np.arange(marks[index] - 0.4, marks[index] + 0.9, SEC * 2)))
            _, start, every = best
            for i, word in enumerate(words):
                begin = voice.refine(round((start + i * every) / SEC)) * SEC
                parts = re.split(r"[-\s]", word.text)
                word.start, word.end = round(begin, 3), round(begin + every * 0.6, 3)
                word.letters = [round(begin + beat * k, 3) for k, part in enumerate(parts) for _ in part]
                word.trust = 1.0
        index = max(last, index + 1)


def agree(lines, marks, voice):
    """Aynı satırın tekrarları birbirini doğrular: çoğunluktan sapan kelime, ortak yerine çekilir."""
    cue = voice.cue
    for places in same_lines(lines):
        group, stamps = [lines[i] for i in places], np.array([marks[i] for i in places])
        if len(group) < 2 or is_chant(group[0]):
            continue
        starts = np.array([[word.start for word in line] for line in group])
        trust = np.array([[word.trust for word in line] for line in group]) + 0.02
        place = starts - starts[:, :1]
        common = np.median(place, axis=0)
        for _ in range(4):
            shift = np.array([weighted_median(row - common, weight) for row, weight in zip(place, trust)])
            common = np.array([weighted_median(place[:, i] - shift, trust[:, i]) for i in range(place.shape[1])])
        begin = shift + starts[:, 0]
        lag, sure = begin - stamps, trust.mean(axis=1)
        known = np.flatnonzero((sure > 0.3) & (np.abs(lag - 0.5) < 1))
        for i in np.flatnonzero(sure <= 0.3):
            if len(known):
                usual = lag[known[np.abs(known - i).argmin()]]
            else:
                usual = np.clip(np.median(lag), 0, 0.5)
            if abs(lag[i] - usual) > 0.3:
                begin[i] = stamps[i] + usual
        settled = common[None] + begin[:, None]
        reach = np.arange(-round(0.11 / SEC), round(0.11 / SEC) + 1)
        for i in range(settled.shape[1]):
            frames = np.round(settled[:, i] / SEC).astype(int)
            sounds = np.array([cue[np.clip(frames + d, 0, len(cue) - 1)] for d in reach])
            heard = sounds * 0.7 + sounds.mean(axis=1, keepdims=True) * 0.6 - 0.012 * np.abs(reach)[:, None]
            settled[:, i] += reach[heard.argmax(axis=0)] * SEC
        for line, wanted in zip(group, settled):
            for i, word in enumerate(line):
                move = wanted[i] - word.start
                if abs(move) > 0.1:
                    word.start = round(float(wanted[i]), 3)
                    word.letters = [round(float(at + move), 3) for at in word.letters]
                    word.end = round(max(word.end + move, word.start + 0.08), 3)
            for word, following in zip(line, line[1:]):
                following.start = max(following.start, round(word.start + 0.08, 3))
                word.end = min(word.end, following.start)


def match_repeats(lines, voice):
    """Aynı satırın tekrarlarını sesin kendisini üst üste bindirerek hizalar, sonra kelimeleri ortak ses doğuşlarına oturtur."""
    tone = np.log(librosa.feature.melspectrogram(y=voice.sound, sr=RATE, n_fft=1024, hop_length=HOP, n_mels=32, fmin=150, fmax=7000) + 1e-3)
    tone -= tone.mean(axis=1, keepdims=True)
    for places in same_lines(lines):
        group = [lines[i] for i in places]
        if len(group) < 2 or len(group[0]) < 2 or is_chant(group[0]):
            continue
        guide = max(group, key=lambda line: np.mean([word.trust for word in line]))
        size = round((guide[-1].end - guide[0].start + 0.3) / SEC)
        cut = lambda at: tone[:, max(0, round((at - 0.15) / SEC)):][:, :size]
        model = cut(guide[0].start)
        slides = []
        for line in group:
            tries = [(np.corrcoef(model.ravel(), cut(line[0].start + d * SEC).ravel())[0, 1], d * SEC)
                     for d in range(-130, 131) if cut(line[0].start + d * SEC).shape == model.shape]
            alike, slide = max(tries, default=(0, 0))
            slides.append(slide if alike > 0.38 else None)
        known = [i for i, slide in enumerate(slides) if slide is not None]
        if max((abs(slides[i]) for i in known), default=0) < 0.08:
            continue
        begins = np.array([group[i][0].start + slides[i] for i in known])
        place = np.array([[word.start - group[i][0].start for word in group[i]] for i in known])
        trust = np.array([[word.trust + 0.02 for word in group[i]] for i in known])
        steps = np.array([weighted_median(place[:, w], trust[:, w]) for w in range(place.shape[1])])
        shared = lambda at: np.mean([voice.peak(begin + at, 2) for begin in begins])
        usual = -float(np.median([slides[i] for i in known]))
        lead = max(np.arange(-0.5, 0.5, SEC), key=lambda move: np.mean([shared(step + move) for step in steps]) - 0.5 * abs(move - usual))
        steps = [max(np.arange(-0.08, 0.081, SEC), key=lambda move: shared(step + lead + move) - abs(move)) + step + lead for step in steps]
        for i, begin in zip(known, begins):
            for word, step in zip(group[i], np.maximum.accumulate(steps)):
                move = begin + step - word.start
                word.start = round(float(word.start + move), 3)
                word.end = round(float(word.end + move), 3)
                word.letters = [round(float(at + move), 3) for at in word.letters]
            cut_overlaps(group[i])


def weighted_median(values, weights):
    order = np.argsort(values)
    return values[order][np.searchsorted(np.cumsum(weights[order]), weights.sum() / 2)]
