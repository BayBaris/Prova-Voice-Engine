import json
from pathlib import Path

import numpy as np
import soundfile
import torch
import torchaudio

RATE = 16000
STEP = 320
CHUNK, EDGE = 20 * RATE, 2 * RATE


def load_model(language):
    """Dilin harf modelini ve tablonun her sütununun modeldeki yerini verir."""
    if not language.revision:
        bundle = getattr(torchaudio.pipelines, language.model)
        return bundle.get_model(), [bundle.get_labels().index(char) for char in language.table]
    from huggingface_hub import snapshot_download
    from transformers import Wav2Vec2ForCTC
    from transformers.utils import logging
    logging.set_verbosity_error()
    # Model adıyla yüklenirse transformers sabit sürümün dışından dosya da indirir; yerel klasör bunu önler.
    folder = Path(snapshot_download(language.model, revision=language.revision, allow_patterns=["config.json", "vocab.json", "pytorch_model.bin"]))
    model = Wav2Vec2ForCTC.from_pretrained(folder, weights_only=True, local_files_only=True)
    places = json.loads((folder / "vocab.json").read_text(encoding="utf-8"))
    places = {language.capitals(char): place for char, place in places.items() if len(char) == 1}
    return model, [model.config.pad_token_id] + [places[char] for char in language.table[1:]]


def hear_letters(vocals, target, language):
    """Vokalin her 20 ms'sinde hangi harfin duyulduğunu olasılık tablosu olarak yazar."""
    device = "cuda" if torch.cuda.is_available() else "cpu"
    model, columns = load_model(language)
    model = model.to(device).eval()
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
    np.save(target, np.concatenate(parts)[:, columns].astype(np.float16))
