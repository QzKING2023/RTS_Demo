"""仅在 budget-selftest 中使用临时目录、模拟时钟和虚拟对局证据。"""
import json
import os
from pathlib import Path
import sys
from unittest.mock import patch

import ai_checks
import atlas_checks as atlas
import atlas_standard_series as series
import spec_budget as budget


VERSIONS = dict(rules="c"*40, maps="d"*40, baseline="e"*40, tested="a"*40)
JOB = dict(ticket="capture", kind=atlas.SERIES, example="核对八局", args=[], attempts=1,
           minutes=75, versions=VERSIONS)


def sample(run):
    game = run["game"]
    anchors = series.ANCHORS[game["map"]]
    frame = dict(game, **VERSIONS, segment=run["segment"], token=run["token"],
                 ruleset="atlas-phase2-rules-v1.0", teacher="atlas-phase2-baseline-teacher-v1.0",
                 mapVersion=series.MAPS[game["map"]], opening="Encounters", tickRate=30,
                 tick=3600, finished=True, winner=0, stop="finished", seats=[])
    for n, original in anchors.items():
        anchor = anchors[n ^ 4] if game["position"] == "swapped" else original
        lost = 3600 if n == 4 else 2700 if n == 5 else 0
        end = lost or 3600
        core = n + 1
        row = dict(seat=n, team=n // 4, original=original, anchor=anchor, spawn=anchor, reference=original,
                   profile="Standard", faction="Atlas", startingMass=210, startingEnergy=720,
                   core=core, coreForm="Ordinary", live=int(not lost),
                   lost=lost, eliminated=lost, lastCore=core if lost else 0, lostCore=core if lost else 0,
                   hp=0 if lost else 100, damageDealt=100, completed=[], advance=[], hits=[],
                   decisions=[dict(tick=0, actor=core, order=50+n, action="ConstructionOrdered")],
                   tasks=[dict(tick=30, actor=core+10, task="Scout", action="ObjectiveAssigned", goal=anchor)],
                   economy=[dict(tick=at, active=4//len(anchors), mined=60, spent=10, rate=15, coreRate=5)
                            for at in (120, end)])
        if n in (0, 4):
            for k in (0, 1):
                row["completed"].append(dict(tick=2100, delivered=1500+k*600, sim=100+n+k,
                                             unit=111+k, kind="Production", producer=core+10,
                                             order=100+n+k, weapon="Direct"))
        if n == 0:
            row["advance"].append(dict(sim=100, unit=111, role="DirectFrontline", depart=1600, tick=2800,
                                       home=anchor, away=anchors[4] if anchor == original else original))
            row["hits"].append(dict(source=100, shot=70, enemy=4, target=5, kind="Projectile",
                                    damage=100, tick=3600))
            row["coreForm"] = "Radar"
            row["completed"].extend([dict(tick=900, order=70, producer=11, kind="FactoryUpgrade", tier="T2"),
                                     dict(tick=1200, order=71, producer=1, kind="CoreSpecialization", form="Radar")])
        frame["seats"].append(row)
    return frame


class SeriesCases:
    def series_git(self, *args):
        if args[0] == "rev-parse":
            key = args[1]
            if key.endswith("^{commit}"):
                return key[:40]
            if key.endswith(":Assets/RtsDemo/Map"):
                return VERSIONS["maps"]
            if key.endswith(":Assets/RtsDemo/AI"):
                return VERSIONS["baseline"]
        if args[0] in ("cat-file", "diff"):
            return ""
        return self.git(*args)

    def series_run(self):
        return self.run_job("capture", [], atlas.SERIES)

    def series_start(self):
        self.replace(budget, "git", self.series_git)
        self.begin_atlas(JOB)
        self.lock = self.folder.parent / "validation.busy"
        self.launch.side_effect = self.series_process
        self.series_seconds = 550

    def series_process(self, cmd, deadline, closed, cwd, env, *, confirm_exit):
        self.assertTrue(confirm_exit)
        self.assertEqual(cmd[4:], ["scripts/ai_checks.py", atlas.SERIES])
        self.assertTrue(self.lock.exists())
        self.assertNotIn("RTS_ATLAS_SERIES_OUT", env)
        with patch.dict(os.environ, env), patch.object(sys, "argv", [str(cwd / cmd[4]), *cmd[5:]]):
            run = budget.require_run(atlas.SERIES)
        self.assertEqual(run["attempt"], 1)
        self.assertEqual(run["segment"], self.launch.call_count)
        with self.assertRaises(FileExistsError):
            self.series_run()
        folder = atlas.output_folder(cwd, run)
        records = folder / "records"
        records.mkdir(parents=True)
        atlas.configure(env, run, records)
        self.assertEqual(env["RTS_ATLAS_SERIES_OUT"], str(records))
        claim = json.loads((folder / "series.json").read_bytes())
        self.assertEqual(claim["until"], int((deadline - 45)*1000))
        self.assertEqual(claim["tested"], self.head)
        self.assertEqual(claim["token"], run["token"])
        (records / "final.json").write_text(json.dumps(sample(run)))
        (folder / "run.json").write_text(json.dumps(
            dict(profile=atlas.SERIES, commit=self.head, passed=False, game=run["game"], changes="")))
        self.now += self.series_seconds
        return 0

    def test_series_exactly_eight_shared_budget_and_release(self):
        self.series_start()
        for index in range(8):
            with patch.dict(os.environ, RTS_ATLAS_SERIES_OUT="other"):
                self.assertEqual(self.series_run(), 0)
            self.assertFalse(self.lock.exists())
            self.now += 30
        runs = budget.load(self.folder)["runs"]
        self.assertEqual([(r["game"]["map"], r["game"]["seed"], r["game"]["position"]) for r in runs],
                         [(m, seed, pos) for m in ("IsisCaldera2v2", "CanisFjord1v1")
                          for seed in (17, 73) for pos in ("original", "swapped")])
        self.assertEqual([r["deadline"]-r["start"] for r in runs], [900]*7 + [650])
        with self.assertRaises(ValueError):
            self.series_run()
        self.assertEqual(self.launch.call_count, 8)

    def test_series_refuses_foreign_scope_and_old_versions(self):
        self.replace(budget, "git", self.series_git)
        for change in (dict(attempts=2), dict(args=["--seed", "73"]), dict(minutes=76),
                       dict(games=series.GAMES[::-1]), dict(versions=dict(VERSIONS, tested="c"*40)),
                       dict(versions=dict(VERSIONS, maps="e"*40)), dict(versions=dict(VERSIONS, baseline="d"*40)),
                       dict(versions=dict(VERSIONS, rules=series.START)), dict(versions=dict(VERSIONS, tested="abc"))):
            self.scope["jobs"] = [dict(JOB, **change)]
            with self.assertRaises(ValueError):
                self.start()
        with self.assertRaises(ValueError):
            budget.reserve(dict(start=self.now, frozen=self.now, limits={}, runs=[]), atlas.SERIES, self.now)
        with self.assertRaises(ValueError):
            budget.command("focus", ["--test", atlas.TESTS[atlas.SERIES]])
        with self.assertRaises(ValueError):
            budget.command(atlas.SERIES, ["--editor", "elsewhere"])
        with patch.dict(os.environ, RTS_ATLAS_SERIES_OUT="other"):
            self.assertNotIn("RTS_ATLAS_SERIES_OUT", ai_checks.environment("focus", "EditMode", self.root))
        self.launch.assert_not_called()

    def test_series_stops_after_timeout(self):
        self.series_start()
        self.series_seconds = 900
        with self.assertRaises(TimeoutError):
            self.series_run()
        with self.assertRaises(ValueError):
            self.series_run()
        self.assertFalse(self.lock.exists())
        self.assertEqual(self.launch.call_count, 1)

    def test_series_exhausted_allowance_and_prior_missing(self):
        self.series_start()
        self.series_seconds = 895
        for _ in range(5):
            self.assertEqual(self.series_run(), 0)
        with self.assertRaises(ValueError):
            self.series_run()
        runs = budget.load(self.folder)["runs"]
        (Path(runs[0]["records"]) / "final.json").unlink()
        with self.assertRaises(FileNotFoundError):
            atlas.next_game(JOB, runs[:1])
        self.assertEqual(self.launch.call_count, 5)

    def test_series_rejects_interruption_and_invalid_evidence_before_next(self):
        self.series_start()
        def invalid(*args, **kwargs):
            self.series_process(*args, **kwargs)
            run = budget.load(self.folder)["runs"][-1]
            path = atlas.output_folder(budget.ROOT, run) / "records/final.json"
            frame = sample(run)
            frame["seats"][0]["hits"] = []
            path.write_text(json.dumps(frame))
            return 0
        self.launch.side_effect = invalid
        with self.assertRaises(ValueError):
            self.series_run()
        self.assertTrue(budget.load(self.folder)["runs"][0]["interrupted"])
        with self.assertRaises(ValueError):
            self.series_run()
        self.assertFalse(self.lock.exists())
        self.assertEqual(self.launch.call_count, 1)

    def test_series_rejects_truncation_positions_and_behavior(self):
        run = dict(kind=atlas.SERIES, segment=2, token="sample", versions=VERSIONS,
                   revision=self.head, game=series.GAMES[1])
        path = self.root / "final.json"
        with self.assertRaises(FileNotFoundError):
            atlas.evidence(run, self.root)
        for change in (dict(tick=90001), dict(tick=90000, finished=False, winner=-1, stop="tick_limit"),
                       dict(finished=False, winner=-1, stop="time_limit"), dict(stop="time_limit"),
                       dict(seed=73), dict(map=series.FJORD), dict(position="original"), dict(tickRate=60),
                       dict(rules=atlas.RULES), dict(baseline="f"*40), dict(token="another"), dict(winner=1)):
            path.write_text(json.dumps(dict(sample(run), **change)))
            with self.assertRaises(ValueError):
                atlas.evidence(run, self.root)
        for change in (
            lambda s: s.pop(),
            lambda s: s[0].update(anchor=s[0]["original"]),
            lambda s: s[0].update(spawn=s[0]["reference"]),
            lambda s: s[0].update(profile="Seeded"),
            lambda s: s[2].update(live=1),
            lambda s: s[2].update(lostCore=8),
            lambda s: s[2].update(eliminated=3500),
            lambda s: s[3].update(decisions=[]),
            lambda s: s[3]["tasks"][0].update(actor=0),
            lambda s: s[3].update(economy=[]),
            lambda s: s[0].update(coreForm="Ordinary"),
            lambda s: s[0]["completed"].pop(2),
            lambda s: s[0]["completed"][1].update(unit=111),
            lambda s: s[0]["completed"][1].update(delivered=1600),
            lambda s: s[0]["hits"][0].update(source=0),
            lambda s: s[0]["hits"][0].update(target=2),
            lambda s: s[0]["advance"][0].update(away=s[0]["spawn"]),
            lambda s: [e.update(active=0) for e in s[1]["economy"]],
            lambda s: [e.update(rate=5) for r in s[:2] for e in r["economy"]],
            lambda s: [r.update(damageDealt=0) for r in s[2:]],
        ):
            frame = sample(run)
            change(frame["seats"])
            path.write_text(json.dumps(frame))
            with self.subTest(line=change.__code__.co_firstlineno), self.assertRaises(ValueError):
                atlas.evidence(run, self.root)
