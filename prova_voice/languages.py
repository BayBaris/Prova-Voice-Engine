import re
from collections.abc import Callable
from dataclasses import dataclass


@dataclass(frozen=True)
class Language:
    """Bir dilin harf modeli, harf tablosu ve heceleme kuralı.

    Tablonun ilk iki sütunu sessizlik ve kelime arasıdır, kalanı büyük harflerdir."""
    code: str
    table: str
    capitals: Callable[[str], str]
    syllable_starts: Callable[[str], list[int]]
    model: str
    revision: str = ""

    def spell(self, text):
        """Metnin harflerini, harf tablosundaki sütun numaralarına çevirir."""
        return [self.table.index(char) for char in self.capitals(text) if char in self.table[2:]]

    def syllable_letters(self, word):
        """Hecelerin, kelimenin tabloda bulunan kaçıncı harfiyle başladığı."""
        return [len(self.spell(word[:at])) for at in self.syllable_starts(word)]


def english_syllables(word):
    """Hecelerin başladığı harf sıraları; okunmayan e hece saymaz (some|thing, there's, bye)."""
    plain = re.sub(r"([aeiouy][^aeiouy]+)e(?=thing|one|where|time|body|light|ness|ly|ful|less|self|ry)", r"\1-", word.lower())
    plain = re.sub(r"(?<=[^aeiouyscxzg])e(?='(s|re|ve|ll)$)|(?<=y)e$", "-", plain)
    cores = [match.span() for match in re.finditer(r"[aeiou][aeiouy]*|(?<=[^aeiouy])y", plain)]
    if len(cores) > 1 and re.search(r"[^aeiouy]e[sd]?$", plain) and not re.search(r"([^aeiouyl]l|t|d)e[sd]$|[^aeiouyl]le$", plain):
        cores.pop()
    return [max(cores[i - 1][1], start - 1) if i else 0 for i, (start, _) in enumerate(cores)] or [0]


def turkish_syllables(word):
    """Hecelerin başladığı harf sıraları; her ünlü bir hecedir, önündeki tek ünsüzü alır (gü|ne|ş'i)."""
    vowels = [match.start() for match in re.finditer("[aeıioöuüâîûAEIİOÖUÜÂÎÛ]", word)]
    onsets = [at - 2 if word[at - 1:at] in ("'", "’") else at - 1 for at in vowels]
    return [max(vowels[i - 1] + 1, at) if i else 0 for i, at in enumerate(onsets)] or [0]


def turkish_capitals(text):
    return text.translate(str.maketrans("iıâîûÂÎÛ", "İIAİUAİU")).upper()


LANGUAGES = {
    "en": Language("en", "-|ETAONIHSRDLUMWCFGYPBVK'XJQZ", str.upper, english_syllables, "WAV2VEC2_ASR_BASE_960H"),
    "tr": Language("tr", "-|ABCÇDEFGĞHIİJKLMNOÖPQRSŞTUÜVWXYZ", turkish_capitals, turkish_syllables,
                   "mpoyraz/wav2vec2-xls-r-300m-cv7-turkish", "708639f50559d7970f462e13ec64d3f059ca89f6"),
}
