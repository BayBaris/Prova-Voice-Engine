import json
import re
import shutil
import unicodedata

import numpy as np
import soundfile

from .languages import LANGUAGES
from .lyrics import has_stamps, read_lyrics, read_plain, write_lyrics
from .placing import find_marks
from .sound import RATE, read_sound, read_tags, write_game_sound
from .voice import listen

STEMS = ("vocals", "drums")
WORDLESS_STEMS = (*STEMS, "bass", "rest")
SOUNDS = (".mp3", ".m4a", ".aac", ".wav", ".flac", ".ogg", ".opus", ".wma")


def add_song(audio, lyrics=None, folder=None, title=None, artist=None, language="en", stems=None):
    """Ses ve sözlerden şarkı klasörü kurar; klasörü verir. Söz verilmezse şarkı sözsüzdür."""
    for path in (audio, lyrics, *(stems or {}).values()):
        if path and not path.is_file():
            raise FileNotFoundError(2, "", str(path))
    stamped = bool(lyrics) and has_stamps(lyrics)
    if lyrics:
        (read_lyrics if stamped else read_plain)(lyrics, LANGUAGES[language])
    known_title, known_artist = read_tags(audio)
    title = title or known_title or audio.stem
    folder = folder or audio.parent / plain_name(title)
    if folder.exists() and any(folder.iterdir()):
        raise ValueError(f"klasör dolu: {folder}; var olan şarkı için 'prova-voice map' kullan")
    ready = {name: read_sound(path) for name, path in (stems or {}).items()}
    if ready:
        length = read_sound(audio).shape[1]
        for name, sound in ready.items():
            if abs(sound.shape[1] - length) > RATE * 0.1:
                raise ValueError(f"{name} şarkıyla aynı uzunlukta değil: {sound.shape[1] / RATE:.2f} sn, şarkı {length / RATE:.2f} sn")
    (folder / "work").mkdir(parents=True, exist_ok=True)
    shutil.copyfile(audio, folder / f"source{audio.suffix.lower()}")
    if lyrics:
        shutil.copyfile(lyrics, folder / ("lyrics.lrc" if stamped else "lyrics.txt"))
    for name, sound in ready.items():
        soundfile.write(folder / f"work/{name}.wav", sound.T, RATE)
    about = {"title": title, "artist": artist or known_artist or ""} | ({"language": language} if lyrics else {"wordless": True})
    (folder / "song.json").write_text(json.dumps(about, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    return folder


def prepare(folder, tell=print):
    """Haritanın istediği ara dosyalardan eksik olanları üretir; başladığı işi tell ile bildirir."""
    work = folder / "work"
    source = next(folder.glob("source.*"), None)
    if source and not (folder / "audio.ogg").exists():
        write_game_sound(source, folder / "audio.ogg")
    about = json.loads((folder / "song.json").read_text(encoding="utf-8"))
    names = WORDLESS_STEMS if about.get("wordless") else STEMS
    if not all((work / f"{name}.wav").exists() for name in names):
        if not source:
            raise ValueError(f"{folder.name}: ayrılacak ses yok, klasörde source.mp3 gibi bir dosya olmalı")
        from .separate import separate
        tell("çalgılar ayrılıyor" if about.get("wordless") else "vokal ve davul ayrılıyor")
        work.mkdir(exist_ok=True)
        separate(source, work, names)
        (work / "letters.npy").unlink(missing_ok=True)
    if about.get("wordless"):
        return
    language = LANGUAGES[about["language"]]
    if not (work / "letters.npy").exists():
        from .letters import hear_letters
        tell("harfler dinleniyor")
        hear_letters(work / "vocals.wav", work / "letters.npy", language)
    if not (folder / "lyrics.lrc").exists():
        tell("satır başları sesten bulunuyor")
        stamp_lyrics(folder, language)


def stamp_lyrics(folder, language):
    """Zamansız sözün satır başlarını sesten bulup lyrics.lrc yazar."""
    lines = read_plain(folder / "lyrics.txt", language)
    marks = find_marks([words for _, words in lines], np.load(folder / "work/letters.npy"), listen(folder / "work/vocals.wav"), language)
    write_lyrics(folder / "lyrics.lrc", [(start, text) for start, (text, _) in zip(marks, lines)])


def plain_name(title):
    """Şarkı adından ASCII klasör adı üretir."""
    plain = unicodedata.normalize("NFKD", title.replace("ı", "i")).encode("ascii", "ignore").decode().lower()
    return re.sub(r"[^a-z0-9]+", "-", plain.replace("'", "")).strip("-") or "song"
