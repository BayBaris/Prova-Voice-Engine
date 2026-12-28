import json
import shutil
import subprocess

import numpy as np

RATE = 44100


def run(tool, *arguments):
    if not shutil.which(tool):
        raise ValueError(f"{tool} bulunamadı; ffmpeg kurulu ve PATH'te olmalı")
    done = subprocess.run([tool, *map(str, arguments)], capture_output=True)
    if done.returncode:
        raise ValueError(f"{tool}: {done.stderr.decode(errors='replace').strip()}")
    return done.stdout


def read_sound(path):
    """Ses dosyasını 44,1 kHz çift kanal olarak çözer: (2, örnek)."""
    raw = run("ffmpeg", "-loglevel", "error", "-i", path, "-vn", "-f", "f32le", "-ac", 2, "-ar", RATE, "-")
    return np.frombuffer(raw, np.float32).reshape(-1, 2).T.copy()


def write_game_sound(source, target):
    """Oyun motorlarının okuduğu Vorbis dosyasını, başına ve sonuna dokunmadan yazar."""
    run("ffmpeg", "-y", "-loglevel", "error", "-i", source, "-vn", "-map_metadata", "-1", "-ar", RATE, "-c:a", "libvorbis", "-q:a", 6, target)


def length_of(path):
    """Sesin süresi, saniye."""
    return float(json.loads(run("ffprobe", "-v", "error", "-of", "json", "-show_entries", "format=duration", path))["format"]["duration"])


def read_tags(path):
    """Dosyanın içindeki şarkı ve sanatçı adı."""
    found = json.loads(run("ffprobe", "-v", "error", "-of", "json", "-show_entries", "format_tags:stream_tags", path))
    tags = {}
    for part in (*found.get("streams", []), found.get("format", {})):
        tags |= {key.lower(): value for key, value in part.get("tags", {}).items()}
    return tags.get("title"), tags.get("artist")
