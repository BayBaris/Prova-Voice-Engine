from dataclasses import dataclass


@dataclass
class Word:
    """Sözün bir kelimesi; anlar saniye, güven 0 ile 1 arasında."""
    text: str
    start: float
    end: float
    letters: list[float]
    trust: float


def same_lines(lines):
    """Sözleri aynı olan satırların sıra numaralarını bir araya toplar."""
    groups = {}
    for index, line in enumerate(lines):
        groups.setdefault(line_text(line), []).append(index)
    return list(groups.values())


def line_text(line):
    return " ".join(word.text.lower() for word in line)


def cut_overlaps(line):
    for word, following in zip(line, line[1:]):
        word.end = min(word.end, following.start)
