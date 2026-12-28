import librosa
import numpy as np
import soundfile
from scipy.signal import butter, sosfilt

from .voice import HOP, RATE, SEC

BETWEEN = 0.45


def find_beats(path):
    """Davuldan vuruşları bulur; davulun sustuğu baş ve sonu aynı tempoyla doldurur."""
    sound, _ = librosa.load(path, sr=RATE)
    strength = librosa.onset.onset_strength(y=sound, sr=RATE, hop_length=HOP, aggregate=np.median)
    _, beats = librosa.beat.beat_track(onset_envelope=strength, sr=RATE, hop_length=HOP, start_bpm=118, tightness=250, trim=False)
    if len(beats) < 9:
        raise ValueError(f"{path.name}: düzenli bir vuruş duyulmuyor")
    times = beats * SEC
    smooth = [np.polyval(np.polyfit(np.arange(-4, 5)[max(0, 4 - i): 9 - max(0, i + 5 - len(times))], times[max(0, i - 4): i + 5], 1), 0) for i in range(len(times))]
    pace, end = float(np.median(np.diff(smooth))), len(sound) / RATE
    before = np.arange(smooth[0] - pace, 0, -pace)[::-1]
    after = np.arange(smooth[-1] + pace, end, pace)
    return [round(float(at), 3) for at in (*before, *smooth, *after)]


def split_of(lines, beats):
    """Sözler vuruşu dörde mi, üçlemeyle üçe mi bölüyor; güvenilir kelimelerin oturduğu bölme kazanır."""
    beats = np.array(beats)
    starts = np.array([word.start for line in lines for word in line if word.trust > 0.2])
    starts = starts[(starts > beats[0]) & (starts < beats[-1])]
    index = np.searchsorted(beats, starts, side="right") - 1
    place = (starts - beats[index]) / np.diff(beats)[index]
    fit = {parts: abs(np.exp(2j * np.pi * place * parts).mean()) for parts in (3, 4)}
    return 3 if fit[3] > fit[4] + 0.2 else 4


def set_to_beat(lines, beats, voice, split):
    """Kelime ve hece başlarını vuruşun en yakın bölmesine oturtur; şarkıcı belirgin biçimde vuruşun dışında ya da iki bölmenin tam ortasında başlıyorsa ona uyar."""
    grid = np.array([a + (b - a) * k / split for a, b in zip(beats, beats[1:]) for k in range(split)])
    step = float(np.median(np.diff(grid)))
    starts = np.array([word.start for line in lines for word in line])
    away = np.array([starts[i] - grid[np.abs(grid - starts[i]).argmin()] for i in range(len(starts))])
    lean = float(np.angle(np.exp(2j * np.pi * away / step).mean()) / 2 / np.pi * step)
    grid = grid + lean
    nearest = lambda at: float(grid[np.abs(grid - at).argmin()])

    def settle(at):
        beat = nearest(at)
        frame = voice.refine(round(at / SEC), 7)
        if voice.cue[min(frame, len(voice.cue) - 1)] > 0.35 and abs(frame * SEC - beat) > 0.03:
            return frame * SEC
        # Ortada kalan an, küçük bir farkla öbür bölmeye atlamasın diye olduğu yerde bırakılır.
        return at if abs(at - beat) > BETWEEN * step else beat

    moves = []
    last = -1.0
    for line in lines:
        for word in line:
            at = settle(word.start)
            if at < last + step * 0.6:
                at = max(nearest(last + step), last + step * 0.9)
            moves.append(at - word.start)
            letters = [settle(letter) for letter in word.letters]
            word.start, last = round(at, 3), at
            word.letters = [round(float(letter), 3) for letter in np.maximum.accumulate([at] + letters[1:])]
            word.end = round(max(word.end, at + step * 0.7), 3)
        for word, following in zip(line, line[1:]):
            word.end = min(word.end, following.start)
    return lean, step, np.array(moves)


def on_kick(path, beats):
    """Vuruşlar davulun kalın sesine denk gelmiyorsa yarım vuruş kaydırır."""
    drums, rate = soundfile.read(path, always_2d=True)
    low = np.abs(sosfilt(butter(4, 120, fs=rate, output="sos"), drums.mean(axis=1)))
    strength = lambda times: np.mean([low[int(at * rate): int((at + 0.07) * rate)].mean() for at in times if at > 0 and (at + 0.1) * rate < len(low)])
    halves = [round((a + b) / 2, 3) for a, b in zip(beats, beats[1:])]
    return halves if strength(halves) > strength(beats) * 1.05 else beats
