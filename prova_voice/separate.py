import random

import soundfile
import torch
from demucs.apply import apply_model
from demucs.pretrained import get_model

from .sound import RATE, read_sound


def stand_in(mix):
    """Sesi kullanılmayan modelin yerine geçer; rastgele sayı sırasını model kadar ilerletir ki öbür modellerin sonucu değişmesin."""
    random.randrange(1)
    return mix.new_zeros(len(mix), 4, *mix.shape[1:])


def separate(source, folder, names):
    """Şarkıdan, adı verilen seslerin eksik olanlarını ayırıp klasöre yazar; "rest", ayrılanların dışında kalan sestir."""
    mix = torch.from_numpy(read_sound(source))
    missing = [name for name in names if not (folder / f"{name}.wav").exists()]
    if set(missing) - {"rest"}:
        write_stems(mix, folder, missing)
    if "rest" in missing:
        stems = [read_sound(folder / f"{name}.wav") for name in names if name != "rest"]
        soundfile.write(folder / "rest.wav", (mix.numpy() - sum(stems)).T, RATE)


def write_stems(mix, folder, names):
    device = "cuda" if torch.cuda.is_available() else "cpu"
    try:
        bag, stems = split(mix, names, device)
    except torch.OutOfMemoryError:
        torch.cuda.empty_cache()
        bag, stems = split(mix, names, "cpu")
    for name, stem in zip(bag.sources, stems):
        if name in names:
            soundfile.write(folder / f"{name}.wav", stem.cpu().numpy().T, RATE)


def split(mix, names, device):
    bag = get_model("htdemucs_ft")
    # Paketteki her model tek bir sesi ayırır.
    for name, model in zip(bag.sources, bag.models):
        if name not in names:
            model.forward = stand_in
    middle, scale = mix.mean(), mix.std() + 1e-8
    # Model sesi rastgele kaydırarak dinler; sabit tohum aynı şarkıda aynı sonucu verir.
    random.seed(0)
    return bag, apply_model(bag, ((mix - middle) / scale)[None], device=device, split=True, overlap=0.25)[0] * scale + middle
