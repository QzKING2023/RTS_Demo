#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using RtsDemo.AI;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using UnityEditor;
using UnityEngine;

namespace RtsDemo.Tests.PlayMode
{
    // The editor-only evidence writer uses the ordinary Play Mode bootstrap and a
    // separate batch World. No observed command, outcome or ledger feeds either AI.
    [Serializable]
    public sealed class FirstOrderDiagnostic
    {
        public string UnityVersion = Application.unityVersion;
        public string Rules = "C0-93ffd10", Strategy = "Atlas-C0-03A-v1", Input = "FirstOrderInput-v1";
        public string Evaluation = "AI-02.1-1800ticks-35mass-v1";
        public string Scenario = "Ordinary", Opponent = "Atlas C0", OriginalOpening;
        public string[] ExcludedFrom = { "Training", "Validation", "IndependentTest" };
        public int TickRate = MatchState.TickRate;
        public uint TickLimit = FirstOrderReport.TickLimit;
        public string Catalog = "Assets/RtsDemo/Units/DefaultUnitCatalog.asset";
        public string CatalogSha256;
        public FirstOrderExperiment Configuration, Resolved;
        public SeatSetup[] Seats;
        public int CommandsBefore = -1;
        public FirstOrderLine Line;
        public FirstOrderInput Observation;
        public List<Branch> Branches = new();
        public List<string> Errors = new();
        public FirstOrderDifference NegativeControl;
        public string Preference = "Invalid", Issue = "None";

        [Serializable]
        public sealed class Branch
        {
            public string Policy, SpectatorSha256, BatchSha256;
            public int Snapshots, TargetIndex, CommandIndex;
            public string Intended, Actual, Choice, EqualAuthorityChoice, Status, NoCommandReason, Rejection;
            public FactoryRetoolCommand Command;
            public WorkOrder AcceptedOrder, FinalOrder;
            public OrderEvent[] Events;
            public uint OrderId, PaidTick, DeliveryTick, UpgradeTick, UnitSimId, ArrivalTick;
            public uint FirstArrivalOrderId, FirstArrivalTick, FirstT2DeliveryTick, FactoryLostTick;
            public string LastEvent, Result60, End;
            public double Net60;
            public FirstOrderWindow At30, At60, At120;
            public int WinningTeam;
            public uint LastTick;

            internal Branch(FirstOrderEvidence spectator, FirstOrderRecord left, FirstOrderRecord right)
            {
                var trace = spectator.Trace;
                var report = spectator.Report;
                Policy = trace.Branch.ToString();
                SpectatorSha256 = left.Sha256;
                BatchSha256 = right.Sha256;
                Snapshots = spectator.Snapshots;
                LastTick = spectator.Last.Tick;
                WinningTeam = spectator.Last.WinningTeam;
                End = report.End.ToString();
                TargetIndex = trace.TargetIndex;
                CommandIndex = -1;
                if (TargetIndex < 0)
                {
                    Status = "MissingTarget";
                    if (spectator.Last.Finished) End = FirstOrderEnd.Official.ToString();
                    else if (LastTick == FirstOrderReport.TickLimit) End = FirstOrderEnd.TickLimit.ToString();
                    return;
                }
                var target = trace.Decisions[TargetIndex];
                CommandIndex = target.CommandIndex;
                Intended = target.Intended.ToString();
                Actual = target.Actual.ToString();
                Choice = target.Choice.ToString();
                EqualAuthorityChoice = target.EqualAuthorityChoice.ToString();
                Status = target.Status.ToString();
                NoCommandReason = target.NoCommandReason.ToString();
                Rejection = target.Rejection.ToString();
                OrderId = target.Order.Id;
                Command = target.Command;
                AcceptedOrder = target.Order;
                var first = report.Orders.Find(o => o.Order.Id == target.Order.Id);
                if (first != null)
                {
                    FinalOrder = first.Order;
                    Events = first.Events.ToArray();
                    LastEvent = first.LastEvent.ToString();
                    PaidTick = first.PaidTick;
                    DeliveryTick = first.DeliveryTick;
                    UpgradeTick = first.UpgradeTick;
                    UnitSimId = first.UnitSimId;
                    ArrivalTick = first.ArrivalTick;
                }
                FirstArrivalTick = report.FirstArrivalTick;
                FirstArrivalOrderId = report.FirstArrivalOrderId;
                FirstT2DeliveryTick = report.FirstT2DeliveryTick;
                FactoryLostTick = report.FactoryLostTick;
                At30 = report.At30;
                At60 = report.At60;
                At120 = report.At120;
                Result60 = report.At60.Result.ToString();
                Net60 = report.At60.NetLossAdvantage;
            }
        }

        public static FirstOrderDiagnostic Run(FixedEngagement game, string config, string output)
        {
            if (string.IsNullOrWhiteSpace(output) || Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any())
                throw new ArgumentException("Use a new or empty output directory.", nameof(output));
            Directory.CreateDirectory(output);
            var result = new FirstOrderDiagnostic();
            try
            {
                result.Configuration = FirstOrderExperiment.FromJson(File.ReadAllText(config));
                result.Execute(game, output);
            }
            catch (Exception error)
            {
                result.Fail(FirstOrderPairIssue.ObserverError, error.ToString());
            }
            File.WriteAllText(Path.Combine(output, "summary.json"), JsonUtility.ToJson(result, true));
            return result;
        }

        void Fail(FirstOrderPairIssue issue, string context)
        {
            if (issue == FirstOrderPairIssue.None) return;
            if (Errors.Count == 0) Issue = issue.ToString();
            Preference = FirstOrderPreference.Invalid.ToString();
            Errors.Add($"{context} ({issue})");
        }

        void Execute(FixedEngagement game, string output)
        {
            var catalog = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>(Catalog);
            if (catalog == null) throw new FileNotFoundException(Catalog);
            using (var sha = SHA256.Create())
                CatalogSha256 = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(Catalog))).Replace("-", "").ToLowerInvariant();
            Resolved = Configuration;
            if (Configuration.NeedsTarget)
            {
                var opening = Configuration.Launch(game.Spectator, FirstOrderPolicy.C0);
                int visited = 0;
                while (game.Tick < TickLimit && !game.Manager.GetComponentData<MatchState>(game.Match).Finished)
                {
                    game.Step();
                    if (opening.Trace.Decisions.Count == visited) continue;
                    if (opening.Trace.Decisions.Skip(visited).Any(d => d.Input.Candidates.Count == 2)) break;
                    visited = opening.Trace.Decisions.Count;
                }
                if (FirstOrderOpportunities.Summarize(opening.Trace).FirstPairIndex < 0)
                {
                    File.WriteAllText(Path.Combine(output, "opening.json"), JsonUtility.ToJson(opening.Trace));
                    Fail(FirstOrderPairIssue.MissingTarget, "No eligible C0 turn");
                    return;
                }
                Resolved = Configuration.Resolve(opening.Trace);
            }
            File.WriteAllText(Path.Combine(output, "resolved.json"), JsonUtility.ToJson(Resolved, true));
            var runs = new Dictionary<FirstOrderPolicy, FirstOrderEvidence>();
            var saved = new Dictionary<FirstOrderPolicy, FirstOrderRecord>();
            foreach (var policy in new[] { FirstOrderPolicy.C0, FirstOrderPolicy.EqualAuthority,
                         FirstOrderPolicy.Produce111, FirstOrderPolicy.UpgradeT2 })
            {
                var spectator = Spectate(game, policy);
                if (policy == FirstOrderPolicy.C0 && spectator.Trace.TargetIndex >= 0)
                {
                    var turn = spectator.Trace.Decisions[spectator.Trace.TargetIndex];
                    Observation = turn.Input;
                    Line = turn.Line;
                    CommandsBefore = turn.CommandCountBefore;
                }
                var batch = Batch(catalog, policy, Path.Combine(output, "ledger", policy + ".json"));
                var left = FirstOrderRecord.Save(spectator, Path.Combine(output, "spectator", policy.ToString()));
                var right = FirstOrderRecord.Save(batch, Path.Combine(output, "batch", policy.ToString()));
                Branches.Add(new Branch(spectator, left, right));
                runs.Add(policy, spectator);
                saved.Add(policy, left);
                Fail(spectator.Check(policy), $"Spectator {policy}");
                Fail(batch.Check(policy), $"Batch {policy}");
                if (spectator.FirstDifference(batch) is { } diff)
                    Fail(FirstOrderPairIssue.History, $"{policy} spectator vs batch {diff}");
                if (left.Sha256 != right.Sha256)
                    Fail(FirstOrderPairIssue.History, $"{policy} record SHA-256 {left.Sha256} vs {right.Sha256}");
                var control = runs[FirstOrderPolicy.C0];
                if (policy != FirstOrderPolicy.C0 && control.Trace.TargetIndex >= 0 && spectator.Trace.TargetIndex >= 0 &&
                    control.BeforeChoice(spectator) is { } prior)
                    Fail(FirstOrderPairIssue.History, $"C0 vs {policy} before choice {prior}");
            }

            var produce = runs[FirstOrderPolicy.Produce111];
            var upgrade = runs[FirstOrderPolicy.UpgradeT2];
            // Deliberately extend the simulator comparison across the two different choices.
            // This expected mismatch is separate from the required pre-choice agreement.
            NegativeControl = produce.SimulationDifference(upgrade);
            if (Errors.Count != 0) return;
            var pair = FirstOrderPair.Compare(produce.Trace, produce.Report, upgrade.Trace, upgrade.Report);
            Fail(pair.Issue, "Live pair");
            var a = saved[FirstOrderPolicy.Produce111];
            var b = saved[FirstOrderPolicy.UpgradeT2];
            var readBack = FirstOrderPair.Compare(a.Trace, a.Report, b.Trace, b.Report);
            Fail(readBack.Issue, "Saved pair");
            if (readBack.Preference != pair.Preference)
                Fail(FirstOrderPairIssue.History, $"Preference {pair.Preference} vs saved {readBack.Preference}");
            if (Errors.Count == 0) Preference = pair.Preference.ToString();
        }

        FirstOrderEvidence Spectate(FixedEngagement game, FirstOrderPolicy policy)
        {
            var run = Resolved.Launch(game.Spectator, policy);
            var evidence = new FirstOrderEvidence(run);
            try
            {
                if (Seats == null)
                {
                    using var query = game.Manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
                    var catalog = query.GetSingleton<UnitCatalogSingleton>().Catalog;
                    var config = game.Spectator.CurrentConfig;
                    Seats = config.BuildMatchSetup(config.BuildMap(), catalog).Seats;
                    OriginalOpening = run.Trace.Opening;
                }
                evidence.Observe(game.Manager, game.Match);
                while (!evidence.Last.Finished && game.Tick < TickLimit)
                {
                    game.Step();
                    evidence.Observe(game.Manager, game.Match);
                }
            }
            catch (Exception error)
            {
                run.Report.MarkException(game.Tick, error.ToString());
            }
            return evidence;
        }

        FirstOrderEvidence Batch(UnitCatalogAsset catalog, FirstOrderPolicy policy, string ledger)
        {
            using var batch = BatchMatchRunner.Start(Resolved, policy, ledger, catalog);
            FirstOrderEvidence evidence = null;
            batch.MatchStarted += (manager, match) =>
            {
                evidence = new FirstOrderEvidence(batch.FirstOrders);
                evidence.Observe(manager, match);
            };
            batch.TickCompleted += (manager, match) => evidence.Observe(manager, match);
            batch.Advance((int)TickLimit);
            if (evidence == null) throw batch.Error ?? new InvalidDataException("Missing batch Tick 0.");
            try
            {
                if (batch.Error != null) throw batch.Error;
                if (batch.Status == BatchRunStatus.Completed)
                {
                    var row = BatchMatchLedger.Load(ledger).Records.Single();
                    if (!evidence.Last.Finished || row.DurationTicks != evidence.Last.Tick ||
                        row.WinningTeam != evidence.Last.WinningTeam || row.Scenario != Scenario ||
                        row.LaunchSeed != evidence.Trace.Seed || row.MapPreset != MapPreset.TwinStraits ||
                        row.SeatsPerTeam != 1 || row.Seats.Length != Seats.Length ||
                        !row.Seats.All(s => Seats.Any(t => t.SeatIndex == s.SeatIndex && t.TeamIndex == s.TeamIndex &&
                            t.Faction == s.Faction && t.Anchor.x == s.SpawnAnchorX && t.Anchor.y == s.SpawnAnchorZ)))
                        throw new InvalidDataException("Batch ledger disagrees with the observed match.");
                }
                else if (batch.Status != BatchRunStatus.Running || batch.CurrentTick != TickLimit || evidence.Last.Finished)
                    throw new InvalidDataException("Unexpected batch end: " + batch.Status);
            }
            catch (Exception error)
            {
                evidence.Report.MarkException(batch.CurrentTick == 0 ? evidence.Last.Tick : batch.CurrentTick, error.ToString());
            }
            return evidence;
        }
    }
}
#endif
