import tempfile
import unittest
from pathlib import Path

import evidence


class EvidenceTests(unittest.TestCase):
    def test_passing_subset_does_not_establish_regression_or_replay(self):
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp) / "filtered.xml"
            path.write_text("""<test-run result="Passed" total="1" passed="1">
                <test-suite testcasecount="2">
                <properties><property name="platform" value="EditMode"/></properties>
                <test-case fullname="A.Test" result="Passed"/>
                </test-suite></test-run>""")
            checks = evidence.regression(path, path, "abc")
            self.assertFalse(checks["functional"])
            self.assertFalse(checks["determinism"])

    def test_replay_only_with_consistent_counts_cannot_certify_functional_rules(self):
        with tempfile.TemporaryDirectory() as tmp:
            paths = []
            for mode, methods in (("EditMode", evidence.REPLAY), ("PlayMode", ["Smoke"])):
                path = Path(tmp) / mode
                cases = "".join(f'<test-case methodname="{name}" result="Passed"/>' for name in methods)
                path.write_text(f"""<test-run result="Passed" total="{len(methods)}">
                    <test-suite testcasecount="{len(methods)}">
                    <properties><property name="platform" value="{mode}"/></properties>
                    {cases}</test-suite></test-run>""")
                paths.append(path)
            checks = evidence.regression(*paths, "abc")
            self.assertFalse(checks["functional"])
            self.assertIn("StreamingEconomyTests", str(checks["missing"]))

    def test_stage_on_slowest_tick_is_distinct_from_stage_max(self):
        report = dict(TickSamples=[dict(Tick=7, DurationMs=10), dict(Tick=8, DurationMs=12)],
                      Stages=[dict(Name="Movement", Unit="Tick",
                                   Samples=[dict(Tick=8, Ms=2), dict(Tick=7, Ms=9)])])
        row, = evidence.attribution(report)
        self.assertEqual((row["slowest"], row["atSlowestMs"]), (8, 2))
        self.assertEqual((row["peak"], row["peakMs"]), (7, 9))

    def test_missing_and_other_revision_groups_are_separate_from_target_misses(self):
        data = {"Normal4v4-42-1600-3000-60s-Sweep-Timing":
                dict(status="Passed", revision="earlier", build="1"),
                "Static-42-1600-3600-60s-Sweep-Timing":
                dict(status="MissedTarget", revision="current", build="2")}
        counts = evidence.coverage(data, "current")
        self.assertEqual(counts["OtherRevision"], 1)
        self.assertEqual(counts["MissedTarget"], 1)
        self.assertGreater(counts["Missing"], 0)
        self.assertEqual(counts["Passed"], 0)

    def test_long_frames_include_all_matching_ticks_and_keep_idle_frames(self):
        report = dict(FrameSamples=[dict(Frame=5, DurationMs=34), dict(Frame=6, DurationMs=40),
                                    dict(Frame=7, DurationMs=33.33)],
                      TickSamples=[dict(Frame=6, DurationMs=20), dict(Frame=6, DurationMs=5),
                                   dict(Frame=7, DurationMs=4)])
        self.assertEqual(evidence.long_frames(report),
                         dict(count=2, ticks={0: 1, 2: 1}, tickMs=25, frameMs=74))

    def test_duplicate_stage_sample_cannot_explain_peak(self):
        with self.assertRaisesRegex(ValueError, "Movement"):
            list(evidence.attribution(dict(TickSamples=[dict(Tick=7, DurationMs=10)],
                                           Stages=[dict(Name="Movement", Unit="Tick", Samples=[
                                               dict(Tick=7, Ms=3), dict(Tick=7, Ms=4)])])))
