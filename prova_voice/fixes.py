import json

import numpy as np

from .syllables import spread_letters
from .voice import SEC
from .words import cut_overlaps, line_text, plain_text


def read_optional(path):
    return json.loads(path.read_text(encoding="utf-8")) if path.exists() else {}


def fix_words(lines, fixes, language):
    """Elle verilen anları yerine koyar: satırın saniyesi, kelime ve hecelerinin başları.

    Liste verilen satırda anlar kelime sırasıyla yazılır, null olan kelime yerinde kalır."""
    for at, words in fixes.items():
        line = min(lines, key=lambda line: abs(line[0].start - float(at)))
        if isinstance(words, list):
            pairs = list(zip(line, words))
        else:
            pairs = [(find_word(line, text, at), spots) for text, spots in words.items()]
        for word, spots in pairs:
            if spots is not None:
                spread_letters(word, spots if isinstance(spots, list) else [spots], language)
        for word, following in zip(line, line[1:]):
            if word.end < word.letters[-1] + 0.12:
                word.end = max(word.end, round(word.letters[-1] + 0.35, 3))
            if following.start - word.end < 0.12:
                word.end = following.start
        line[-1].end = max(line[-1].end, line[-1].letters[-1] + 0.2)


def find_word(line, text, at):
    found = next((word for word in line if plain_text(word.text) == plain_text(text)), None)
    if not found:
        raise ValueError(f"fixes.json, {at}: '{text}' bu satırda yok, satır: {line_text(line)}")
    return found


def follow_patterns(lines, patterns, beats, voice, language):
    """Elle verilen vuruş kalıplarını uygular: satırın her hecesi, ilk kelimeden kaç vuruş sonra başlıyor.

    "at" verilen kalıp yalnız o saniyede başlayan satır içindir."""
    beat = float(np.median(np.diff(beats)))
    for text, choices in patterns.items():
        for line in lines:
            if line_text(line) != plain_text(text):
                continue
            pattern = next((each for each in choices if abs(line[0].start - each.get("at", line[0].start)) < 2), None)
            if not pattern:
                continue
            begin = pattern.get("at", line[0].start)
            for word, places in zip(line, pattern["beats"]):
                places = places if isinstance(places, list) else [places]
                spots = [begin + place * beat for place in places]
                spots = [voice.refine(round(spot / SEC), 6) * SEC for spot in spots]
                spread_letters(word, spots, language)
                word.end = round(float(spots[-1] + beat * 0.8), 3)
            cut_overlaps(line)
