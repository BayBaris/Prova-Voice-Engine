import numpy as np

from .voice import SEC
from .words import Word, plain_text

LETTER = 0.02
REST = 0.4
FRESH = 10


def place_letters(words, chances, cue, power, first, last, language, heads=None):
    """Satırın harflerini olasılık tablosuna sırayla yerleştirir; her harfin başladığı kareyi verir.

    heads verilirse o sıradaki kelimeler satır başıdır ve sessizlikten doğan sese öncelikle oturur."""
    spelled = [language.spell(word) for word in words]
    codes = [0]
    owners = [None]
    for w, letters in enumerate(spelled):
        for k, code in enumerate(letters):
            codes += [code, 0]
            owners += [(w, k), None]
    codes = np.array(codes)
    solid = codes > 0
    opening = np.array([owner is not None and owner[1] == 0 for owner in owners])
    leading = np.array([owner is not None and owner[1] == 0 and heads and owner[0] in heads for owner in owners])
    fresh = after_silence(power) if heads else None
    piece = chances[first:last].astype(np.float32)
    silence = np.maximum(np.logaddexp(piece[:, 0], piece[:, 1]), -3.0)
    quiet = power[first:last, None] < 0.12
    score = np.where(solid[None], np.maximum(piece[:, codes], -9) - 2.5 * quiet, silence[:, None])
    score[:, 1:-1] -= np.where(solid[None, 1:-1], 0, 0.05 * quiet)
    # Ardışık iki harf farklıysa aradaki sessizlik atlanabilir.
    jump = solid & np.concatenate([[False, False], codes[2:] != codes[:-2]])
    total = np.full(len(codes), -np.inf)
    total[:2] = score[0, :2]
    trace = np.zeros(score.shape, np.int8)
    for frame in range(1, len(score)):
        ways = np.stack([total, np.append(-np.inf, total[:-1]), np.where(jump, np.append([-np.inf, -np.inf], total[:-2]), -np.inf)])
        ways[1:, opening] += 2.5 * cue[first + frame]
        if heads:
            ways[1:, leading] += FRESH * fresh[first + frame]
        trace[frame] = ways.argmax(axis=0)
        total = ways.max(axis=0) + score[frame]
    state = len(codes) - 1 if total[-1] > total[-2] else len(codes) - 2
    path = np.zeros(len(score), int)
    for frame in range(len(score) - 1, -1, -1):
        path[frame] = state
        state -= int(trace[frame, state])
    found = [[None] * len(letters) for letters in spelled]
    trust = [[] for _ in spelled]
    stops = [0] * len(spelled)
    for frame, state in enumerate(path):
        if owners[state] is None:
            continue
        w, k = owners[state]
        if found[w][k] is None:
            found[w][k] = first + frame
        trust[w].append(score[frame, state])
        stops[w] = first + frame + 1
    return found, stops, [float(np.exp(np.mean(values))) if values else 0 for values in trust]


def after_silence(power):
    """Bir süre sustuktan sonra başlayan sesin ilk anları."""
    fresh, still = np.zeros(len(power), bool), 0
    for frame, level in enumerate(power):
        if level < 0.15:
            still += 1
            continue
        if still >= round(REST / LETTER):
            fresh[max(0, frame - 5):frame + 10] = True
        still = 0
    return fresh


def at_letter_steps(voice, count):
    """Sesin gücünü ve yükselişini harf tablosunun adımlarına indirir."""
    near = voice.power[np.clip((np.arange(count) * LETTER / SEC).astype(int), 0, len(voice.power) - 1)]
    coarse = np.array([voice.cue[max(0, int(i * LETTER / SEC) - 1): int(i * LETTER / SEC) + 3].max(initial=0) for i in range(count)])
    return near, coarse


def find_marks(lines, chances, voice, language):
    """Zamansız sözü bütün şarkıya tek seferde dizer; her satırın başladığı anı verir."""
    near, coarse = at_letter_steps(voice, len(chances))
    words = [word for line in lines for word in line]
    if len(chances) <= sum(len(language.spell(word)) for word in words):
        raise ValueError("söz şarkıya sığmıyor: şarkı ile söz birbirinin mi?")
    heads = np.cumsum([0] + [len(line) for line in lines])[:-1].tolist()
    found, _, _ = place_letters(words, chances, coarse, near, 0, len(chances), language, set(heads))
    return mend_marks(lines, [round(found[at][0] * LETTER, 2) for at in heads])


def mend_marks(lines, marks):
    """Başka yerde aynı komşularıyla yinelenen bir satır oradakinden farklı aralıkta kaldıysa, onu tekrarlarının aralığına çeker."""
    texts = [plain_text(" ".join(line)) for line in lines]

    def usual_gap(index):
        gaps = [marks[k + 1] - marks[k] for k in range(len(marks) - 1) if texts[k:k + 2] == texts[index:index + 2]]
        usual = float(np.median(gaps))
        return usual if len(gaps) > 2 and sum(abs(gap - usual) < 0.25 for gap in gaps) * 2 > len(gaps) else None

    mended = list(marks)
    for index in range(1, len(marks) - 1):
        before, after = usual_gap(index - 1), usual_gap(index)
        if before is None or after is None:
            continue
        hopes = marks[index - 1] + before, marks[index + 1] - after
        # İki komşu aynı yeri gösteriyorsa yanlış olan komşu değil, satırın kendisidir.
        if abs(hopes[0] - hopes[1]) < 0.5 < abs(sum(hopes) / 2 - marks[index]):
            mended[index] = round(sum(hopes) / 2, 2)
    return mended


def place_lines(lines, chances, voice, language, spare=0.1):
    """Her satırı kendi zaman damgasının çevresinde arar; kelimelerin ve harflerin başladığı anları verir."""
    power = voice.power
    result = []
    near, coarse = at_letter_steps(voice, len(chances))
    for index, (start, words) in enumerate(lines):
        if not words:
            continue
        limit = next((at for at, _ in lines[index + 1:]), start + 6)
        first = max(0, start - 0.6)
        if result:
            first = max(first, result[-1][-1].start + 0.12)
        last = min(limit + spare, start + 14, len(power) * SEC)
        found, stops, trust = place_letters(words, chances, coarse, near, int(first / LETTER), int(last / LETTER), language)
        for letters in found:
            if len(letters) > 1 and letters[1] - letters[0] > 0.4 / LETTER and near[letters[0] + 2:letters[1]].min() < 0.12:
                letters[0] = letters[1] - 13 + int(coarse[letters[1] - 13:letters[1] + 1].argmax())
        begins = [voice.refine(int(letters[0] * LETTER / SEC)) for letters in found]
        floors = [int(first / SEC)] + [int(stop * LETTER / SEC) for stop in stops[:-1]]
        begins = [voice.voice_start(begin, floor) for begin, floor in zip(begins, floors)]
        line = []
        for i, word in enumerate(words):
            edge = begins[i + 1] if i + 1 < len(words) else min(len(power) - 1, int((limit + 0.3) / SEC))
            end = voice.sound_end(begins[i], int(stops[i] * LETTER / SEC), edge)
            move = begins[i] * SEC - found[i][0] * LETTER
            line.append(Word(word, round(begins[i] * SEC, 3), round(min(end, max(edge, begins[i] + 6)) * SEC, 3),
                             [round(at * LETTER + (move if k == 0 else 0), 3) for k, at in enumerate(found[i])], round(trust[i], 2)))
        result.append(line)
    return result


def correct_marks(lines, placed):
    """Söz dosyası kaydın başka bir baskısına göre yazılmışsa, emin olunan satırlardan kaymayı ölçüp damgaları düzeltir."""
    marks = [start for start, words in lines if words]
    sure = [(mark, line[0].start - mark) for mark, line in zip(marks, placed) if np.mean([word.trust for word in line]) > 0.45 and line[0].trust > 0.2]
    if len(sure) < 4 or abs(np.median([lag for _, lag in sure])) < 0.6:
        return None
    times, lags = np.array(sure).T
    slopes = [(lags[b] - lags[a]) / (times[b] - times[a]) for a in range(len(times)) for b in range(a + 1, len(times)) if times[b] - times[a] > 15]
    slope = float(np.median(slopes)) if slopes else 0.0
    base = float(np.median(lags - slope * times))
    print(f"söz dosyası kayık: başta {base:+.2f} sn, dakikada {slope * 60:+.2f} sn; {len(sure)} satırdan ölçüldü")
    return [(start + base + slope * start, words) for start, words in lines]
