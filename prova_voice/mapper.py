import json

import numpy as np

from .beats import find_beats, on_kick, set_to_beat, split_of
from .fixes import fix_words, follow_patterns, read_optional
from .languages import LANGUAGES
from .lyrics import read_lyrics
from .placing import correct_marks, place_lines
from .repeats import agree, match_repeats, place_chants
from .review import apply_checks, doubtful_lines, match_checks, read_checks
from .song_map import find_faults, make_map, write_map
from .syllables import settle_syllables
from .voice import RATE, listen


def map_song(folder):
    """Şarkı klasöründeki ayrılmış sesten ve varsa sözlerden map.json yazar; haritayı, kusurlarını ve dışarıda kalan sözleri verir."""
    about = json.loads((folder / "song.json").read_text(encoding="utf-8"))
    if about.get("wordless"):
        from .notes import map_notes
        return *map_notes(folder, about), []
    if about["language"] not in LANGUAGES:
        raise ValueError(f"song.json: '{about['language']}' dili yok, olanlar: {', '.join(LANGUAGES)}")
    language = LANGUAGES[about["language"]]
    drums = folder / "work/drums.wav"
    fixes, patterns = read_optional(folder / "fixes.json"), read_optional(folder / "patterns.json")
    marked = read_lyrics(folder / "lyrics.lrc", language)
    voice = listen(folder / "work/vocals.wav")
    chances = np.load(folder / "work/letters.npy")

    lines = place_lines(marked, chances, voice, language)
    corrected = correct_marks(marked, lines)
    if corrected:
        marked = corrected
        lines = place_lines(marked, chances, voice, language, spare=-0.2)
    marks = [start for start, words in marked if words]
    beats = find_beats(drums)
    end = voice.last_heard()
    left_out = [word for line in lines if line[0].start >= end - 1 for word in line]
    lines, marks = zip(*[(line, mark) for line, mark in zip(lines, marks) if line[0].start < end - 1])

    agree(lines, marks, voice)
    match_repeats(lines, voice)
    place_chants(lines, marks, beats, voice)
    follow_patterns(lines, patterns, beats, voice, language)
    left_out += drop_late_words(lines)
    left_out += [word for line in lines if line[0].start >= end - 0.5 for word in line]
    lines = [line for line in lines if line[0].start < end - 0.5]

    split = split_of(lines, beats)
    lean, step, _ = set_to_beat(lines, beats, voice, split)
    settle_syllables(lines, step, voice, language)
    follow_patterns(lines, patterns, beats, voice, language)
    fix_words(lines, fixes, language)

    beats = on_kick(drums, [round(beat + lean, 3) for beat in beats])
    song = make_map(folder.name, about, language, len(voice.sound) / RATE, lines, beats, split)
    write_map(folder / "work/placed.json", song)
    checks = read_checks(folder)
    seen = match_checks(song, checks)
    for check in apply_checks(song, checks, voice):
        print(f"checks.json: {check['start']:.2f} sn'deki kaydırma uygulanamadı")
    write_map(folder / "map.json", song)
    print(f"{folder.name}: {len(lines)} satır, {sum(map(len, lines))} kelime, tempo {60 / step / split:.1f}, "
          f"sesle örtüşen kelime başı %{100 * voice.heard_share(lines):.0f}")
    for line in [song["lines"][index] for index in doubtful_lines(song, voice) if index not in seen]:
        print(f"  dinlenmeli: {line['start']:.2f} sn, {' '.join(word['text'] for word in line['words'])}")
    return song, find_faults(song), [f"{word.start:.2f} sn, '{word.text}'" for word in sorted(left_out, key=lambda word: word.start)]


def drop_late_words(lines):
    """Sıradaki satır başladıktan sonra kalan kelimeleri satırdan çıkarır; çıkanları verir."""
    dropped = []
    for line, following in zip(lines, lines[1:]):
        kept = [word for word in line if word.start < following[0].start - 0.15] or line[:1]
        dropped += line[len(kept):]
        line[:] = kept
        line[-1].end = min(line[-1].end, following[0].start)
    return dropped
