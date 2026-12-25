import json
import re
import shutil
import unicodedata

import soundfile

from .languages import LANGUAGES
from .lyrics import read_lyrics
from .sound import RATE, read_sound, read_tags, write_game_sound


def add_song(audio, lyrics, folder=None, title=None, artist=None, language="en", stems=None):
    """Ses ve sözlerden şarkı klasörü kurar; klasörü verir."""
    for path in (audio, lyrics, *(stems or {}).values()):
        if not path.is_file():
            raise FileNotFoundError(2, "", str(path))
    read_lyrics(lyrics, LANGUAGES[language])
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
    shutil.copyfile(lyrics, folder / "lyrics.lrc")
    for name, sound in ready.items():
        soundfile.write(folder / f"work/{name}.wav", sound.T, RATE)
    about = {"title": title, "artist": artist or known_artist or "", "language": language}
    (folder / "song.json").write_text(json.dumps(about, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    return folder


def prepare(folder):
    """Haritanın istediği ara dosyalardan eksik olanları üretir."""
    work = folder / "work"
    source = next(folder.glob("source.*"), None)
    if source and not (folder / "audio.ogg").exists():
        write_game_sound(source, folder / "audio.ogg")
    if not all((work / f"{name}.wav").exists() for name in ("vocals", "drums")):
        if not source:
            raise ValueError(f"{folder.name}: ayrılacak ses yok, klasörde source.mp3 gibi bir dosya olmalı")
        from .separate import separate
        print("vokal ve davul ayrılıyor")
        work.mkdir(exist_ok=True)
        separate(source, work)
        (work / "letters.npy").unlink(missing_ok=True)
    if not (work / "letters.npy").exists():
        from .letters import hear_letters
        print("harfler dinleniyor")
        about = json.loads((folder / "song.json").read_text(encoding="utf-8"))
        hear_letters(work / "vocals.wav", work / "letters.npy", LANGUAGES[about["language"]])


def plain_name(title):
    """Şarkı adından ASCII klasör adı üretir."""
    plain = unicodedata.normalize("NFKD", title.replace("ı", "i")).encode("ascii", "ignore").decode().lower()
    return re.sub(r"[^a-z0-9]+", "-", plain.replace("'", "")).strip("-") or "song"
