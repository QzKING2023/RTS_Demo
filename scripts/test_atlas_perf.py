"""沿用计时自测的临时共用目录、模拟时钟和进程替身。"""
from contextlib import redirect_stdout
import io
import json
import os
import subprocess
import sys
from unittest.mock import patch

import ai_checks
import atlas_checks as atlas
import atlas_perf as perf
import spec_budget as budget
from test_atlas_standard_series import sample as finish_sample


JOB = dict(kind=perf.BASELINE, ticket="capture", example="比较仿真与采集耗时",
           minutes=45, attempts=1, args=[])


def sample(game, mode):
    digest = ("," + "A" * 16) * 11
    segments = [dict(tick=tick, digest=str(tick) + digest, combatHash="B" * 16,
                     firstHit=0, firstLoss=0, units=4, orders=2, projectiles=0,
                     doctrineEvents=1, launches=0, hits=0, beamHits=0, losses=0)
                for tick in range(1800, 18001, 1800)]
    return dict(mode=mode, phase=game["phase"], revision=game["revision"],
                referenceRevision=game["referenceRevision"] or (None if mode == "full" else ""),
                map="IsisCaldera2v2", position="original", seed=17, ticks=18000,
                opening="Encounters", tickRate=30, firstInProcess=mode == "full",
                ruleset="atlas-phase2-rules-v1.0", mapVersion="isis-caldera-phase2-v1.0",
                teacher="atlas-phase2-baseline-teacher-v1.0", categories=perf.CATEGORIES,
                initialDigest="0" + digest, segments=segments)


class PerfCases:
    def perf_parent(self, kind):
        parent = perf.PARENTS[kind]
        self.folder = self.folder.with_name(parent)
        self.authority = self.authority.with_name(parent)
        self.authority.mkdir()
        self.path = self.authority / "scope.json"
        self.scope.update(parent=parent, base=self.head)

    def perf_process(self, cmd, deadline, closed, cwd, env, *, confirm_exit):
        kind = cmd[5]
        self.assertTrue(confirm_exit)
        self.assertNotIn("RTS_ATLAS_PERF_OUT", env)
        test = perf.DECISION_TEST if kind in perf.DECISIONS else perf.TEST
        self.assertEqual(ai_checks.stages(kind), [(kind, "EditMode", (test,))])
        with (patch.dict(os.environ, env, clear=True), patch.object(sys, "argv", [str(cwd / cmd[4]), kind]),
              patch.object(ai_checks, "ROOT", cwd), patch.object(ai_checks, "git", self.git),
              patch.object(subprocess, "run", side_effect=self.perf_unity) as unity):
            ai_checks.main()
            unity.assert_called_once()
        self.now += self.duration
        return self.result

    def perf_unity(self, cmd, *, env, **options):
        run = budget.load(self.folder)["runs"][-1]
        kind, deadline = run["kind"], run["deadline"]
        test = perf.DECISION_TEST if kind in perf.DECISIONS else perf.TEST
        self.assertEqual(cmd[cmd.index("--filter") + 1], ai_checks.select([test]))
        self.assertEqual(cmd[cmd.index("--mode") + 1], "EditMode")
        self.assertEqual(deadline - run["start"], 3600 if kind == perf.FINISH else 2700)
        folder = atlas.output_folder(options["cwd"], run)
        self.assertEqual(folder, self.folder / "evidence/attempt")
        records = folder / "records"
        self.assertEqual(list(records.iterdir()), [])
        if kind in perf.DECISIONS:
            self.decision_records(run, records, env)
        else:
            self.perf_records(run, records, env)
        (folder / (kind + ".xml")).write_text(
            '<test-run result="Passed" total="1" passed="1" duration="1">'
            '<test-suite><properties><property name="platform" value="EditMode"/></properties>'
            f'<test-case fullname="RtsDemo.Tests.{test}" result="Passed"/>'
            '</test-suite></test-run>')
        return subprocess.CompletedProcess(cmd, 0)

    def perf_records(self, run, records, env):
        kind, deadline = run["kind"], run["deadline"]
        self.assertEqual(env["RTS_ATLAS_PERF_UNTIL"], str(int(deadline - 45)))
        self.assertEqual(env["RTS_ATLAS_PERF_OUT"], str(records))
        self.assertEqual(env["RTS_ATLAS_PERF_REVISION"], self.head)
        self.assertEqual(env["RTS_ATLAS_PERF_CHECK"], "1")
        reference = self.folder.parent / perf.PARENTS[perf.BASELINE] / "evidence/attempt/records"
        self.assertEqual(env["RTS_ATLAS_PERF_REFERENCE"], "" if kind == perf.BASELINE else str(reference))
        modes = ["full", "light", "minimal", "probe"]
        for mode in modes:
            (records / (mode + ".json")).write_text(json.dumps(sample(run["game"], mode)))
        verified = dict(modes=modes, phase=env["RTS_ATLAS_PERF_PHASE"], revision=self.head, ticks=18000)
        (records / "verified.json").write_text(json.dumps(verified))

    def decision_records(self, run, records, env):
        kind, game = run["kind"], run["game"]
        until = int(run["deadline"] - 45)
        prefix = "RTS_ATLAS_DECISION_"
        self.assertEqual({k[len(prefix):]: v for k, v in env.items() if k.startswith(prefix)},
                         dict(CHECK="1", OUT=str(records), PHASE=kind.split("-")[-1], UNTIL=str(until),
                              REVISION=self.head, REFERENCE=game["reference"],
                              REFERENCE_REVISION=game["referenceRevision"]))
        if kind == perf.FINISH:
            match = dict(game=dict(atlas.standard.GAMES[0], seconds=3600), segment=1, token=self.head)
            frame = dict(finish_sample(match), until=until*1000, tested=self.head, rules=self.head,
                         baseline=self.head, maps=self.head)
            (records / "final.json").write_text(json.dumps(frame))
            (records / "progress.log").write_text("3600")
            timings = [dict(tick=t, wallMs=100, units=10) for t in (1800, 3600)]
            (records / "timings.json").write_text(json.dumps(dict(revision=self.head, segments=timings)))
            return
        loop, apply = (100, 5) if kind == perf.DECISION else self.optimized_times
        full = dict(sample(game, "full"), stepLoopMs=loop)
        probe = sample(game, "probe")
        for segment in probe["segments"]:
            segment.update(inclusiveModules=[dict(module="Apply", ms=apply)],
                           breakdown=[dict(seat=5, module="Apply", calls=7, ms=1, candidates=0,
                                           rejected=0, reason="Total", scope="shared"),
                                      dict(seat=5, module="Site", calls=2, ms=0.5, candidates=4,
                                           rejected=0, reason="Total", scope="shared"),
                                      dict(seat=5, module="Site", calls=0, ms=0, candidates=0,
                                           rejected=1, reason="Blocked", scope="shared")])
        verified = dict(modes=["full", "probe"], phase=game["phase"], revision=self.head, ticks=18000)
        for name, data in (("full", full), ("probe", probe), ("verified", verified)):
            (records / (name + ".json")).write_text(json.dumps(data))

    def decision_chain(self, optimized_times=(90, 4)):
        self.optimized_times = optimized_times
        self.setup_demo_urp()
        self.launch.side_effect = self.perf_process
        for kind, revision in ((perf.BASELINE, self.head), (perf.OPTIMIZED, perf.ORIGINAL),
                               (perf.DECISION, "c"*40), (perf.RECHECK, "d"*40)):
            reference, self.head = self.head, revision
            self.perf_parent(kind)
            job = dict(JOB, kind=kind, ticket="compare")
            if kind != perf.BASELINE:
                job.update(reference=reference)
            self.scope["jobs"] = [job]
            self.call("perf", "--dry-run")
            self.start()
            self.call("freeze")
            self.candidate("compare", 1, [])
            self.assertEqual(self.run_job("compare", [], kind), 0)
            self.call("close")
        self.perf_parent(perf.FINISH)
        self.scope["jobs"] = [dict(JOB, ticket="compare", kind=perf.FINISH, minutes=60)]

    def test_decision_finish_requires_loop_gain(self):
        self.decision_chain((100, 4))
        with self.assertRaisesRegex(ValueError, "均须下降"):
            self.call("perf", "--dry-run")
        self.assertFalse(self.folder.exists())

    def test_decision_finish_requires_apply_gain(self):
        self.decision_chain((90, 5))
        with self.assertRaisesRegex(ValueError, "均须下降"):
            self.start()
        self.assertFalse(self.folder.exists())

    def test_decision_rejects_other_entries_and_tampering(self):
        with self.assertRaises(ValueError):
            budget.policy.focus_names(["--test", perf.DECISION_TEST])
        with self.assertRaises(ValueError):
            budget.plan([perf.DECISION + "=45"], "旧表")
        self.decision_chain()
        job, = self.scope["jobs"]
        for change in (dict(kind=perf.OPTIMIZED), dict(ticket="capture"), dict(minutes=45), dict(minutes=61),
                       dict(attempts=2), dict(args=["--extra"]), dict(reference="c"*40)):
            self.scope["jobs"] = [dict(job, **change)]
            with self.subTest(change=change), self.assertRaises(ValueError):
                self.start()
        self.scope["jobs"] = [job]
        original = self.folder.with_name(perf.PARENTS[perf.DECISION]) / "evidence/attempt/records/probe.json"
        probe = json.loads(original.read_bytes())
        probe["segments"][0]["breakdown"][0]["seat"] = 4
        original.write_text(json.dumps(probe))
        with self.assertRaises(ValueError):
            self.start()
        self.assertFalse(self.folder.exists())

    def test_decision_finish_one_version_and_one_attempt(self):
        self.decision_chain()
        with patch.object(self, "head", "f"*40), self.assertRaises(ValueError):
            self.call("perf", "--dry-run")
        self.call("perf", "--dry-run")
        self.start()
        self.call("freeze")
        self.candidate("compare", 1, [])
        self.assertEqual(self.run_job("compare", [], perf.FINISH), 0)
        self.candidate("compare", 2, [])
        with self.assertRaises(ValueError):
            self.run_job("compare", [], perf.FINISH)
        run, = budget.load(self.folder)["runs"]
        records = atlas.output_folder(budget.ROOT, run) / "records"
        path = records / "final.json"
        frame = json.loads(path.read_bytes())
        for change in (dict(tested="a"*40), dict(finished=False, winner=-1, stop="time_limit"),
                       dict(finished=False, winner=-1, stop="tick_limit", tick=90000)):
            path.write_text(json.dumps(dict(frame, **change)))
            with self.assertRaises(ValueError):
                atlas.evidence(run, records)

    def reject_finish_timing(self, change, reason):
        self.decision_chain()
        self.start()
        self.call("freeze")
        self.candidate("compare", 1, [])
        folder = self.folder / "evidence/attempt"
        path = folder / "records/timings.json"

        def invalid_timing(*args, **kwargs):
            result = self.perf_process(*args, **kwargs)
            timings = json.loads(path.read_bytes())
            timings["segments"][0].update(change)
            path.write_text(json.dumps(timings))
            return result

        self.launch.side_effect = invalid_timing
        with self.assertRaisesRegex(ValueError, reason):
            self.run_job("compare", [], perf.FINISH)
        run, = budget.load(self.folder)["runs"]
        self.assertTrue(run["interrupted"])
        self.assertNotIn("final", run)
        self.assertIs(json.loads((folder / "run.json").read_bytes())["passed"], False)
        self.assertFalse((folder / "run.pending").exists())

    def test_decision_rejects_extra_nan_before_publish(self):
        self.reject_finish_timing(dict(extra=float("nan")), "终局分段只接受")

    def test_decision_rejects_infinite_wall_time_before_publish(self):
        self.reject_finish_timing(dict(wallMs=float("inf")), "非负有限数")

    def test_report_rejects_nonfinite_before_replace(self):
        atlas.write_report(self.root, dict(passed=False))
        with self.assertRaises(ValueError):
            atlas.write_report(self.root, dict(passed=True, seconds=float("nan")))
        self.assertIs(json.loads((self.root / "run.json").read_bytes())["passed"], False)
        self.assertFalse((self.root / "run.pending").exists())

    def test_decision_timeout_consumes_attempt(self):
        self.decision_chain()
        self.start()
        self.call("freeze")
        self.candidate("compare", 1, [])
        self.duration = 3600
        with self.assertRaises(TimeoutError):
            self.run_job("compare", [], perf.FINISH)
        run, = budget.load(self.folder)["runs"]
        self.assertTrue(run["interrupted"])
        self.candidate("compare", 2, [])
        with self.assertRaises(ValueError):
            self.run_job("compare", [], perf.FINISH)

    def test_perf_preview_is_read_only(self):
        self.perf_parent(perf.BASELINE)
        output = io.StringIO()
        argv = ["spec_budget.py", self.folder.name, "perf", "--dry-run"]
        with patch.object(sys, "argv", argv), redirect_stdout(output):
            self.assertEqual(budget.main(), 0)
        plan = json.loads(output.getvalue())
        self.assertEqual(plan["game"]["revision"], self.head)
        self.assertEqual(plan["game"]["records"], str(self.folder / "evidence/attempt/records"))
        self.assertEqual(plan["minutes"], 45)
        self.assertFalse(self.folder.parent.exists())
        self.launch.assert_not_called()
        self.scope["jobs"] = [JOB]
        self.start()
        output = io.StringIO()
        with redirect_stdout(output):
            budget.preview_perf(self.folder)
        self.assertEqual(json.loads(output.getvalue())["ticket"], "capture")
        self.now += 185 * 60
        with self.assertRaises(ValueError):
            budget.preview_perf(self.folder)
        self.path.unlink()
        with self.assertRaises(ValueError):
            budget.preview_perf(self.folder)

    def test_perf_unsigned_preview_needs_descendant(self):
        self.perf_parent(perf.BASELINE)
        self.scope["jobs"] = [JOB]
        self.start()
        target = self.folder.with_name(perf.PARENTS[perf.OPTIMIZED])
        with self.assertRaisesRegex(ValueError, "未定稿"):
            budget.preview_perf(target)
        self.call("freeze")
        with self.assertRaisesRegex(ValueError, "后续版本"):
            budget.preview_perf(target)
        self.head = "c"*40
        def unrelated(*args):
            if args[0] == "merge-base":
                raise subprocess.CalledProcessError(1, args)
            return self.git(*args)
        with patch.object(budget, "git", unrelated), self.assertRaises(subprocess.CalledProcessError):
            budget.preview_perf(target)
        self.assertFalse(target.exists())

    def test_perf_scope_and_focus(self):
        self.scope["jobs"] = [JOB]
        with self.assertRaises(ValueError):
            self.start()
        self.perf_parent(perf.BASELINE)
        for change in [dict(attempts=2), dict(minutes=46), dict(args=["--play"]),
                       dict(kind=perf.OPTIMIZED, reference="e"*40), dict(kind="quick"), dict(seed=73)]:
            self.scope["jobs"] = [dict(JOB, **change)]
            with self.subTest(change=change), self.assertRaises(ValueError):
                self.start()
        self.scope["jobs"] = [JOB, dict(JOB, ticket="again", example="换票")]
        with self.assertRaises(ValueError):
            self.start()
        for name in ("AtlasSimPerfTests.Compare", "AtlasSimPerfTests.Compare()"):
            with self.assertRaises(ValueError):
                budget.command("focus", ["--test", name])
        with self.assertRaises(ValueError):
            budget.plan(["atlas-perf-baseline=45"], "旧表")

    def test_perf_only_one_passing_case(self):
        report = self.root / "result.xml"
        _, mode, names = ai_checks.stages(perf.BASELINE)[0]
        case = '<test-case fullname="RtsDemo.Tests.AtlasSimPerfTests.Compare" result="Passed"/>'
        for cases in ([case], [case, case], [case.replace("Compare", "Other")],
                      [case.replace("Passed", "Skipped")]):
            report.write_text(
                f'<test-run result="Passed" total="{len(cases)}" passed="{len(cases)}" duration="1">'
                '<test-suite><properties><property name="platform" value="EditMode"/></properties>'
                + "".join(cases) + '</test-suite></test-run>')
            if cases == [case]:
                self.assertEqual(ai_checks.read_report(report, names, mode)["tests"], 1)
            else:
                with self.assertRaises(ValueError):
                    ai_checks.read_report(report, names, mode)

    def test_perf_revision_output_and_time(self):
        self.perf_parent(perf.BASELINE)
        self.scope["jobs"] = [JOB]
        self.start()
        self.head = "c"*40
        with self.assertRaises(ValueError):
            self.call("freeze")
        self.head = self.scope["base"]
        self.call("freeze")
        self.candidate("capture", 1, [])
        old = self.folder / "evidence/attempt"
        old.mkdir(parents=True)
        with self.assertRaises(ValueError):
            self.run_job("capture", [], perf.BASELINE)
        old.rmdir()
        self.now += 185 * 60
        with self.assertRaises(ValueError):
            self.run_job("capture", [], perf.BASELINE)
        self.assertEqual(budget.load(self.folder)["runs"], [])
        self.launch.assert_not_called()

    def test_perf_failure_consumes_only_attempt(self):
        self.perf_parent(perf.BASELINE)
        self.begin_atlas(JOB)
        self.launch.side_effect = self.perf_process
        self.result = 1
        self.assertEqual(self.run_job("capture", [], perf.BASELINE), 1)
        self.candidate("capture", 2, [])
        with self.assertRaises(ValueError):
            self.run_job("capture", [], perf.BASELINE)
        self.launch.assert_called_once()

    def test_perf_rejected_evidence_cannot_retry(self):
        self.perf_parent(perf.BASELINE)
        self.begin_atlas(JOB)
        folder = self.folder / "evidence/attempt"

        def truncated(*args, **kwargs):
            result = self.perf_process(*args, **kwargs)
            (folder / "records/minimal.json").write_bytes(b"{")
            return result

        self.launch.side_effect = truncated
        with self.assertRaises(json.JSONDecodeError):
            self.run_job("capture", [], perf.BASELINE)
        self.assertIs(json.loads((folder / "run.json").read_bytes())["passed"], False)
        self.assertTrue(budget.load(self.folder)["runs"][0]["interrupted"])
        self.candidate("capture", 2, [])
        with self.assertRaises(ValueError):
            self.run_job("capture", [], perf.BASELINE)
        self.launch.assert_called_once()

    def test_perf_timeout_during_report(self):
        self.perf_parent(perf.BASELINE)
        self.begin_atlas(JOB)
        self.launch.side_effect = self.perf_process
        publish = atlas.publish
        def late(*args):
            meta = publish(*args)
            self.now = args[1]["deadline"]
            return meta
        with patch.object(atlas, "publish", late), self.assertRaises(TimeoutError):
            self.run_job("capture", [], perf.BASELINE)
        run, = budget.load(self.folder)["runs"]
        folder = self.folder / "evidence/attempt"
        report = json.loads((folder / "run.json").read_bytes())
        self.assertIs(run["interrupted"], True)
        self.assertIsNone(run["exit"])
        self.assertNotIn("records", run)
        self.assertNotIn("final", run)
        self.assertNotIn("final", report)
        self.assertIs(report["passed"], False)
        with self.assertRaises(TimeoutError):
            atlas.write_report(folder, report, run, lambda: True)
        self.assertFalse((folder / "run.pending").exists())

    def test_perf_reference_requires_original_approval_and_report(self):
        self.perf_parent(perf.BASELINE)
        self.begin_atlas(JOB)
        self.launch.side_effect = self.perf_process
        self.run_job("capture", [], perf.BASELINE)
        target = self.folder.with_name(perf.PARENTS[perf.OPTIMIZED])
        game = perf.plan(target, perf.OPTIMIZED, "d"*40, self.head)
        busy = self.folder / "busy"
        busy.touch()
        with self.assertRaises(ValueError):
            perf.check_reference(game)
        busy.unlink()
        report = self.folder / "evidence/attempt/run.json"
        state = self.folder / "state.json"
        for path, changes in [(report, [dict(profile=perf.OPTIMIZED), dict(commit="c"*40), dict(changes="M")]),
                              (state, [dict(exit=False), dict(interrupted=0), dict(revision="d"*40),
                                       dict(approval="other"), dict(records="other"), dict(deadline=self.now)])]:
            raw = path.read_bytes()
            for change in changes:
                data = json.loads(raw)
                (data["runs"][0] if path == state else data).update(change)
                path.write_text(json.dumps(data))
                with self.subTest(change=change), self.assertRaises(ValueError):
                    perf.check_reference(game)
            path.write_bytes(raw)
        self.path.write_bytes(self.path.read_bytes() + b" ")
        with self.assertRaises(ValueError):
            perf.check_reference(game)
        self.path.unlink()
        with self.assertRaises(FileNotFoundError):
            perf.check_reference(game)

    def test_perf_two_phases_recheck_original(self):
        self.perf_parent(perf.BASELINE)
        self.begin_atlas(JOB)
        self.launch.side_effect = self.perf_process
        with patch.dict(os.environ, RTS_ATLAS_PERF_OUT="other"):
            self.assertEqual(self.run_job("capture", [], perf.BASELINE), 0)
        original = self.folder / "evidence/attempt/records/probe.json"
        self.call("close")
        raw = original.read_bytes()
        baseline = self.head
        self.head = "d"*40
        self.perf_parent(perf.OPTIMIZED)
        self.scope["jobs"] = [dict(JOB, kind=perf.OPTIMIZED, reference=baseline)]
        self.start()
        self.call("freeze")
        self.candidate("capture", 1, [])
        for changed in (b"", b"changed"):
            original.write_bytes(changed)
            with self.assertRaises(ValueError):
                self.run_job("capture", [], perf.OPTIMIZED)
        original.write_bytes(raw)
        self.assertEqual(self.run_job("capture", [], perf.OPTIMIZED), 0)
        self.assertEqual(self.launch.call_count, 2)
        run, = budget.load(self.folder)["runs"]
        verified = self.folder / "evidence/attempt/records/verified.json"
        data = json.loads(verified.read_bytes())
        probe = verified.with_name("probe.json")
        row = json.loads(probe.read_bytes())
        segments = row["segments"]
        for change in [dict(mode="full"), dict(map="other"), dict(seed=73), dict(ticks=18000.0),
                       dict(revision=baseline), dict(referenceRevision=None), dict(referenceRevision="c"*40),
                       dict(segments=segments[:-1]), dict(segments=segments[::-1]),
                       dict(segments=[dict(segments[0], hits=1), *segments[1:]])]:
            probe.write_text(json.dumps(dict(row, **change)))
            with self.subTest(change=list(change)), self.assertRaises(ValueError):
                perf.evidence(run["game"])
        probe.write_text(json.dumps(row))
        for change in [dict(phase="baseline"), dict(revision=baseline), dict(ticks=17999), dict(ticks=18000.0),
                       dict(modes=["full", "minimal", "light", "probe"])]:
            verified.write_text(json.dumps(dict(data, **change)))
            with self.assertRaises(ValueError):
                perf.evidence(run["game"])
