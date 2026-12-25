import re


def read_lyrics(path, language):
    """Satır zamanlı .lrc dosyasını okur: [(saniye, kelimeler)]."""
    lines = []
    for raw in path.read_text(encoding="utf-8-sig").splitlines():
        mark = re.match(r"\[(\d+):(\d+(?:\.\d+)?)\](.*)", raw)
        if not mark:
            continue
        text = re.sub(r"\([^)]*\)", " ", mark[3]).replace("’", "'")
        words = [re.sub(r"^[^\w]+|[^\w]+$", "", word) for word in text.split()]
        words = [word for word in words if word]
        silent = [word for word in words if not language.spell(word)]
        if silent:
            raise ValueError(f"{path.name}, {raw[:10]}: '{silent[0]}' okunduğu gibi yazılmalı, içinde {language.code} harfi yok")
        lines.append((int(mark[1]) * 60 + float(mark[2]), words))
    if not any(words for _, words in lines):
        raise ValueError(f"{path.name}: zaman damgalı söz satırı yok")
    return lines
