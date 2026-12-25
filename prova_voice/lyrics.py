import re

STAMP = re.compile(r"\[(\d+):(\d+(?:\.\d+)?)\](.*)")


def has_stamps(path):
    """Dosyada zaman damgalı satır var mı; yoksa söz düz metindir."""
    return any(STAMP.match(raw) for raw in read_rows(path))


def read_lyrics(path, language):
    """Satır zamanlı .lrc dosyasını okur: [(saniye, kelimeler)]."""
    lines = []
    for raw in read_rows(path):
        mark = STAMP.match(raw)
        if mark:
            lines.append((int(mark[1]) * 60 + float(mark[2]), read_words(mark[3], f"{path.name}, {raw[:10]}", language)))
    if not any(words for _, words in lines):
        raise ValueError(f"{path.name}: zaman damgalı söz satırı yok")
    return lines


def read_plain(path, language):
    """Zamansız söz metnini okur; [Nakarat] gibi başlıkları ve boş satırları atlar: [kelimeler]."""
    lines = [read_words(re.sub(r"\[[^\]]*\]", " ", raw), f"{path.name}, {number}. satır", language) for number, raw in enumerate(read_rows(path), 1)]
    lines = [words for words in lines if words]
    if not lines:
        raise ValueError(f"{path.name}: söz satırı yok")
    return lines


def write_lyrics(path, lines):
    """Bulunan satır başlarını elle düzeltilebilen .lrc dosyasına yazar."""
    path.write_text("".join(f"[{int(start // 60):02}:{start % 60:05.2f}] {' '.join(words)}\n" for start, words in lines), encoding="utf-8")


def read_rows(path):
    try:
        return path.read_text(encoding="utf-8-sig").splitlines()
    except UnicodeDecodeError:
        raise ValueError(f"{path.name}: dosya UTF-8 olarak kaydedilmeli") from None


def read_words(text, where, language):
    text = re.sub(r"\([^)]*\)", " ", text).replace("’", "'")
    words = [re.sub(r"^[^\w]+|[^\w]+$", "", word) for word in text.split()]
    words = [word for word in words if word]
    silent = [word for word in words if not language.spell(word)]
    if silent:
        raise ValueError(f"{where}: '{silent[0]}' okunduğu gibi yazılmalı, içinde {language.code} harfi yok")
    return words
