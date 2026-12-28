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


SILENT_E = (r"([aeiouy][^aeiouy]+)e(?=thing|one|where|what|how|time|day|body|light|walk|side|place|some|ness|ly|ful|less|self|ry)"
            r"|(^ev)e(?=ning)|([vgszrt])e(?=ments?$)|(r)e(?=n't$)|(y)e(?=$|-)")
# Yan yana durup iki hece söylenen ünlüler: play|ing, go|in', qui|et, di|a|mond, cre|ate, i|de|a, po|em, ra|di|o.
HIATUS = (r"[aeiou][aeiouy]*?(?=ing(s|'s)?$|in'$)|(?<=^qw)i(?=et)|(?<=^l)i(?=on)|(?<=^[dr])i(?=a|ot)|(?<=^v)i(?=o)|(?<=^sc)i(?=en)|(?<=^p)i(?=ano)"
          r"|(?<=^rad)i(?=o)|(?<=^vid)e(?=o)|(?<=^ster)e(?=o)|(?<=^cr)e(?=at(?!ure))|(?<=^b)e(?=yond)|(?<=^id)e(?=a)|(?<=^ar)e(?=a)|(?<=^p)o(?=e[mt])")


def english_syllables(word):
    """Hecelerin başladığı harf sıraları; okunmayan e hece saymaz (some|thing, there's, bye)."""
    plain = re.sub(SILENT_E, r"\1\2\3\4\5_", word.lower().replace("qu", "qw"))
    plain = re.sub(r"(?<=[^aeiouyscxzg])e(?='(s|re|ve|ll)$)", "_", plain)
    cores = [match.span() for match in re.finditer(HIATUS + r"|[aeiou][aeiouy]*|(?<=[^aeiouy\-])y|(?<=[dst])n(?='t$)", plain)]
    spoken_end = r"[^aeiouyl]le[sd]?$|[td]ed$|([scxzg]|[cs]h)es$|^(maybe|(hundr|sacr|nak|wick)ed)$"
    if len(cores) > 1 and re.search(r"[^aeiouy]e[sd]?$", plain) and not re.search(spoken_end, plain):
        cores.pop()
    return [0] + [start - onset_size(plain[before:start], plain[start:]) for (_, before), (start, _) in zip(cores, cores[1:])]


def onset_size(between, rest):
    """İki ünlünün arasındaki harflerden kaçının sonraki heceyle söylendiği (no|where, con|trol, rock|et)."""
    if rest.startswith("n't") or re.search(r"(gh|ck|x|_)$", between) or re.match(r"th(out|in$)", between + rest):
        return 0
    if len(between) > 1 and between[-1] == "l" and re.fullmatch("e[sd]?", rest):
        return 2
    if re.search(r"(th|[scpw]h|qw|[ptcbdgf]r|[pcbgf]l)$", between) and not re.match("theart|droom", between[-2:] + rest) and (between[-1] != "l" or len(between) > 2 or rest != "y"):
        return 2
    return min(1, len(between))


def turkish_syllables(word):
    """Hecelerin başladığı harf sıraları; her ünlü bir hecedir, önündeki tek ünsüzü alır (gü|ne|ş'i)."""
    vowels = [match.start() for match in re.finditer("[aeıioöuüâîûAEIİOÖUÜÂÎÛ]", word)]
    onsets = [at - 2 if word[at - 1:at] in ("'", "’") else at - 1 for at in vowels]
    return [max(vowels[i - 1] + 1, at) if i else 0 for i, at in enumerate(onsets)] or [0]


def turkish_capitals(text):
    return text.translate(str.maketrans("iıâîûÂÎÛ", "İIAİUAİU")).upper()


def language_of(lyrics):
    """Sözde Türkçeye özgü harf varsa Türkçe, yoksa İngilizce."""
    return "tr" if sum(char in "ğşıçöüİĞŞÇÖÜ" for char in lyrics) * 100 > len(lyrics) else "en"


LANGUAGES = {
    "en": Language("en", "-|ETAONIHSRDLUMWCFGYPBVK'XJQZ", str.upper, english_syllables, "WAV2VEC2_ASR_BASE_960H"),
    "tr": Language("tr", "-|ABCÇDEFGĞHIİJKLMNOÖPQRSŞTUÜVWXYZ", turkish_capitals, turkish_syllables,
                   "mpoyraz/wav2vec2-xls-r-300m-cv7-turkish", "708639f50559d7970f462e13ec64d3f059ca89f6"),
}
