using System;
using RtsDemo.Core;
using RtsDemo.Units;
using Unity.Entities;
using UnityEngine;

namespace RtsDemo.Presentation
{
    internal struct SpectatorDisplay : IComponentData
    {
        public bool CleanView, CommonColor, HideHeight;

        public readonly PaletteToken Tint(byte seat) => CommonColor ? UnitSeatColor.CommonTint : Palette.ForSeat(seat);
    }

    public sealed class SpectatorPlaybackState
    {
        public static ReadOnlySpan<float> Speeds => new[] { .5f, 1f, 2f, 4f };
        private float speed = 1f;
        private int observerTeamIndex = -1;

        public float Speed
        {
            get => speed;
            set => speed = value is .5f or 1f or 2f or 4f ? value :
                throw new ArgumentOutOfRangeException(nameof(value));
        }

        public int ObserverTeamIndex
        {
            get => observerTeamIndex;
            set => observerTeamIndex = value is >= -1 and <= 1 ? value :
                throw new ArgumentOutOfRangeException(nameof(value));
        }

        internal SpectatorDisplay Display;
        public bool CleanView => Display.CleanView;
        public bool CommonColor => Display.CommonColor;

        public bool IsPaused { get; set; }
        public float EffectiveTimeScale => IsPaused ? 0f : Speed;
        public bool MatchmakerOpen { get; set; }
        public bool AnalyticsDrawerOpen { get; set; }

        public void ApplyTimeScale() => Time.timeScale = EffectiveTimeScale;

        public void ApplyObserverIntel(EntityManager manager)
        {
            using var query = manager.CreateEntityQuery(ComponentType.ReadWrite<IntelObserverSingleton>());
            var entity = query.TryGetSingletonEntity<IntelObserverSingleton>(out var existing)
                ? existing : manager.CreateEntity(typeof(IntelObserverSingleton));
            manager.SetComponentData(entity, new IntelObserverSingleton { TeamIndex = ObserverTeamIndex });
            // Several observer changes can happen without another step or draw.
            manager.World.GetExistingSystemManaged<UnitMotionSystem>()?.Observe();
        }
    }
}
