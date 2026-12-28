import json
import sys
import tempfile
import unittest
from pathlib import Path

import numpy as np
import soundfile

sys.path.insert(0, str(Path(__file__).resolve().parent.parent))
from prova_voice.mapper import map_song
from prova_voice.notes import chart, find_song, hearing
from prova_voice.song_folder import WORDLESS_STEMS
from prova_voice.song_map import find_faults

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
    """Basışların sıklığı, aynı tuşun en kısa arası, art arda aynı tuş ve melodinin yönüne uyma payı."""
    presses = one["presses"]
    starts = np.array([press["start"] for press in presses])
    lanes = np.array([press["lane"] for press in presses])
    gaps, moves = np.diff(starts), np.diff(lanes)
    pitches = np.array([notes[press["note"]]["pitch"] for press in presses])
    same_source = np.array([notes[a["note"]]["source"] == notes[b["note"]]["source"] for a, b in zip(presses, presses[1:])], bool)
    climbs = np.diff(pitches)
    told = (np.abs(climbs) >= 1) & (gaps < 1.5) & same_source
    run = longest = 1
    for move in moves:
        run = run + 1 if move == 0 else 1
        longest = max(longest, run)
    return {
        "presses": len(presses), "shortest": float(gaps.min(initial=9)), "sameKey": float(gaps[moves == 0].min(initial=9)),
        "busiest": max((int(((starts >= at) & (starts < at + 1)).sum()) for at in starts), default=0), "run": longest,
        "follows": float((np.sign(climbs) == np.sign(moves))[told].mean()) if told.any() else 1.0,
        "against": float((np.sign(climbs) == -np.sign(moves))[told].mean()) if told.any() else 0.0,
        "share": [round(float((lanes == lane).mean()), 2) for lane in range(len(one["keys"]))] if len(presses) else [],
    }


class ChartTest(unittest.TestCase):
    def setUp(self):
        self.beats = list(np.arange(0, 120, PACE))
        self.charts = [(notes, level, chart.make_chart(notes, self.beats, level)) for notes in map(tune, range(12)) for level in chart.LEVELS]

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


class SongTest(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.tune = [60, 64, 67, 72, 71, 67, 64, 62] * 4
        cls.song = find_song({"other": played(cls.tune, PACE)}, "x")

    def testNotesAreHeard(self):
        front = [note for note in self.song["notes"] if note["lead"] and note["melody"]]
        self.assertEqual([note["pitch"] for note in front], self.tune)
        self.assertLess(max(abs(note["start"] - PACE * place) for place, note in enumerate(front, 1)), 0.02)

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


if __name__ == "__main__":
    unittest.main()
