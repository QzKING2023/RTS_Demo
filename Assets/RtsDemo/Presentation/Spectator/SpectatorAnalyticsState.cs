using System.Collections.Generic;
using RtsDemo.AI;
using RtsDemo.Core;
using Unity.Entities;
using UnityEngine;

namespace RtsDemo.Presentation
{
    public enum AnalyticsDrawerTab { Ledger, EventFeed, Charts }

    public enum LedgerCategoryView { All = 0, CombatExchange = 1, MassAndEnergy = 2, CombatDomains = 3 }

    public enum DoctrineEventFilterCategory { All, Economy, Technology, Objectives, FactionMechanics, Elimination }

    public readonly struct DoctrineEventEntry
    {
        public AiDoctrineEvent Event { get; }
        public DoctrineEventFilterCategory Category => SpectatorAnalyticsState.ClassifyEvent(Event.EventKind);

        public DoctrineEventEntry(in AiDoctrineEvent entry) => Event = entry;
    }

    public sealed class SpectatorAnalyticsState
    {
        private readonly List<DoctrineEventEntry> entries = new();
        private readonly Dictionary<uint, int> indexBySequence = new();
        private int bufferCursor;
        private bool autoOpened;

        public AnalyticsDrawerTab Tab { get; set; }
        public LedgerCategoryView LedgerCategory { get; set; }
        public IReadOnlyList<DoctrineEventEntry> Entries => entries;

        public void Reset()
        {
            entries.Clear();
            indexBySequence.Clear();
            bufferCursor = 0;
            autoOpened = false;
            Tab = AnalyticsDrawerTab.Ledger;
            LedgerCategory = LedgerCategoryView.All;
        }

        public void AppendEvents(DynamicBuffer<AiDoctrineEvent> events)
        {
            for (; bufferCursor < events.Length; bufferCursor++)
                AppendEvent(events[bufferCursor]);
        }

        public void AppendEvent(in AiDoctrineEvent evt)
        {
            if (indexBySequence.ContainsKey(evt.Sequence)) return;
            indexBySequence.Add(evt.Sequence, entries.Count);
            entries.Add(new DoctrineEventEntry(evt));
        }

        public IEnumerable<DoctrineEventEntry> FilterEvents(Faction? faction = null, byte? seat = null,
            DoctrineEventFilterCategory category = DoctrineEventFilterCategory.All)
        {
            foreach (var entry in entries)
            {
                if (faction.HasValue && entry.Event.Faction != faction.Value) continue;
                if (seat.HasValue && entry.Event.SeatIndex != seat.Value) continue;
                if (category != DoctrineEventFilterCategory.All && entry.Category != category) continue;
                yield return entry;
            }
        }

        public bool TryGetFocusTarget(uint sequence, out Vector2 worldPos)
        {
            if (indexBySequence.TryGetValue(sequence, out int index))
            {
                var evt = entries[index].Event;
                if ((evt.ValidFields & AiEventFields.Location) != 0)
                {
                    // 失联后侦察车可能只能到对岸。镜头回看原始观测，命令仍保留可达的目的地。
                    var point = evt.HistoricalIntel ? evt.IntelPosition : evt.Position;
                    worldPos = new Vector2(point.x, point.y);
                    return true;
                }
            }
            worldPos = default;
            return false;
        }

        public bool ConsumeMatchFinishedAutoOpen(bool finished)
        {
            if (!finished || autoOpened) return false;
            autoOpened = true;
            return true;
        }

        public static DoctrineEventFilterCategory ClassifyEvent(AiEventKind kind) => kind switch
        {
            AiEventKind.TierRequested or AiEventKind.FactoryRetooled or AiEventKind.ExperimentalCompleted
                => DoctrineEventFilterCategory.Technology,
            AiEventKind.ObjectiveAssigned or AiEventKind.ExitRelocated or AiEventKind.TacticalAssignment or AiEventKind.RouteAssessment
                or AiEventKind.Support
                => DoctrineEventFilterCategory.Objectives,
            AiEventKind.SubCoreDeployed or AiEventKind.LatticeDisconnected or AiEventKind.MotherMassFission
                or AiEventKind.MotherMassDegeneration or AiEventKind.RecoveryEntered or AiEventKind.RecoveryExited
                => DoctrineEventFilterCategory.FactionMechanics,
            AiEventKind.SeatEliminated => DoctrineEventFilterCategory.Elimination,
            _ => DoctrineEventFilterCategory.Economy
        };

        public static bool IsKeyMilestone(AiEventKind kind) => kind is
            AiEventKind.TierRequested or AiEventKind.FactoryRetooled or AiEventKind.SubCoreDeployed
            or AiEventKind.LatticeDisconnected or AiEventKind.MotherMassFission or AiEventKind.MotherMassDegeneration
            or AiEventKind.ReclaimSpike or AiEventKind.ExperimentalCompleted or AiEventKind.SeatEliminated;
    }
}
