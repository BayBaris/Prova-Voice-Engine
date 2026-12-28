import http.client
import json
import sys
import tempfile
import threading
import unittest
import wave
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent.parent))
from prova_voice.archive import find_lyrics, split_name
from prova_voice.beats import set_to_beat
from prova_voice.ends import settle_ends
from prova_voice.fixes import fix_words
from prova_voice.languages import LANGUAGES, language_of
from prova_voice.lyrics import has_stamps, read_lyrics, read_plain, restamp, write_lyrics
from prova_voice.mapper import drop_late_words
from prova_voice.placing import LETTER, find_marks, mend_marks
from prova_voice.review import apply_checks, doubtful_lines, follow_checks, match_checks
from prova_voice.screen import Desk, Server, make_handler
from prova_voice.song_folder import add_song, plain_name
from prova_voice.song_map import cut_word, find_faults, make_map, write_map
from prova_voice.voice import RATE, SEC, Voice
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


def two_lines():
    lines = [[Word("you", 1.0, 2.9, [1.0] * 3, 0.9)], [Word("me", 3.0, 4.0, [3.0] * 2, 0.9)]]
    return make_map("x", {"title": "", "artist": ""}, ENGLISH, 5.0, lines, [0.0, 0.5], 4)


def hum(*notes, seconds=5):
    """Verilen aralıklarda (başlangıç, bitiş, ses gücü) duyulan düz bir ses."""
    at = np.arange(seconds * RATE) / RATE
    loud = sum(((at >= start) & (at < end)) * power for start, end, power in notes)
    return (np.sin(2 * np.pi * 220 * at) * loud).astype(np.float32)


def one_line():
    line = [Word("I", 1.0, 2.0, [1.0], 0.9), Word("love", 2.0, 3.0, [2.0] * 4, 0.9), Word("you", 3.0, 3.5, [3.0] * 3, 0.9)]
    return make_map("x", {"title": "", "artist": ""}, ENGLISH, 5.0, [line], [0.0, 0.5], 4)


class Rules(unittest.TestCase):
    def testSyllablesFollowVowels(self):
        self.assertEqual(cut("tomorrow"), ["to", "mor", "row"])

    def testSilentEIsNoSyllable(self):
        self.assertEqual([cut(word) for word in ("sometimes", "there's", "bye", "smile")],
                         [["some", "times"], ["there's"], ["bye"], ["smile"]])

    def testEnglishPairsStayTogether(self):
        for text in ("some|thing", "no|thing", "a|no|ther", "no|where", "con|trol", "chil|dren", "heart|break", "to|ge|ther", "laugh|ing", "rock|et",
                     "some|one", "some|day", "with|out", "bed|room", "sweet|heart", "on|ly", "quick|ly", "deep|ly", "sim|ply", "lit|tle", "fol|low", "eve|ry", "Oh|-oh", "a|cross"):
            self.assertEqual("|".join(cut(text.replace("|", ""))), text)

    def testEnglishSyllablesAreCounted(self):
        for text in ("play|ing", "be|ing", "go|in'", "qui|et", "li|on", "di|a|mond", "cre|ate", "crea|ture", "i|de|a", "po|em", "ra|di|o", "could|n't", "is|n't",
                     "don't", "hun|dred", "may|be", "eve|ning", "side|walk", "king", "coin", "a|gain", "die", "real", "peo|ple", "sta|tion", "loved", "nee|ded", "re|quest",
                     "ro|ses", "hates", "weren't", "move|ment", "lone|some", "bye-|bye", "yeah-|yeah", "be|yond"):
            self.assertEqual("|".join(cut(text.replace("|", ""))), text)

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
            self.assertEqual(read_plain(path, TURKISH), [("Affet beni", ["Affet", "beni"]), ("(ah) Gölgen, uzarken", ["Gölgen", "uzarken"])])

    def testWrittenLyricsReadBack(self):
        lines = [(59.999, "Affet beni,"), (125.4, "Gölgen")]
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "lyrics.lrc"
            write_lyrics(path, lines)
            self.assertTrue(has_stamps(path))
            self.assertEqual(read_lyrics(path, TURKISH), [(60.0, ["Affet", "beni"]), (125.4, ["Gölgen"])])
            self.assertEqual(restamp(path, [None, 126], TURKISH), "[01:00.00] Affet beni,\n[02:06.00] Gölgen\n")

    def testLineStartsAreHeard(self):
        chances = np.full((400, len(ENGLISH.table)), -9.0)
        chances[:, 0] = 0
        for start, word in ((50, "hey"), (300, "you")):
            for k, code in enumerate(ENGLISH.spell(word)):
                chances[start + 5 * k, [0, code]] = -9, 0
        frames = round(len(chances) * LETTER / SEC)
        marks = find_marks([["hey"], ["you"]], chances, Voice(None, np.ones(frames), np.zeros(frames)), ENGLISH)
        self.assertEqual(marks, [1.0, 6.0])

    def testEveryVoiceAfterSilenceGetsItsLine(self):
        chances = np.full((500, len(ENGLISH.table)), -8.0)
        chances[:, 0] = 0
        frames = np.arange(round(len(chances) * LETTER / SEC)) * SEC
        power = ((frames > 1) & (frames < 2) | (frames > 6) & (frames < 7)).astype(float)
        marks = find_marks([["hello", "there", "stranger"], ["hello", "again", "stranger"]], chances, Voice(None, power, np.zeros(len(frames))), ENGLISH)
        self.assertAlmostEqual(marks[0], 1, delta=0.25)
        self.assertAlmostEqual(marks[1], 6, delta=0.25)

    def testLyricsLongerThanSongAreRefused(self):
        silent = Voice(None, np.ones(10), np.zeros(10))
        with self.assertRaisesRegex(ValueError, "sığmıyor"):
            find_marks([["hello"]], np.zeros((5, len(ENGLISH.table))), silent, ENGLISH)

    def testShiftMovesWholeLine(self):
        song = two_lines()
        self.assertEqual(follow_checks(song, [{"start": 3.0, "by": -0.2}]), [])
        settle_ends(song, Voice(hum((1, 5, .5)), None, None))
        self.assertEqual([line["start"] for line in song["lines"]], [1.0, 2.8])
        self.assertEqual(song["lines"][0]["end"], 2.8)
        self.assertEqual(song["lines"][1]["words"][0]["syllables"][0]["start"], 2.8)
        self.assertEqual(find_faults(song), [])

    def testShiftStopsAtNeighbour(self):
        song = two_lines()
        checks = [{"start": 3.0, "by": -1.99}, {"start": 1.0, "by": 1.97}, {"start": 9.0, "by": 0.1}]
        self.assertEqual(follow_checks(song, checks), checks)
        self.assertEqual(song, two_lines())

    def testCheckedLineStaysWhereItWasPut(self):
        song = two_lines()
        self.assertEqual(follow_checks(song, [{"start": 2.8, "by": 0.1}, {"start": 1.1, "by": 0}]), [])
        self.assertEqual([line["start"] for line in song["lines"]], [1.1, 2.9])

    def testOnlyTheMiddleLeavesTheBeat(self):
        words = [Word("I", at, at + 0.2, [at], 1.0) for at in (*range(1, 31), 31.1, 32.12)]
        set_to_beat([words], list(range(40)), Voice(None, None, np.zeros(4000)), 4)
        self.assertAlmostEqual(words[-2].start, 31, delta=0.01)
        self.assertAlmostEqual(words[-1].start, 32.12, delta=0.01)

    def testStrayRepeatReturnsToItsPlace(self):
        lines, marks = [["a"], ["b"], ["c"]] * 4, [at + 10 * turn for turn in range(4) for at in (1.0, 4.0, 8.0)]
        self.assertEqual(mend_marks(lines, marks), marks)
        self.assertEqual(mend_marks(lines, marks[:4] + [12.5] + marks[5:]), marks)

    def testNearestCheckOwnsTheLine(self):
        checks = [{"start": 3.3, "by": -0.2}, {"start": 3.1, "by": 0.1}, {"start": 9.0, "by": 0}]
        self.assertEqual(match_checks(two_lines(), checks), {1: checks[1]})

    def testWordMovesAlone(self):
        song = one_line()
        self.assertEqual(follow_checks(song, [{"start": 1.0, "by": 0.0, "words": [{"word": 1, "text": "love", "by": 0.4}]}]), [])
        settle_ends(song, Voice(hum((1, 5, .5)), None, None))
        self.assertEqual([(word["start"], word["end"]) for word in song["lines"][0]["words"]], [(1.0, 2.4), (2.4, 3.0), (3.0, 5.0)])
        self.assertEqual(song["lines"][0]["words"][1]["syllables"], [{"text": "love", "start": 2.4, "end": 3.0}])
        self.assertEqual(find_faults(song), [])

    def testFirstWordMovesLineStart(self):
        song = one_line()
        follow_checks(song, [{"start": 1.0, "by": 0.1, "words": [{"word": 0, "text": "I", "by": 0.2}]}])
        self.assertEqual((song["lines"][0]["start"], song["lines"][0]["words"][1]["start"]), (1.3, 2.1))

    def testWordStopsAtNeighbour(self):
        for word, text, by in ((1, "love", 0.97), (1, "love", -0.97), (0, "I", -1.1), (2, "you", 3.0), (1, "hate", 0.1), (7, "you", 0.1)):
            song, checks = one_line(), [{"start": 1.0, "by": 0.0, "words": [{"word": word, "text": text, "by": by}]}]
            self.assertEqual(follow_checks(song, checks), checks)
            self.assertEqual(song, one_line())

    def testNeighbourMakesRoom(self):
        song = one_line()
        moves = [{"word": 1, "text": "love", "by": 1.2}, {"word": 2, "text": "you", "by": 1.0}]
        self.assertEqual(follow_checks(song, [{"start": 1.0, "by": 0.0, "words": moves}]), [])
        self.assertEqual([word["start"] for word in song["lines"][0]["words"]], [1.0, 3.2, 4.0])

    def testMovingBackRestoresTheMap(self):
        with tempfile.TemporaryDirectory() as place:
            desk, folder = Desk(Path(place)), Path(place) / "x"
            (folder / "work").mkdir(parents=True)
            (folder / "song.json").write_text("{}", encoding="utf-8")
            sound = hum((1, 1.9, .5), (2, 2.7, .5), (3, 4, .5))
            with wave.open(str(folder / "work/vocals.wav"), "wb") as file:
                file.setparams((1, 2, RATE, 0, "NONE", ""))
                file.writeframes((sound * 32767).astype("<i2").tobytes())
            first = one_line()
            write_map(folder / "work/placed.json", first)
            settle_ends(first, Voice(sound, None, None))
            self.assertEqual(desk.check("x", 0, -0.9, 1)["song"]["lines"][0]["words"][0]["end"], 1.1)
            with self.assertRaisesRegex(ValueError, "Kelime"):
                desk.check("x", 0, -0.2, 1)
            desk.check("x", 0, 0.5)
            desk.check("x", 0, 0.9, 1)
            desk.check("x", 0, -0.5)
            made = json.loads((folder / "map.json").read_text(encoding="utf-8"))
            made["lines"][0]["words"][1]["trust"] = 0.9
            self.assertEqual(made, first)
            desk.close()

    def testEndFollowsTheVoice(self):
        song = one_line()
        settle_ends(song, Voice(hum((1, 1.5, .5), (2, 3, .5), (3, 4.4, .5), (4.4, 5, .02)), None, None))
        ends = [word["end"] for word in song["lines"][0]["words"]]
        self.assertAlmostEqual(ends[0], 1.5, delta=0.03)
        self.assertEqual(ends[1], 3.0)
        self.assertAlmostEqual(ends[2], 4.4, delta=0.03)
        self.assertEqual(song["lines"][0]["end"], ends[2])

    def testHandEndWins(self):
        voice = Voice(hum((1, 5, .5)), None, None)
        for word, text, long, end in ((2, "you", 1.2, 4.2), (1, "love", 0.5, 2.5), (1, "love", 9.0, 3.0), (2, "me", 1.2, 5.0)):
            song = one_line()
            self.assertEqual(apply_checks(song, [{"start": 1.0, "by": 0.0, "words": [{"word": word, "text": text, "by": 0.0, "long": long}]}], voice), [])
            self.assertEqual(song["lines"][0]["words"][word]["end"], end)
            self.assertEqual(song["lines"][0]["end"], song["lines"][0]["words"][-1]["end"])

    def testOpeningConsonantIsNoEnd(self):
        song = one_line()
        settle_ends(song, Voice(hum((1, 1.04, .3), (1.08, 1.8, .5), (2, 2.02, .1), (2.07, 2.6, .5), (3, 4, .5)), None, None))
        for word, end in zip(song["lines"][0]["words"], (1.8, 2.6, 4.0)):
            self.assertAlmostEqual(word["end"], end, delta=0.03)

    def testSilentWordKeepsAShortEnd(self):
        song = one_line()
        settle_ends(song, Voice(np.zeros(5 * RATE, np.float32), None, None))
        self.assertEqual(find_faults(song), [])

    def testUnclearLinesAreDoubtful(self):
        song = two_lines()
        song["lines"][1]["words"][0]["trust"] = 0.1
        frames = round(5 / SEC)
        self.assertEqual(doubtful_lines(song, Voice(None, np.ones(frames), np.zeros(frames))), [1])

    def testScreenRefusesOtherSites(self):
        with tempfile.TemporaryDirectory() as folder:
            desk = Desk(Path(folder))
            server = Server(("127.0.0.1", 0), make_handler(desk))
            threading.Thread(target=server.serve_forever, daemon=True).start()
            home = f"127.0.0.1:{server.server_port}"

            def ask(method, path, **headers):
                line = http.client.HTTPConnection("127.0.0.1", server.server_port, timeout=5)
                line.request(method, path, b"{}" if method == "POST" else None, {"Host": home} | {name.replace("_", "-"): value for name, value in headers.items()})
                code = line.getresponse().status
                line.close()
                return code

            self.assertEqual(ask("GET", "/songs"), 200)
            self.assertEqual(ask("GET", "/songs", Host="evil.test"), 403)
            self.assertEqual(ask("GET", "/songs/..%2F..%2Fsecret"), 404)
            self.assertEqual(ask("POST", "/songs", X_Prova="1"), 403)
            self.assertEqual(ask("POST", "/songs", X_Prova="1", Origin="http://evil.test"), 403)
            self.assertEqual(ask("POST", "/songs", Origin=f"http://{home}"), 403)
            self.assertEqual(ask("POST", "/songs", X_Prova="1", Origin=f"http://{home}"), 400)
            server.shutdown()
            server.server_close()
            desk.close()

    def testUsualTextOfTheSameSongIsPicked(self):
        hit = lambda artist, seconds, text: {"trackName": "Uzun Yol", "artistName": artist, "duration": seconds, "plainLyrics": text}
        hits = [hit("Kuzey", 200, "a\nb"), hit("Kuzey", 201, "a\nb\nc"), hit("KUZEY", 202, "A\nb\nc!"), hit("Güney", 200, "x"), hit("Kuzey", 260, "y"), hit("Kuzey", 200, None)]
        self.assertEqual(find_lyrics("uzun yol", "Kuzey, Batı", 200, lambda query: hits), "a\nb\nc")
        self.assertIsNone(find_lyrics("Başka", "Kuzey", 200, lambda query: hits))

    def testNamesComeFromTheFile(self):
        self.assertEqual(split_name("Kuzey - Uzun Yol (Official Video) [4K]"), ("Uzun Yol", "Kuzey"))
        self.assertEqual(split_name("kayit_01"), ("kayit 01", ""))

    def testLanguageIsGuessed(self):
        self.assertEqual([language_of(text) for text in ("Uzun yolun sonuna gün doğuyor", "Long is the road")], ["tr", "en"])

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
