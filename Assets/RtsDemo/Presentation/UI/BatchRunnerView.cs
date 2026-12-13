using System;
using System.IO;
using System.Linq;
using UnityEngine.UIElements;

namespace RtsDemo.Presentation.UI
{
    internal sealed class BatchRunnerView
    {
        private readonly SpectatorHudController hud;
        private readonly Label progress, result, feedback, factions, matchups, spawns;
        private readonly TextField ledgerPath;
        private readonly Button run, stop, retry, load, export;
        private BatchMatchLedger displayedLedger;
        private int displayedCount = -1;

        internal BatchRunnerView(SpectatorHudController hud, VisualElement host)
        {
            this.hud = hud;
            host.Clear();
            var options = Row(host);
            var count = new IntegerField("Matches") { name = "batch-count", value = 10 };
            var seeds = new EnumField("Seed", BatchSeedStrategy.Incrementing) { name = "batch-seed-strategy" };
            var maps = new EnumField("Map", BatchMapStrategy.Fixed) { name = "batch-map-strategy" };
            foreach (var control in new VisualElement[] { count, seeds, maps })
            {
                control.AddToClassList("batch-input");
                options.Add(control);
            }

            var actions = Row(host);
            run = ActionButton(actions, "batch-run-btn", "RUN BATCH", () =>
            {
                hud.StartDraftBatch(count.value, (BatchSeedStrategy)seeds.value, (BatchMapStrategy)maps.value);
                ledgerPath.SetValueWithoutNotify(hud.BatchRunner.JsonPath);
            });
            stop = ActionButton(actions, "batch-stop-btn", "STOP", hud.CancelBatch);
            retry = ActionButton(actions, "batch-retry-btn", "RETRY SAVE", hud.RetryBatchSave);
            progress = Text(actions, "batch-progress");
            result = Text(host, "batch-last-result");

            var files = Row(host);
            ledgerPath = new TextField("Ledger JSON") { name = "batch-ledger-path" };
            ledgerPath.AddToClassList("batch-path");
            files.Add(ledgerPath);
            load = ActionButton(files, "batch-load-btn", "LOAD", () => hud.LoadBatchLedger(ledgerPath.value));
            export = ActionButton(files, "batch-export-btn", "EXPORT CSV", () =>
            {
                string path = Path.GetFullPath(ledgerPath.value);
                string directory = Path.Combine(Path.GetDirectoryName(path), Path.GetFileNameWithoutExtension(path));
                hud.ExportBatchCsv(directory);
                feedback.text = $"CSV exported to {directory}";
            });
            ledgerPath.SetValueWithoutNotify(hud.BatchRunner?.JsonPath ?? hud.BatchLedgerPath ?? string.Empty);
            feedback = Text(host, "batch-feedback");

            var columns = Row(host);
            var factionColumn = SummaryColumn(columns, "FACTION / MATCHUP");
            factions = Text(factionColumn, "batch-factions");
            matchups = Text(factionColumn, "batch-matchups");
            var spawnColumn = SummaryColumn(columns, "SPAWN POSITIONS");
            spawns = Text(spawnColumn, "batch-spawn-positions");
            Refresh();
        }

        internal void Refresh()
        {
            var runner = hud.BatchRunner;
            var ledger = hud.BatchLedger;
            int count = ledger?.Records.Count ?? 0;
            bool running = runner?.Status == BatchRunStatus.Running;
            bool saveFailed = runner?.Status == BatchRunStatus.SaveFailed;
            run.SetEnabled(!running && !saveFailed);
            stop.SetEnabled(running || saveFailed);
            retry.style.display = saveFailed ? DisplayStyle.Flex : DisplayStyle.None;
            load.SetEnabled(!running && !saveFailed);
            export.SetEnabled(count > 0);
            progress.text = runner == null ? (ledger == null ? "Ready" : $"Loaded {count} matches") :
                $"{runner.Completed} / {runner.Target} · {runner.Status}" + (running ? $" · tick {runner.CurrentTick}" : "");
            if (runner?.Error != null) feedback.text = runner.Error.Message;
            result.text = count == 0 ? "" : LastResult(ledger.Records[count - 1]);
            if (ReferenceEquals(displayedLedger, ledger) && count == displayedCount) return;

            displayedLedger = ledger;
            displayedCount = count;
            var summary = ledger?.Summarize();
            factions.text = summary == null ? "" : string.Join("\n", summary.Factions.Select(row => Stats(row.Key.ToString(), row.Value)));
            matchups.text = summary == null ? "" : string.Join("\n", summary.Matchups.Select(row =>
                FormattableString.Invariant($"{row.Key.SideA} vs {row.Key.SideB}\n{row.Value.MatchCount} matches · A {row.Value.SideAWins} ({row.Value.SideAWinRate:P0}) · B {row.Value.SideBWins} ({row.Value.SideBWinRate:P0}) · {row.Value.AverageDurationSeconds:F1}s avg")));
            spawns.text = summary == null ? "" : string.Join("\n", summary.SpawnPositions.Select(row =>
            {
                var key = row.Key;
                string side = key.SpawnSide == 0 ? "Alpha" : "Bravo";
                string anchor = row.Value.Anchor is { } point ? $" ({point.X}, {point.Z})" : "";
                return Stats($"{MapPresetSpec.For(key.MapPreset).DisplayName} {key.SeatsPerTeam}v{key.SeatsPerTeam} {side} {key.SpawnSlot + 1}{anchor}", row.Value);
            }));
        }

        private Button ActionButton(VisualElement parent, string name, string caption, Action action)
        {
            var button = new Button(() =>
            {
                feedback.text = "";
                try { action(); }
                catch (Exception error) when (error is ArgumentException || error is InvalidOperationException ||
                    error is IOException || error is UnauthorizedAccessException)
                {
                    feedback.text = error.Message;
                }
            }) { name = name, text = caption };
            button.AddToClassList("hud-btn");
            parent.Add(button);
            return button;
        }

        private static VisualElement Row(VisualElement parent)
        {
            var row = new VisualElement();
            row.AddToClassList("batch-row");
            parent.Add(row);
            return row;
        }

        private static VisualElement SummaryColumn(VisualElement parent, string title)
        {
            var column = new VisualElement();
            column.AddToClassList("batch-column");
            parent.Add(column);
            Text(column, null).text = title;
            return column;
        }

        private static Label Text(VisualElement parent, string name)
        {
            var label = new Label { name = name };
            label.AddToClassList("batch-text");
            parent.Add(label);
            return label;
        }

        private static string LastResult(BatchMatchRecord match) => FormattableString.Invariant(
            $"Last match · {match.Scenario} · {(match.WinningTeam == 0 ? "Alpha" : "Bravo")} won · {match.DurationSeconds:F1}s");

        private static string Stats(string name, BatchWinStats stats) => FormattableString.Invariant(
            $"{name} · {stats.Wins}/{stats.Games} wins ({stats.WinRate:P0}) · {stats.AverageDurationSeconds:F1}s avg");
    }
}
