import re
from collections.abc import Callable
from dataclasses import dataclass


@dataclass(frozen=True)
class Language:
    """Bir dilin harf tablosu ve heceleme kuralı."""
    code: str
    table: str
    syllable_starts: Callable[[str], list[int]]

    def spell(self, text):
        """Metnin harflerini, harf tablosundaki sütun numaralarına çevirir."""
        return [self.table.index(char) for char in text.upper() if char in self.table[2:]]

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


LANGUAGES = {
    "en": Language("en", "-|ETAONIHSRDLUMWCFGYPBVK'XJQZ", english_syllables),
}
