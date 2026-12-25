import random

import soundfile
import torch
from demucs.apply import apply_model
from demucs.pretrained import get_model

from .sound import RATE, read_sound

STEMS = ("vocals", "drums")


def separate(source, folder):
    """Şarkıdan eksik olan vokal ve davulu ayırıp klasöre yazar."""
    mix = torch.from_numpy(read_sound(source))
    model = get_model("htdemucs_ft")
    device = "cuda" if torch.cuda.is_available() else "cpu"
    middle, scale = mix.mean(), mix.std() + 1e-8
    # Model sesi rastgele kaydırarak dinler; sabit tohum aynı şarkıda aynı sonucu verir.
    random.seed(0)
    stems = apply_model(model, ((mix - middle) / scale)[None], device=device, split=True, overlap=0.25)[0] * scale + middle
    for name, stem in zip(model.sources, stems):
        path = folder / f"{name}.wav"
        if name in STEMS and not path.exists():
            soundfile.write(path, stem.cpu().numpy().T, RATE)
