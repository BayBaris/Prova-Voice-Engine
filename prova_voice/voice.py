from dataclasses import dataclass

import librosa
import numpy as np
from scipy.ndimage import maximum_filter1d, uniform_filter1d

RATE = 22050
HOP = 220
SEC = HOP / RATE


@dataclass
class Voice:
    """Ayrılmış vokalin kendisi, her karedeki gücü ve ani yükselişi."""
    sound: np.ndarray
    power: np.ndarray
    cue: np.ndarray

    def peak(self, seconds, reach):
        """Verilen anın çevresindeki en belirgin yükseliş."""
        return self.cue[np.clip(round(seconds / SEC) + np.arange(-reach, reach + 1), 0, len(self.cue) - 1)].max()

    def refine(self, frame, reach=5):
        """Bulunan anı, hemen yanındaki en belirgin ses yükselişine çeker."""
        window = range(max(0, frame - reach), min(len(self.cue), frame + reach + 1))
        return max(window, key=lambda i: self.cue[i] - 0.05 * abs(i - frame))

    def sound_end(self, start, stop, limit):
        """Kelimenin sesinin söndüğü ya da sıradaki kelimenin başladığı kare."""
        end = stop
        while end < limit and self.power[end] > 0.35:
            end += 1
        return max(end, start + 8)

    def voice_start(self, frame, floor):
        """Sessizlikten doğan uzun ünlüde harf modeli sesin ortasını yakalar; kelimeyi sesin doğduğu ana geri taşır."""
        lowest = max(floor, frame - round(1.0 / SEC))
        begin = frame
        while begin > lowest and self.power[begin - 1] >= 0.2:
            begin -= 1
        if begin <= lowest or frame - begin < 4:
            return frame
        birth = begin + int(self.cue[begin:begin + 9].argmax())
        return min(frame, birth) if self.cue[birth] > 0.4 else frame

    def last_heard(self):
        """Şarkı sönerek bitiyorsa şarkıcının artık duyulmadığı an."""
        level = 20 * np.log10(librosa.feature.rms(y=self.sound, frame_length=RATE, hop_length=RATE // 4)[0] + 1e-6)
        return np.flatnonzero(level > np.percentile(level, 70) - 24)[-1] / 4

    def heard_share(self, lines):
        """Kelime başlarının kaçında gerçekten bir ses başlıyor (±50 ms)."""
        reach = round(0.05 / SEC)
        return np.mean([self.cue[max(0, int(word.start / SEC) - reach): int(word.start / SEC) + reach + 1].max(initial=0) > 0.25 for line in lines for word in line])


def listen(path):
    sound, _ = librosa.load(path, sr=RATE)
    log = np.log(librosa.feature.melspectrogram(y=sound, sr=RATE, n_fft=1024, hop_length=HOP, n_mels=40, fmin=100, fmax=8000) + 1e-5)
    level = np.log(np.exp(log).mean(axis=0))
    low, high = np.percentile(level, 25), np.percentile(level, 92)
    power = np.clip((level - low) / (high - low), 0, 1)
    rise = np.pad(np.maximum(0, log[:, 3:] - log[:, :-3]).mean(axis=0), (2, 1))
    cue = np.clip(rise / (maximum_filter1d(uniform_filter1d(rise, 3), 300) + 1e-6), 0, 1) ** 1.3 * (power > 0.12)
    return Voice(sound, power, cue)
