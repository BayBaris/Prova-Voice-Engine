import librosa
import numpy as np

from .song_map import SHORTEST
from .voice import HOP, SEC

FADE = 12
LEAST = 0.08
JOINED = 0.06


def settle_ends(song, voice):
    """Her kelimenin bitişini, son hecesinin sesinin söndüğü ana koyar; ses sürüyorsa sıradaki kelimeye kadar uzatır."""
    level = 20 * np.log10(librosa.feature.rms(y=voice.sound, frame_length=4 * HOP, hop_length=HOP)[0] + 1e-5)
    words = [word for line in song["lines"] for word in line["words"]]
    limits = [word["start"] for word in words[1:]] + [song["duration"]]
    for word, limit in zip(words, limits):
        last = word["syllables"][-1]
        end = fade_of(level, round(last["start"] / SEC), round(limit / SEC)) * SEC
        end = max(end, last["start"] + LEAST)
        end = limit if limit - end < JOINED else end
        word["end"] = last["end"] = round(float(max(end, last["start"] + SHORTEST)), 3)
    for line in song["lines"]:
        line["end"] = line["words"][-1]["end"]


def set_end(song, index, at, long):
    """Kelimeyi son hecesinin başından long saniye sonra bitirir; sıradaki kelimenin başını geçmez."""
    line = song["lines"][index]
    word, later = line["words"][at], line["words"][at + 1:] or [word for next_line in song["lines"][index + 1:index + 2] for word in next_line["words"]]
    last = word["syllables"][-1]
    limit = max(later[0]["start"] if later else song["duration"], last["start"] + SHORTEST)
    word["end"] = last["end"] = round(min(last["start"] + long, limit), 3)
    line["end"] = line["words"][-1]["end"]


def fade_of(level, start, stop):
    """Sesin, hecenin en gürültülü yerinin FADE dB altına indiği kare; inmiyorsa stop."""
    stop = min(stop, len(level))
    peak = -np.inf
    for frame in range(start, stop):
        peak = max(peak, level[frame:frame + 3].min())
        # Hecenin başındaki ünsüzün kısa kesintisi sönme sayılmaz.
        quiet = 6 if frame - start < 15 else 3
        if frame - start > 5 and level[frame:frame + quiet].max() < peak - FADE:
            return frame
    return stop
