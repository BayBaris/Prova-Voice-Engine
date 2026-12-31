import http.client
import importlib.util
import json
import sys
import tempfile
import threading
import time
import unittest
from pathlib import Path
from unittest import mock

import numpy as np
import soundfile

sys.path.insert(0, str(Path(__file__).resolve().parent.parent))
from prova_voice.mapper import map_song
from prova_voice.notes import chart, find_song, grid, hearing
from prova_voice.notes.review import MOST, correct, cut_phrases, doubtful_phrases, toggle_press
from prova_voice.review import read_checks, write_checks
from prova_voice.screen import Desk, Server, make_handler
from prova_voice.song_folder import WORDLESS_STEMS
from prova_voice.song_map import find_faults, write_map

PACE = 0.5


def tune(seed, count=240):
    """Sık ve seyrek yerleri, sıçramaları ve yinelemeleri olan rastgele notalar."""
    rng = np.random.default_rng(seed)
    starts = 1 + np.cumsum(rng.choice([0.03, 0.09, 0.125, 0.25, 0.5, 1.0, 2.5], count, p=[0.05, 0.15, 0.25, 0.25, 0.2, 0.08, 0.02]))
    pitches = np.clip(60 + np.cumsum(rng.integers(-5, 6, count) * (rng.random(count) > 0.3)), 45, 90)
    notes = []
    for i, (start, pitch) in enumerate(zip(starts, pitches)):
        end = float(starts[i + 1]) if i + 1 < count else float(start) + 1
        notes.append({"start": round(float(start), 3), "end": round(end, 3), "pitch": int(pitch), "power": float(rng.uniform(0.2, 1)), "trust": float(rng.uniform(0.3, 1)), "source": "other", "lead": True, "melody": bool(rng.random() > 0.1), "long": end - start >= chart.LONG})
    return notes


def figures(notes, one):
    """Basışların ve aynı tuşun en kısa arası, tuşun melodinin tersine gittiği pay."""
    presses = one["presses"]
    starts = np.array([press["start"] for press in presses])
    lanes = np.array([press["lane"] for press in presses])
    gaps, moves = np.diff(starts), np.diff(lanes)
    pitches = np.array([notes[press["note"]]["pitch"] for press in presses])
    same_source = np.array([notes[a["note"]]["source"] == notes[b["note"]]["source"] for a, b in zip(presses, presses[1:])], bool)
    climbs = np.diff(pitches)
    told = (np.abs(climbs) >= 1) & (gaps < 1.5) & same_source
    return {
        "shortest": float(gaps.min(initial=9)), "sameKey": float(gaps[moves == 0].min(initial=9)),
        "against": float((np.sign(climbs) == -np.sign(moves))[told].mean()) if told.any() else 0.0,
    }


class ChartTest(unittest.TestCase):
    def setUp(self):
        self.beats = list(np.arange(0, 120, PACE))
        self.charts = [(notes, level, chart.make_chart(notes, self.beats, level, np.random.default_rng(seed).random(len(notes)))) for seed, notes in enumerate(map(tune, range(12))) for level in chart.LEVELS]

    def testGapsStayPlayable(self):
        for notes, level, one in self.charts:
            self.assertGreaterEqual(figures(notes, one)["shortest"], max(level.gap, level.beats * PACE) - 2e-3)

    def testSameFingerGetsTime(self):
        for notes, _, one in self.charts:
            self.assertGreaterEqual(figures(notes, one)["sameKey"], chart.SAME_KEY - 1e-6)

    def testKeysFollowMelody(self):
        for notes, level, one in self.charts:
            self.assertLess(figures(notes, one)["against"], 0.05 if len(level.keys) == 4 else 0.35)

    def testHarderHasMore(self):
        for i in range(0, len(self.charts), 3):
            easy, medium, hard = (len(one["presses"]) for _, _, one in self.charts[i: i + 3])
            self.assertTrue(easy < medium < hard)

    def testPressesSitOnNotes(self):
        for notes, _, one in self.charts:
            for press in one["presses"]:
                self.assertEqual(press["start"], notes[press["note"]]["start"])

    def testHoldsReleaseBeforeNext(self):
        for _, _, one in self.charts:
            for press, following in zip(one["presses"], one["presses"][1:]):
                self.assertLessEqual(press["end"], following["start"])


def sung(start, **traits):
    """Öndeki seste vuruşsuz başlayan bir nota."""
    return {"start": start, "end": start + 0.3, "pitch": 65, "power": 0.8, "trust": 0.5, "source": "vocals", "lead": True, "melody": True, "long": False} | traits


def struck(start, **traits):
    return sung(start, pitch=40, trust=1.0, source="drums", lead=False, **traits)


class ApartTest(unittest.TestCase):
    beats = list(np.arange(0, 48, 0.6))

    def close(self):
        """Orta ile Zor'u aynı çıkan şarkı: yarım vuruşların ikisinde güçlü, birinde zayıf melodi, dördüncüsünde yalnız bas var."""
        halves = ({}, {}, {"power": 0.35}, {"source": "bass", "lead": False, "trust": 0.9})
        notes = [sung(at, end=at + 0.1) for at in self.beats] + [sung(round(at + 0.3, 3), end=at + 0.4, **halves[i % 4]) for i, at in enumerate(self.beats)]
        return sorted(notes, key=lambda note: note["start"])

    def sizes(self, charts):
        return tuple(len(one["presses"]) for one in charts)

    def testCloseLevelsAreParted(self):
        notes = self.close()
        self.assertEqual(self.sizes(chart.make_chart(notes, self.beats, level, [1.0] * 160) for level in chart.LEVELS), (80, 140, 140))
        self.assertEqual(self.sizes(chart.make_charts(notes, self.beats, [1.0] * 160)), (80, 120, 159))

    def testUnclearNotesAreNotAdded(self):
        notes = self.close()
        attacks = [0.0 if note["source"] == "bass" else 1.0 for note in notes]
        self.assertEqual(self.sizes(chart.make_charts(notes, self.beats, attacks)), (80, 120, 140))

    def testMediumStaysAboveEasy(self):
        for seed in range(12):
            notes, rng = tune(seed), np.random.default_rng(seed)
            for note in notes:
                note["start"] = round(round(note["start"] / 0.25) * 0.25, 3)
            notes = list({note["start"]: note for note in notes}.values())
            attacks = rng.random(len(notes))
            before = [chart.make_chart(notes, list(np.arange(0, 120, PACE)), level, attacks) for level in chart.LEVELS]
            easy, medium, _ = self.sizes(chart.make_charts(notes, list(np.arange(0, 120, PACE)), attacks))
            self.assertGreaterEqual(medium, min(chart.ABOVE_EASY * easy, self.sizes(before)[1]))

    def testPartedLevelsStay(self):
        beats = list(np.arange(0, 120, PACE))
        for seed in range(12):
            notes, attacks = tune(seed), np.random.default_rng(seed).random(240)
            before = [chart.make_chart(notes, beats, level, attacks) for level in chart.LEVELS]
            if len(before[2]["presses"]) >= chart.APART * len(before[1]["presses"]):
                self.assertEqual(chart.make_charts(notes, beats, attacks), before)


class UnheardTest(unittest.TestCase):
    def pressed(self, *notes):
        """Kaynağı davul olan ya da net başlayan notaların vuruşu duyulur; basılan notaların başlangıçları."""
        notes = sorted(notes, key=lambda note: note["start"])
        attacks = [1.0 if note["trust"] > 0.9 else 0.0 for note in notes]
        presses = chart.make_chart(notes, list(np.arange(0, 9, PACE)), chart.LEVELS[1], attacks)["presses"]
        return [(notes[press["note"]]["source"], press["start"]) for press in presses]

    def testUnheardPressMovesToStrike(self):
        self.assertEqual(self.pressed(sung(1), struck(1.15)), [("drums", 1.15)])

    def testStrikeAtOnceKeepsMelody(self):
        self.assertEqual(self.pressed(sung(1), struck(1.01)), [("vocals", 1)])

    def testClearMelodyStays(self):
        self.assertEqual(self.pressed(sung(1, trust=1.0), struck(1.15)), [("vocals", 1)])

    def testNoStrikeNearLeavesNoHole(self):
        self.assertEqual(self.pressed(sung(1), sung(2), struck(1.5, power=0.2)), [("vocals", 1), ("vocals", 2)])

    def testSwapKeepsDistance(self):
        self.assertEqual(self.pressed(sung(1, trust=1.0), sung(1.4), struck(1.2)), [("vocals", 1), ("vocals", 1.4)])

    def testLeadStrikeComesFirst(self):
        self.assertEqual(self.pressed(sung(1), sung(1.2, trust=1.0), struck(0.8)), [("vocals", 1.2)])


def played(pitches, pace):
    """Eşit aralıklı, sönerek çalınan notalar."""
    sound = np.zeros(int((len(pitches) + 2) * pace * hearing.RATE), np.float32)
    at = np.arange(int(pace * hearing.RATE)) / hearing.RATE
    for place, pitch in enumerate(pitches, 1):
        tone = 440 * 2 ** ((pitch - 69) / 12)
        first = int(place * pace * hearing.RATE)
        sound[first: first + len(at)] += sum(np.sin(2 * np.pi * part * tone * at) / part for part in range(1, 6)) * np.exp(-3 * at) * 0.3
    return sound


def make_folder(folder, sound):
    """Ayrılmış sesleri hazır bir sözsüz şarkı klasörü."""
    (folder / "work").mkdir()
    (folder / "song.json").write_text(json.dumps({"title": "Ezgi", "artist": "", "wordless": True}), encoding="utf-8")
    for name in WORDLESS_STEMS:
        soundfile.write(folder / f"work/{name}.wav", sound if name == "rest" else np.zeros_like(sound), hearing.RATE)
    return folder


class GridTest(unittest.TestCase):
    def testBeatBeforeStartIsSilent(self):
        line = np.array([1.0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 5])
        self.assertEqual([grid.around(line, at) for at in (-10 * grid.SEC, -2.5 * grid.SEC, 0)], [0, 1, 1])


class SongTest(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.tune = [60, 64, 67, 72, 71, 67, 64, 62] * 4
        cls.song = find_song({"other": played(cls.tune, PACE)}, "x")

    def testNotesAreHeard(self):
        front = [note for note in self.song["notes"] if note["lead"] and note["melody"]]
        self.assertEqual([note["pitch"] for note in front], self.tune)
        self.assertLess(max(abs(note["start"] - PACE * place) for place, note in enumerate(front, 1)), 0.02)

    @unittest.skipUnless(importlib.util.find_spec("onnx"), "onnx kurulu değil")
    def testPitchModelMatches(self):
        from onnx.reference import ReferenceEvaluator
        from prova_voice.export import FRAMES, pitch_model
        sound = played(self.tune[:4], PACE)
        seen = hearing.shape_of(sound)
        frames = np.zeros((len(seen), FRAMES), np.float32)
        frames[:, : seen.shape[1]] = seen / (np.percentile(seen.sum(axis=0), 95) + 1e-9)
        power = ReferenceEvaluator(pitch_model()).run(None, {"seen": frames})[0][:, : seen.shape[1]]
        self.assertLess(np.abs(power - hearing.pitch_powers(sound)).max(), 1e-3)

    def testSongHasNoFaults(self):
        self.assertEqual(find_faults(self.song), [])

    def testStrayPressIsReported(self):
        press = self.song["charts"][0]["presses"][0]
        broken = self.song | {"charts": [{"level": "easy", "presses": [press | {"start": press["start"] + 1}]}]}
        self.assertEqual(len(find_faults(broken)), 1)

    def testFolderBecomesMap(self):
        with tempfile.TemporaryDirectory() as place:
            song, faults, left_out = map_song(make_folder(Path(place), played(self.tune, PACE)))
            self.assertEqual(json.loads((Path(place) / "map.json").read_text(encoding="utf-8")), song)
        self.assertEqual((song["title"], song["lines"], faults, left_out), ("Ezgi", [], [], []))

    def testSilenceIsRefused(self):
        with tempfile.TemporaryDirectory() as place, self.assertRaisesRegex(ValueError, "nota duyulmuyor"):
            map_song(make_folder(Path(place), np.zeros(hearing.RATE * 5, np.float32)))

    def testDrumsAloneWork(self):
        rng, sound = np.random.default_rng(0), np.zeros(hearing.RATE * 12, np.float32)
        for at in np.arange(0.5, 11, PACE):
            first = int(at * hearing.RATE)
            sound[first: first + 2000] += rng.normal(size=2000) * np.exp(-np.arange(2000) / 400) * 0.4
        song = find_song({"drums": sound, "other": np.zeros_like(sound)}, "x")
        self.assertEqual(find_faults(song), [])
        self.assertGreater(len(song["charts"][0]["presses"]), 10)


def small_song(starts, bars=(0.0, 2.0, 4.0, 6.0, 8.0, 10.0, 12.0, 14.0), length=16.0, held=(), trust=0.9):
    """Verilen anlarda birer notası olan, her notasına her zorlukta basılan şarkı."""
    notes = [{"start": at, "end": round(at + (held[at] if at in held else 0.2), 3), "pitch": 60, "height": 0.5, "power": 0.8, "trust": trust, "source": "other", "lead": True, "melody": True, "long": at in held} for at in starts]
    presses = lambda: [{"note": i, "lane": i % 2, "start": note["start"], "end": note["end"] if note["long"] else note["start"]} for i, note in enumerate(notes)]
    return {"format": "song-map", "version": 1, "id": "x", "title": "x", "artist": "", "language": "", "duration": length, "beats": [], "bars": list(bars),
            "sections": [{"start": 0.0, "end": length, "kind": "A"}], "lines": [], "notes": notes,
            "charts": [{"level": level.name, "keys": level.keys, "presses": presses()} for level in chart.LEVELS]}


def press_starts(song):
    return [[press["start"] for press in one["presses"]] for one in song["charts"]]


class ReviewTest(unittest.TestCase):
    starts = [1.0, 3.0, 7.5, 8.0, 9.0, 12.0]

    def testNoChecksChangeNothing(self):
        song = small_song(self.starts, held={3.0: 2.0})
        self.assertEqual(correct(song, [])[0], song)

    def testPhrasesAreFourBars(self):
        self.assertEqual([(phrase["start"], phrase["end"]) for phrase in cut_phrases(small_song(self.starts))], [(0.0, 8.0), (8.0, 16.0)])

    def testShortTailJoinsLastPhrase(self):
        song = small_song(self.starts, bars=[*np.arange(0, 17.0, 2)], length=16.5)
        self.assertEqual([phrase["end"] for phrase in cut_phrases(song)], [8.0, 16.5])

    def testSongWithoutBarsHasPhrases(self):
        song = small_song(self.starts, bars=())
        self.assertEqual([phrase["start"] for phrase in cut_phrases(song)], [0.0, 8.0])
        self.assertEqual(press_starts(correct(song, [{"start": 8.0, "by": 0.03}])[0])[0], [1.0, 3.0, 7.5, 8.03, 9.03, 12.03])

    def testShiftMovesEveryLevel(self):
        song, rows, lost = correct(small_song(self.starts), [{"start": 8.0, "by": -0.06}])
        self.assertEqual((lost, find_faults(song)), ([], []))
        self.assertEqual(press_starts(song), [[1.0, 3.0, 7.5, 7.94, 8.94, 11.94]] * 3)
        self.assertEqual([len(row["presses"]["hard"]) for row in rows], [3, 3])

    def testShiftIntoNeighbourIsRefused(self):
        placed, checks = small_song(self.starts), [{"start": 8.0, "by": -0.48}]
        song, _, lost = correct(placed, checks)
        self.assertEqual((song, lost), (placed, checks))

    def testShiftStaysInsideSong(self):
        for start, by in ((0.0, -1.1), (8.0, 4.1)):
            self.assertEqual(len(correct(small_song(self.starts), [{"start": start, "by": by}])[2]), 1)

    def testNeighbourPhraseMakesRoom(self):
        checks = [{"start": 0.0, "by": 0.6}, {"start": 8.0, "by": 0.5}]
        song, _, lost = correct(small_song(self.starts), checks)
        self.assertEqual((lost, press_starts(song)[0][2:4]), ([], [8.1, 8.5]))

    def testHoldShortensForShift(self):
        song, _, lost = correct(small_song([1.0, 5.0, 8.0], held={5.0: 2.88}), [{"start": 8.0, "by": -0.3}])
        self.assertEqual((lost, find_faults(song)), ([], []))
        self.assertEqual(song["charts"][1]["presses"][1]["end"], 7.58)

    def testCrossedNotesAreRenumbered(self):
        placed = small_song(self.starts)
        placed["notes"].insert(3, placed["notes"][2] | {"start": 7.98, "end": 8.1, "source": "drums", "lead": False})
        for one in placed["charts"]:
            for press in one["presses"][3:]:
                press["note"] += 1
        song, _, lost = correct(placed, [{"start": 8.0, "by": -0.09}])
        self.assertEqual((lost, find_faults(song)), ([], []))
        self.assertEqual([note["source"] for note in song["notes"][3:5]], ["other", "drums"])

    def testGonePressLeavesEveryLevel(self):
        placed, check = small_song(self.starts), {"start": 8.0, "by": 0.0}
        toggle_press(placed, 1, check, 4)
        song, rows, _ = correct(placed, [check])
        self.assertEqual(press_starts(song), [[1.0, 3.0, 7.5, 8.0, 12.0]] * 3)
        self.assertEqual((song["notes"], find_faults(song)), (placed["notes"], []))
        self.assertEqual([press["off"] for press in rows[1]["presses"]["easy"]], [False, True, False])
        toggle_press(placed, 1, check, 4)
        self.assertEqual(correct(placed, [check])[0], placed)

    def testForeignPressIsRefused(self):
        for note in (0, 99, "4"):
            with self.assertRaises(ValueError):
                toggle_press(small_song(self.starts), 1, {"start": 8.0, "by": 0.0}, note)

    def testSilentPhraseGivesOneBack(self):
        placed, check = small_song(self.starts), {"start": 8.0, "by": 0.0, "silent": True}
        self.assertEqual(press_starts(correct(placed, [check])[0])[0], [1.0, 3.0, 7.5])
        toggle_press(placed, 1, check, 4)
        self.assertEqual(press_starts(correct(placed, [check])[0])[0], [1.0, 3.0, 7.5, 9.0])

    def testLostRecordsAreReported(self):
        checks = [{"start": 5.0, "by": 0.03}, {"start": 8.0, "by": 0.0, "gone": [{"at": 9.03, "source": "other"}, {"at": 10.0, "source": "other"}]}]
        song, _, lost = correct(small_song(self.starts), checks)
        self.assertEqual((lost, press_starts(song)[0]), (checks, [1.0, 3.0, 7.5, 8.0, 12.0]))

    def testOnlyUnclearPhrasesAreAsked(self):
        starts = [float(at) for at in np.arange(0.5, 160)]
        song = small_song(starts, bars=[*np.arange(0, 160.0, 2)], length=160.0)
        self.assertEqual(doubtful_phrases(song), [])
        for note in song["notes"][8:16]:
            note["trust"] = 0.5
        self.assertEqual(doubtful_phrases(song), [1])
        self.assertEqual(len(doubtful_phrases(small_song(starts, bars=[*np.arange(0, 160.0, 2)], length=160.0, trust=0.3))), MOST)


class ScreenTest(unittest.TestCase):
    def setUp(self):
        self.place = tempfile.TemporaryDirectory()
        self.addCleanup(self.place.cleanup)
        self.desk = Desk(Path(self.place.name))
        self.addCleanup(self.desk.close)

    def keep(self, song, wordless=True):
        folder = self.desk.songs / "x"
        (folder / "work").mkdir(parents=True)
        (folder / "song.json").write_text(json.dumps({"title": "x", "artist": ""} | ({"wordless": True} if wordless else {"language": "tr"})), encoding="utf-8")
        (folder / "audio.ogg").write_bytes(b"")
        write_map(folder / "map.json", song)
        return folder

    def testRefusedShiftWritesNothing(self):
        folder = self.keep(small_song(ReviewTest.starts))
        self.desk.check_notes("x", 1, -0.03)
        before = (folder / "map.json").read_bytes(), (folder / "checks.json").read_bytes()
        with self.assertRaisesRegex(ValueError, "daha fazla kaymıyor"):
            self.desk.check_notes("x", 1, -0.45)
        self.assertEqual(((folder / "map.json").read_bytes(), (folder / "checks.json").read_bytes()), before)

    def testShiftsAddUpOnPlacedMap(self):
        folder, first = self.keep(small_song(ReviewTest.starts)), small_song(ReviewTest.starts)
        for by in (-0.03, -0.03, 0.03, 0.03):
            self.desk.check_notes("x", 1, by)
        self.assertEqual(json.loads((folder / "map.json").read_text(encoding="utf-8")), first)

    def testSeenPhraseIsNotAskedAgain(self):
        starts = [float(at) for at in np.arange(0.5, 16)]
        self.keep(small_song(starts, trust=0.4))
        self.assertEqual(self.desk.show("x")["doubts"], [0, 1])
        self.desk.check_notes("x", 0)
        self.assertEqual(self.desk.show("x")["doubts"], [1])

    def testCorrectionsSurviveRemap(self):
        folder = self.desk.songs / "x"
        folder.mkdir()
        make_folder(folder, played([60, 64, 67, 72, 71, 67, 64, 62] * 6, PACE))
        map_song(folder)
        self.desk.check_notes("x", 1, -0.03)
        note = self.desk.show("x")["rows"][0]["presses"]["easy"][0]["note"]
        self.desk.check_notes("x", 0, note=note)
        made = json.loads((folder / "map.json").read_text(encoding="utf-8"))
        song, faults, _ = map_song(folder)
        self.assertEqual((song, faults), (made, []))
        self.assertNotEqual(song, json.loads((folder / "work/placed.json").read_text(encoding="utf-8")))

    def testRemapKeepsUnfitRecords(self):
        folder = self.keep(small_song(ReviewTest.starts))
        write_checks(folder, [{"start": 5.0, "by": 0.03}])
        write_map(folder / "work/placed.json", small_song(ReviewTest.starts))
        self.desk.check_notes("x", 1, 0.03)
        self.assertEqual([check["start"] for check in read_checks(folder)], [5.0, 8.0])

    def testEmptyLyricsMeanNotes(self):
        (self.desk.uploads / "Ezgi.wav").write_bytes(b"")
        steps, folder = [], self.desk.songs / "ezgi"
        with mock.patch("prova_voice.song_folder.read_tags", lambda path: ("", "")), mock.patch("prova_voice.screen.prepare"), mock.patch("prova_voice.screen.map_song", lambda folder: steps.append(self.desk.work["step"])):
            self.desk.start("  \n", None, "Ezgi", "")
            for _ in range(200):
                if not self.desk.work["running"]:
                    break
                time.sleep(0.01)
        self.assertEqual((self.desk.work["name"], self.desk.work["error"], steps), ("ezgi", "", ["notalar çıkarılıyor"]))
        self.assertTrue(json.loads((folder / "song.json").read_text(encoding="utf-8"))["wordless"])

    def testNotesRouteIsGuarded(self):
        self.keep(small_song(ReviewTest.starts))
        server = Server(("127.0.0.1", 0), make_handler(self.desk))
        threading.Thread(target=server.serve_forever, daemon=True).start()
        self.addCleanup(server.server_close)
        self.addCleanup(server.shutdown)
        home = f"127.0.0.1:{server.server_port}"

        def ask(method, path, data=None, **headers):
            line = http.client.HTTPConnection("127.0.0.1", server.server_port, timeout=5)
            line.request(method, path, json.dumps(data) if data is not None else None, {"Host": home} | {name.replace("_", "-"): value for name, value in headers.items()})
            answer = line.getresponse()
            body = json.loads(answer.read())
            line.close()
            return answer.status, body

        ours = {"X_Prova": "1", "Origin": f"http://{home}"}
        self.assertEqual([song["name"] for song in ask("GET", "/songs")[1]], ["x"])
        self.assertEqual(len(ask("GET", "/songs/x")[1]["rows"]), 2)
        self.assertEqual(ask("POST", "/songs/x/notes", {"phrase": 1, "by": 0.03})[0], 403)
        self.assertEqual(ask("POST", "/songs/x/notes", {"phrase": 1}, X_Prova="1", Origin="http://evil.test")[0], 403)
        self.assertEqual(ask("POST", "/songs/..%2Fx/notes", {"phrase": 1}, **ours)[0], 404)
        for data in ({"phrase": 9}, {"phrase": 1, "by": 5}, {"phrase": 1, "by": float("nan")}, {"phrase": 1, "note": 0}):
            self.assertEqual(ask("POST", "/songs/x/notes", data, **ours)[0], 400)
        code, body = ask("POST", "/songs/x/notes", {"phrase": 1, "by": 0.03}, **ours)
        self.assertEqual((code, press_starts(body["song"])[0][3]), (200, 8.03))

    def testSungSongHasNoNotes(self):
        self.keep({"lines": []}, wordless=False)
        with self.assertRaisesRegex(ValueError, "sözlerle"):
            self.desk.check_notes("x", 0)


if __name__ == "__main__":
    unittest.main()
