import numpy as np
import soundfile
import torch
import torchaudio

RATE = 16000
STEP = 320
CHUNK, EDGE = 20 * RATE, 2 * RATE


def hear_letters(vocals, target):
    """Vokalin her 20 ms'sinde hangi harfin duyulduğunu olasılık tablosu olarak yazar."""
    bundle = torchaudio.pipelines.WAV2VEC2_ASR_BASE_960H
    device = "cuda" if torch.cuda.is_available() else "cpu"
    model = bundle.get_model().to(device).eval()
    sound, rate = soundfile.read(vocals, dtype="float32", always_2d=True)
    wave = torchaudio.functional.resample(torch.from_numpy(sound.mean(axis=1)), rate, RATE)
    wave = torch.nn.functional.pad(wave, (EDGE, EDGE + CHUNK))
    parts = []
    with torch.inference_mode():
        for start in range(0, len(wave) - 2 * EDGE - CHUNK, CHUNK):
            piece = wave[start: start + CHUNK + 2 * EDGE]
            piece = (piece - piece.mean()) / (piece.std() + 1e-5)
            out = torch.log_softmax(model(piece[None].to(device))[0][0], dim=-1).cpu().numpy()
            parts.append(out[EDGE // STEP: (EDGE + CHUNK) // STEP])
    np.save(target, np.concatenate(parts).astype(np.float16))
