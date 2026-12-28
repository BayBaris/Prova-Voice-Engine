import random

import soundfile
import torch
from demucs.apply import apply_model
from demucs.pretrained import get_model

from .sound import RATE, read_sound

STEMS = ("vocals", "drums")


def stand_in(mix):
    """Sesi kullanılmayan modelin yerine geçer; rastgele sayı sırasını model kadar ilerletir ki öbür modellerin sonucu değişmesin."""
    random.randrange(1)
    return mix.new_zeros(len(mix), 4, *mix.shape[1:])


def separate(source, folder):
    """Şarkıdan eksik olan vokal ve davulu ayırıp klasöre yazar."""
    mix = torch.from_numpy(read_sound(source))
    bag = get_model("htdemucs_ft")
    # Paketteki her model tek bir sesi ayırır.
    for name, model in zip(bag.sources, bag.models):
        if name not in STEMS:
            model.forward = stand_in
    device = "cuda" if torch.cuda.is_available() else "cpu"
    middle, scale = mix.mean(), mix.std() + 1e-8
    # Model sesi rastgele kaydırarak dinler; sabit tohum aynı şarkıda aynı sonucu verir.
    random.seed(0)
    stems = apply_model(bag, ((mix - middle) / scale)[None], device=device, split=True, overlap=0.25)[0] * scale + middle
    for name, stem in zip(bag.sources, stems):
        path = folder / f"{name}.wav"
        if name in STEMS and not path.exists():
            soundfile.write(path, stem.cpu().numpy().T, RATE)
