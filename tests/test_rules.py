import sys
import tempfile
import unittest
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent.parent))
from prova_voice.fixes import fix_words
from prova_voice.languages import LANGUAGES
from prova_voice.lyrics import has_stamps, read_lyrics, read_plain, write_lyrics
from prova_voice.mapper import drop_late_words
from prova_voice.placing import LETTER, find_marks
from prova_voice.song_folder import add_song, plain_name
from prova_voice.song_map import cut_word, find_faults, make_map
from prova_voice.voice import SEC, Voice
from prova_voice.words import Word

ENGLISH = LANGUAGES["en"]
TURKISH = LANGUAGES["tr"]


def cut(text, language=ENGLISH):
    starts = language.syllable_starts(text)
    return [text[a:b] for a, b in zip(starts, starts[1:] + [None])]


def read(text):
    with tempfile.TemporaryDirectory() as folder:
        path = Path(folder) / "lyrics.lrc"
        path.write_text(text, encoding="utf-8")
        return read_lyrics(path, ENGLISH)


class Rules(unittest.TestCase):
    def testSyllablesFollowVowels(self):
        self.assertEqual(cut("tomorrow"), ["to", "mor", "row"])

    def testSilentEIsNoSyllable(self):
        self.assertEqual([cut(word) for word in ("sometimes", "there's", "bye", "smile")],
                         [["some", "times"], ["there's"], ["bye"], ["smile"]])

    def testTurkishSyllables(self):
        self.assertEqual([cut(word, TURKISH) for word in ("İstanbul", "saat", "Türkçe", "gözlerinden", "kâğıt", "Ali'nin", "Güneş'i", "bir")],
                         [["İs", "tan", "bul"], ["sa", "at"], ["Türk", "çe"], ["göz", "le", "rin", "den"], ["kâ", "ğıt"], ["A", "li'", "nin"], ["Gü", "ne", "ş'i"], ["bir"]])

    def testTurkishDottedAndDotlessI(self):
        self.assertEqual("".join(TURKISH.table[at] for at in TURKISH.spell("ısı İçin kâr")), "ISIİÇİNKAR")

    def testFixFindsTurkishCapital(self):
        line = [Word("İçin", 1.0, 1.4, [1.0] * 4, 0.2)]
        fix_words([line], {"1.0": {"için": 1.2}}, TURKISH)
        self.assertEqual(line[0].start, 1.2)

    def testLyricsKeepOnlyStampedLines(self):
        self.assertEqual(read("[ar:Biri]\n[00:01.50]Hello, (ooh) don’t\n[01:02]\n"), [(1.5, ["Hello", "don't"]), (62.0, [])])

    def testUnreadableWordIsNamed(self):
        with self.assertRaisesRegex(ValueError, "1999"):
            read("[00:01.50]Back in 1999\n")

    def testEmptyLyricsAreRefused(self):
        with self.assertRaises(ValueError):
            read("Hello\n")

    def testSyllablesTakeTheirLetterTimes(self):
        word = Word("tomorrow", 1.0, 3.0, [1.0, 1.0, 1.4, 1.4, 1.4, 2.5, 2.5, 2.5], 0.5)
        self.assertEqual([part["start"] for part in cut_word(word, ENGLISH)], [1.0, 1.4, 2.5])

    def testCollapsedSyllablesSpreadEvenly(self):
        word = Word("ending", 1.0, 2.0, [1.0, 1.0, 2.0, 2.0, 2.0, 2.0], 0.5)
        self.assertEqual([(part["start"], part["end"]) for part in cut_word(word, ENGLISH)], [(1.0, 1.5), (1.5, 2.0)])

    def testFixMovesSyllables(self):
        line = [Word("hello", 1.0, 1.4, [1.0] * 5, 0.2), Word("you", 2.0, 2.5, [2.0] * 3, 0.9)]
        fix_words([line], {"1.0": {"hello": [1.1, 1.5]}}, ENGLISH)
        self.assertEqual((line[0].start, line[0].letters, line[0].trust), (1.1, [1.1, 1.1, 1.1, 1.5, 1.5], 1.0))

    def testFixForMissingWordIsNamed(self):
        with self.assertRaisesRegex(ValueError, "world"):
            fix_words([[Word("hello", 1.0, 1.4, [1.0] * 5, 0.2)]], {"1.0": {"world": 1.2}}, ENGLISH)

    def testPlainLyricsSkipHeadings(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "song.txt"
            path.write_text("[Nakarat]\nAffet beni\n\n(ah) Gölgen, uzarken", encoding="utf-8")
            self.assertFalse(has_stamps(path))
            self.assertEqual(read_plain(path, TURKISH), [["Affet", "beni"], ["Gölgen", "uzarken"]])

    def testWrittenLyricsReadBack(self):
        lines = [(59.99, ["Affet", "beni"]), (125.4, ["Gölgen"])]
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "lyrics.lrc"
            write_lyrics(path, lines)
            self.assertTrue(has_stamps(path))
            self.assertEqual(read_lyrics(path, TURKISH), lines)

    def testLineStartsAreHeard(self):
        chances = np.full((400, len(ENGLISH.table)), -9.0)
        chances[:, 0] = 0
        for start, word in ((50, "hey"), (300, "you")):
            for k, code in enumerate(ENGLISH.spell(word)):
                chances[start + 5 * k, [0, code]] = -9, 0
        frames = round(len(chances) * LETTER / SEC)
        marks = find_marks([["hey"], ["you"]], chances, Voice(None, np.ones(frames), np.zeros(frames)), ENGLISH)
        self.assertEqual([start for start, _ in marks], [1.0, 6.0])

    def testLyricsLongerThanSongAreRefused(self):
        silent = Voice(None, np.ones(10), np.zeros(10))
        with self.assertRaisesRegex(ValueError, "sığmıyor"):
            find_marks([["hello"]], np.zeros((5, len(ENGLISH.table))), silent, ENGLISH)

    def testFolderNameIsPlainAscii(self):
        self.assertEqual([plain_name(title) for title in ("Işığın Şarkısı", "I Can't", "♪")], ["isigin-sarkisi", "i-cant", "song"])

    def testMissingSoundIsNamed(self):
        with self.assertRaises(FileNotFoundError) as caught:
            add_song(Path("yok.mp3"), Path("yok.lrc"))
        self.assertEqual(caught.exception.filename, "yok.mp3")

    def testDroppedWordsAreReturned(self):
        lines = [[Word("a", 1.0, 1.5, [1.0], 0.9), Word("b", 2.4, 2.5, [2.4], 0.9)], [Word("c", 2.0, 2.5, [2.0], 0.9)]]
        self.assertEqual([word.text for word in drop_late_words(lines)], ["b"])
        self.assertEqual([word.text for line in lines for word in line], ["a", "c"])

    def testDisorderIsReported(self):
        lines = [[Word("you", 2.0, 2.5, [2.0] * 3, 0.9), Word("me", 1.0, 1.5, [1.0] * 2, 0.9)]]
        song = make_map("x", {"title": "", "artist": ""}, ENGLISH, 3.0, lines, [0.0, 0.5], 4)
        self.assertEqual(len(find_faults(song)), 1)


if __name__ == "__main__":
    unittest.main()
