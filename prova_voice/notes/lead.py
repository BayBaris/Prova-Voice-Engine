"""Her an hangi ses kaynağının önde olduğunu seçer."""
import librosa
import numpy as np

from .hearing import RATE

BIAS = {"vocals": 5.0, "other": 3.0, "bass": -1.0, "drums": -3.0}
SWITCH = 9.0
SILENT = -28.0


def loudness(sound, edges):
    """Aralıkların kulağa göre ağırlıklı yüksekliği, desibel."""
    power = np.abs(librosa.stft(sound, n_fft=1024, hop_length=512)) ** 2
    weight = 10 ** (librosa.A_weighting(np.maximum(librosa.fft_frequencies(sr=RATE, n_fft=1024), 20)) / 10)
    line = weight @ power
    frames = np.clip((np.array(edges) * RATE / 512).astype(int), 0, len(line) - 1)
    return 10 * np.log10([line[a: max(a + 1, b)].mean() + 1e-9 for a, b in zip(frames, frames[1:])])


def find_leads(stems, moments, edges):
    """Aralık başına önde gelen kaynak; kısa süreli değişimlere uymaz, ardışık aynı kaynakları birleştirir."""
    names = [name for name in BIAS if name in stems]
    levels = np.array([loudness(stems[name], edges) for name in names])
    whole = 10 * np.log10((10 ** (levels / 10)).sum(axis=0))
    top = np.percentile(whole, 90)
    score = np.empty_like(levels)
    for row, name in enumerate(names):
        starts = np.array([moment["start"] for moment in moments[name] if moment["melody"]])
        busy = np.array([((starts >= a) & (starts < b)).any() for a, b in zip(edges, edges[1:])]) if len(starts) else np.zeros(len(edges) - 1, bool)
        score[row] = np.maximum(levels[row] - np.maximum(whole, top - 20), SILENT) + BIAS[name] - 8 * ~busy
        if name == "vocals" and np.percentile(levels[row] - whole, 90) < -15:
            score[row] = -1e3
    best, back = score[:, 0], []
    for column in score.T[1:]:
        whole_cost = best[None] - SWITCH * (1 - np.eye(len(names)))
        back.append(whole_cost.argmax(axis=1))
        best = whole_cost.max(axis=1) + column
    path = [int(best.argmax())]
    for row in reversed(back):
        path.append(int(row[path[-1]]))
    leads = []
    for a, b, row in zip(edges, edges[1:], path[::-1]):
        if leads and leads[-1]["source"] == names[row]:
            leads[-1]["end"] = b
        else:
            leads.append({"start": a, "end": b, "source": names[row]})
    return leads
