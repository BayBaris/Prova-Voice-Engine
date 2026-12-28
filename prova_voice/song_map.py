import json

FORMAT = "song-map"
VERSION = 1
SHORTEST = 0.03


def make_map(name, about, language, duration, lines, beats, split):
    return {
        "format": FORMAT, "version": VERSION,
        "id": name, "title": about["title"], "artist": about["artist"], "language": language.code,
        "duration": round(duration, 3), "beats": beats, "beatParts": split,
        "lines": [{
            "start": float(line[0].start), "end": float(line[-1].end),
            "words": [{"text": word.text, "start": float(word.start), "end": float(word.end), "trust": word.trust, "syllables": cut_word(word, language)} for word in line],
        } for line in lines],
    }


def cut_word(word, language):
    """Kelimeyi hecelere ayırır; her hece sıradakinin başladığı anda biter, üst üste binen heceler eşit dağıtılır."""
    cuts = language.syllable_starts(word.text)
    shift = word.start - word.letters[0]
    starts = [word.start] + [round(word.letters[at] + shift, 3) for at in language.syllable_letters(word.text)[1:]]
    if any(b - a < SHORTEST for a, b in zip(starts, starts[1:] + [word.end])):
        starts = [round(word.start + (word.end - word.start) * k / len(starts), 3) for k in range(len(starts))]
    return [{"text": word.text[a:b], "start": float(start), "end": float(end)}
            for a, b, start, end in zip(cuts, cuts[1:] + [None], starts, starts[1:] + [word.end])]


def find_faults(song):
    """Haritada zaman sırasını ya da sözü bozan yerleri listeler."""
    faults = []
    if any(b <= a for a, b in zip(song["beats"], song["beats"][1:])):
        faults.append("vuruşlar sırasız")
    last = float("-inf")
    for line in song["lines"]:
        for word in line["words"]:
            parts = word["syllables"]
            where = f"{word['start']:.2f} sn, '{word['text']}'"
            if "".join(part["text"] for part in parts) != word["text"]:
                faults.append(f"{where}: heceler kelimeyi vermiyor")
            if word["start"] <= last:
                faults.append(f"{where}: önceki kelimeden önce başlıyor")
            if any(part["end"] <= part["start"] for part in parts):
                faults.append(f"{where}: süresi olmayan hece")
            last = word["start"]
    return faults + find_note_faults(song.get("notes", []), song.get("charts", []))


def find_note_faults(notes, charts):
    """Sözsüz şarkıda sırası bozuk notaları ve notaya denk gelmeyen basışları listeler."""
    faults = [f"{note['start']:.2f} sn: süresi olmayan nota" for note in notes if note["end"] <= note["start"]]
    if any(b["start"] < a["start"] for a, b in zip(notes, notes[1:])):
        faults.append("notalar sırasız")
    for chart in charts:
        presses = chart["presses"]
        if any(b["start"] <= max(a["start"], a["end"]) for a, b in zip(presses, presses[1:])):
            faults.append(f"{chart['level']}: üst üste binen basış")
        if any(not 0 <= press["note"] < len(notes) or notes[press["note"]]["start"] != press["start"] for press in presses):
            faults.append(f"{chart['level']}: notası olmayan basış")
    return faults


def write_map(path, song):
    path.write_text(json.dumps(song, ensure_ascii=False), encoding="utf-8")
