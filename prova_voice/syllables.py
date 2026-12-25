import numpy as np

from .repeats import is_chant
from .voice import SEC
from .words import line_text, plain_text


def settle_syllables(lines, step, voice, language):
    """Kelime içindeki heceleri, satırın bütün tekrarlarında sesin ortak yükselişlerine uyan tek kalıba oturtur."""
    groups, heard = {}, {}
    for line in lines:
        for i, word in enumerate(line):
            starts = language.syllable_letters(word.text)
            if len(starts) < 2 or is_chant([word]):
                continue
            room = (line[i + 1].start if i + 1 < len(line) else word.end) - word.start
            key = line_text(line[:i + 1])
            groups.setdefault(key, []).append((word, room))
            heard.setdefault(plain_text(word.text), []).append(tuple(word.letters[at] - word.start for at in starts))
    for places in groups.values():
        text = plain_text(places[0][0].text)
        starts = language.syllable_letters(places[0][0].text)
        room = float(np.median([room for _, room in places]))
        steady = [tuple(k * n * step for k in range(len(starts))) for n in (1, 2, 3, 4)]
        long_first = [tuple([0] + [(k + 1) * step for k in range(1, len(starts))])]
        usual = np.median(np.array(heard[text]), axis=0)
        fits = lambda plan: plan[-1] < room - 0.08 and all(b - a > 0.09 for a, b in zip(plan, plan[1:]))
        plans = [plan for plan in heard[text] + steady + long_first if fits(plan)]
        if not plans:
            plans = [tuple(room * k / len(starts) for k in range(len(starts)))]
        sound = lambda at: np.mean([voice.peak(word.start + at, 3) for word, _ in places])
        plan = max(plans, key=lambda plan: np.mean([sound(at) - 0.6 * abs(at - own) for at, own in zip(plan[1:], usual[1:])]))
        for word, _ in places:
            marks = []
            for at in plan:
                frame = voice.refine(round((word.start + at) / SEC), 4) if at else round(word.start / SEC)
                marks.append(frame * SEC if at and voice.cue[min(frame, len(voice.cue) - 1)] > 0.35 else word.start + at)
            owner = np.searchsorted(starts, np.arange(len(word.letters)), side="right") - 1
            word.letters = [round(float(marks[k]), 3) for k in owner]


def spread_letters(word, spots, language):
    """Kelimenin harflerini hecelerinin başladığı anlara dağıtır."""
    parts = np.linspace(0, len(spots), len(word.letters), endpoint=False).astype(int)
    if len(spots) > 1:
        parts = np.searchsorted(language.syllable_letters(word.text), np.arange(len(word.letters)), side="right") - 1
    word.start, word.trust = round(float(spots[0]), 3), 1.0
    word.letters = [round(float(spots[min(part, len(spots) - 1)]), 3) for part in parts]
