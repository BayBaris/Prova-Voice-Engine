import librosa
import numpy as np
import soundfile

from ..review import read_checks
from ..song_map import FORMAT, VERSION, find_faults, write_map
from . import chart, grid, hearing, lead, moments
from .review import correct, cut_phrases, doubtful_phrases, match_phrases

# Dosyanın adı ve haritadaki kaynağın adı.
STEMS = {"drums": "drums", "bass": "bass", "vocals": "vocals", "rest": "other"}


def map_notes(folder, about):
    """Sözsüz şarkının klasöründeki ayrılmış seslerden map.json yazar; haritayı ve kusurlarını verir."""
    song = find_song({source: load(folder / f"work/{file}.wav") for file, source in STEMS.items()}, folder.name, about["title"], about["artist"])
    if not song["notes"]:
        raise ValueError(f"{folder.name}: basılacak nota duyulmuyor")
    write_map(folder / "work/placed.json", song)
    checks = read_checks(folder)
    seen, doubts, phrases = match_phrases(song, checks), doubtful_phrases(song), cut_phrases(song)
    song, _, lost = correct(song, checks)
    for check in lost:
        print(f"checks.json: {check['start']:.2f} sn'deki düzeltme uygulanamadı")
    write_map(folder / "map.json", song)
    front = sum(note["lead"] and note["melody"] for note in song["notes"])
    presses = ", ".join(f"{one['level']} {len(one['presses'])}" for one in song["charts"])
    print(f"{folder.name}: {len(song['notes'])} nota, {front} tanesi önde, {len(song['sections'])} bölüm; basışlar: {presses}")
    for index in doubts:
        if index not in seen:
            print(f"  dinlenmeli: {phrases[index]['start']:.2f} sn ile {phrases[index]['end']:.2f} sn arası")
    return song, find_faults(song)


def load(path):
    sound, rate = soundfile.read(path, dtype="float32", always_2d=True)
    return librosa.resample(sound.mean(axis=1), orig_sr=rate, target_sr=hearing.RATE, res_type="soxr_hq")


def find_song(stems, name="", title="", artist=""):
    """Ayrılmış seslerden (22,05 kHz, tek kanal) haritayı çıkarır."""
    shortest = min(map(len, stems.values()))
    stems = {source: sound[:shortest] for source, sound in stems.items()}
    mix = sum(stems.values())
    length, stems = shortest / hearing.RATE, tidy(stems, mix)
    found = {source: moments.drum_moments(sound) if source == "drums" else moments.gather(hearing.find_notes(sound, source)) for source, sound in stems.items()}
    drums = stems.get("drums")
    loud = drums is not None and np.std(drums) > 0.1 * np.std(mix)
    strength = grid.beat_cue([mix, drums] if loud else [mix], [moment for group in found.values() for moment in group], length)
    struck = [moment["start"] for group in found.values() for moment in group if moment["trust"] > 0.6]
    beats, steady, parts = grid.find_beats(strength, length, struck)
    if beats:
        pitched = [sound for source, sound in stems.items() if source != "drums"]
        chroma = librosa.feature.chroma_cens(y=sum(pitched) if pitched else mix, sr=hearing.RATE, hop_length=256, bins_per_octave=36)
        chroma = np.array([np.interp(np.arange(len(strength)) * grid.SEC, np.arange(row.size) * 256 / hearing.RATE, row) for row in chroma])
        low = librosa.onset.onset_strength(y=mix, sr=hearing.RATE, hop_length=grid.HOP, fmax=200, n_mels=8)
        size, first = grid.find_bars(beats, chroma, low)
        colour = librosa.feature.mfcc(y=mix, sr=hearing.RATE, hop_length=grid.HOP, n_mfcc=13)
        levels = np.array([librosa.amplitude_to_db(librosa.feature.rms(y=sound, hop_length=grid.HOP)[0], ref=1, top_db=50) for sound in stems.values()])
        busy = grid.busyness(found, len(strength))
        sections = grid.find_sections(beats, size, first, [(chroma, 0.8, True), (colour, 0.6, True), (levels, 0.8, True), (busy, 1.0, False)])
        bars = beats[first::size]
        edges = [0.0, *(at for at in sorted({*bars, *beats[first + size // 2:: size]}) if 0.3 < at < length - 0.3), length]
    else:
        size, bars, sections, edges = 0, [], [{"start": 0.0, "kind": "A"}], [*np.arange(0, length - 1, 2.0), length]
    leads = lead.find_leads(stems, found, edges)
    ordered = sorted((moment for group in found.values() for moment in group), key=lambda moment: moment["start"])
    notes, attacks = [to_note(moment, leads) for moment in ordered], [moment["attack"] for moment in ordered]
    set_heights(notes)
    beats = [round(at, 3) for at in beats]
    return {
        "format": FORMAT, "version": VERSION, "id": name, "title": title, "artist": artist, "language": "",
        "duration": round(length, 3), "beats": beats, "beatParts": parts, "beatTrust": round(steady, 2),
        "barSize": size, "bars": [round(at, 3) for at in bars],
        "sections": [{"start": round(one["start"], 3), "end": round(after, 3), "kind": one["kind"]} for one, after in zip(sections, [two["start"] for two in sections[1:]] + [length])],
        "leads": [{"start": round(one["start"], 3), "end": round(one["end"], 3), "source": one["source"]} for one in leads],
        "lines": [], "notes": notes,
        "charts": [chart.make_chart(notes, beats, level, attacks) for level in chart.LEVELS],
    }


def tidy(stems, mix):
    """Duyulmayan kanalları atar; vokal kanalı öne çıkmıyorsa orada bir çalgının kırıntısı vardır, onu diğer çalgılara katar."""
    size = len(mix)
    if "vocals" in stems and "other" in stems:
        blocks = lambda sound: np.sqrt((sound[: size // 11025 * 11025].reshape(-1, 11025) ** 2).mean(axis=1)) if size >= 11025 else np.zeros(1)
        rest = blocks(sum(sound for name, sound in stems.items() if name != "vocals"))
        if (blocks(stems["vocals"]) > 0.5 * rest + 0.02 * np.std(mix)).mean() < 0.1:
            stems["other"] = stems["other"] + stems.pop("vocals")
    return {name: sound for name, sound in stems.items() if np.std(sound) > 0.018 * np.std(mix)} or {"other": mix}


def to_note(moment, leads):
    front = next((one["source"] for one in leads if one["start"] <= moment["start"] < one["end"]), leads[-1]["source"])
    return {
        "start": round(float(moment["start"]), 3), "end": round(float(moment["end"]), 3), "pitch": int(moment["pitch"]), "height": 0.0,
        "power": round(float(min(1, moment["power"])), 3), "trust": round(float(moment["trust"]), 2), "source": moment["source"],
        "lead": moment["source"] == front, "melody": moment["melody"], "long": bool(moment["end"] - moment["start"] >= chart.LONG),
    }


def set_heights(notes):
    """Perdeyi, o kaynağın şarkı boyunca gezdiği aralıkta 0 ile 1 arasına yerleştirir."""
    for source in {note["source"] for note in notes}:
        own = [note for note in notes if note["source"] == source]
        line = [note["pitch"] for note in own if note["melody"]] or [note["pitch"] for note in own]
        low, high = np.percentile(line, 3), np.percentile(line, 97)
        for note in own:
            note["height"] = round(float(np.clip((note["pitch"] - low) / max(high - low, 1), 0, 1)), 3)
