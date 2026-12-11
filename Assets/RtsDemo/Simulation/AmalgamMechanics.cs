using System;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    public struct MotherMassState : IComponentData
    {
        public float CurrentMass;
        public TechTier CurrentTier, PeakTier;
        public uint DegenerationCount, LastFedTick;
        public float2 FeedPoint;

        public readonly bool IsDegenerated => CurrentTier < PeakTier;
        public readonly float MaxHealth => CurrentMass;
    }

    public struct SiphonCystState : IComponentData
    {
        public uint ParentMotherId;
        public int2 DepositCell;
    }

    public struct AmalgamFissionCommand : IBufferElementData, IComparable<AmalgamFissionCommand>
    {
        public uint MotherSimId, Sequence;
        public ushort UnitId;
        public int2 SpawnCell;
        public float SplitMass;
        public byte ProtectTierFloor;

        public readonly int CompareTo(AmalgamFissionCommand other)
        {
            int order = MotherSimId.CompareTo(other.MotherSimId);
            return order != 0 ? order : Sequence.CompareTo(other.Sequence);
        }
    }

    public static class MotherMassRules
    {
        public const float InitialMass = 560;
        public const float T1Mass = 1, T2Mass = 160, T3Mass = 320, ExperimentalMass = 520;

        public static TechTier TierFor(float mass) =>
            mass >= ExperimentalMass ? TechTier.Experimental : mass >= T3Mass ? TechTier.T3 :
            mass >= T2Mass ? TechTier.T2 : TechTier.T1;

        public static float Floor(TechTier tier) => tier == TechTier.Experimental ? ExperimentalMass :
            tier == TechTier.T3 ? T3Mass : tier == TechTier.T2 ? T2Mass : T1Mass;

        public static float Scale(float mass) => math.sqrt(math.max(0, mass) / InitialMass);

        public static float Radius(float mass) => 1.3f * Scale(mass);

        internal static MotherMassState Create(float mass)
        {
            var tier = TierFor(mass);
            return new MotherMassState { CurrentMass = mass, CurrentTier = tier, PeakTier = tier };
        }

        internal static void SetMass(ref Body body, float mass)
        {
            body.Hp = math.max(0, mass);
            body.Mother.CurrentMass = body.Hp;
            body.Def.ChassisRadius = Radius(body.Hp);
            if (body.Hp <= 0) return;
            var tier = TierFor(body.Hp);
            if (tier < body.Mother.CurrentTier) body.Mother.DegenerationCount++;
            if (tier > body.Mother.PeakTier) body.Mother.PeakTier = tier;
            body.Mother.CurrentTier = tier;
        }
    }

    internal static class AmalgamMechanics
    {
        internal struct WreckContact : IComparable<WreckContact>
        {
            public uint Id;
            public Entity Entity;
            public float2 Position;
            public float Radius, Mass;
            public int CompareTo(WreckContact other) => Id.CompareTo(other.Id);
        }

        internal static bool IsDeposit(ref MapBlueprintBlob map, int2 cell)
        {
            for (int i = 0; i < map.MassDeposits.Length; i++)
                if (math.all(map.MassDeposits[i] == cell)) return true;
            return false;
        }

        internal static void Settle(NativeList<Body> bodies, NativeList<WreckContact> wrecks,
            DynamicBuffer<SeatState> seats, DynamicBuffer<SeatEconomy> economy, bool hasEconomy,
            DynamicBuffer<AmalgamFissionCommand> fissions, bool hasFissions, DynamicBuffer<DoctrineOutcome> outcomes, ref UnitCatalogBlob catalog,
            ref MapBlueprintBlob map, ref MatchState match, ref EntityCommandBuffer commands, DynamicBuffer<SeatLedger> ledger,float extractionMultiplier)
        {
            if (hasEconomy)
            {
                for (int i = 0; i < economy.Length; i++)
                {
                    var seat = economy[i];
                    if (seats[i].Faction != Faction.Amalgam) continue;
                    seat.MassGeneration = 0;
                    seat.MotherMassStored = 0;
                    economy[i] = seat;
                }
                FeedCysts(bodies, economy, ref map, extractionMultiplier);
            }

            wrecks.AsArray().Sort();
            int originalCount = bodies.Length;
            for (int i = 0; i < originalCount; i++)
            {
                var mother = bodies[i];
                if (!mother.IsMother || mother.Hp <= 0) continue;
                int seatSlot = hasEconomy ? EconomySlot(economy, mother.Owner.SeatIndex) : -1;
                for (int j = 0; j < wrecks.Length; j++)
                {
                    var wreck = wrecks[j];
                    float contact = mother.Def.ChassisRadius + wreck.Radius;
                    if (wreck.Mass <= 0 || math.distancesq(mother.Pose.Position, wreck.Position) > contact * contact)
                        continue;
                    MotherMassRules.SetMass(ref mother, mother.Hp + wreck.Mass);
                    mother.Mother.LastFedTick = match.Tick;
                    mother.Mother.FeedPoint = wreck.Position;
                    if (seatSlot >= 0)
                    {
                        var seat = economy[seatSlot];
                        seat.TotalMassReclaimed += wreck.Mass;
                        if (outcomes.IsCreated) seat.ReclaimSpike.Record(match.Tick, wreck.Mass, wreck.Position);
                        economy[seatSlot] = seat;
                    }
                    wreck.Mass = 0;
                    wrecks[j] = wreck;
                    commands.DestroyEntity(wreck.Entity);
                }
                bodies[i] = mother;
            }

            if (hasFissions)
            {
                fissions.AsNativeArray().Sort();
                for (int i = 0; i < fissions.Length && !match.Finished; i++)
                {
                    var command = fissions[i];
                    // Sequence is unique per issuer. Discard ambiguous duplicate commands.
                    if ((i > 0 && command.CompareTo(fissions[i - 1]) == 0) ||
                        (i + 1 < fissions.Length && command.CompareTo(fissions[i + 1]) == 0)) continue;
                    Fission(command, bodies, seats, outcomes, ref catalog, ref map, ref match, ref commands, ledger);
                }
                fissions.Clear();
            }

            if (!hasEconomy) return;
            foreach (var mother in bodies)
            {
                if (!mother.IsMother) continue;
                int slot = EconomySlot(economy, mother.Owner.SeatIndex);
                if (slot < 0) continue;
                var seat = economy[slot];
                seat.MotherMassStored += math.max(0, mother.Hp);
                seat.DegenerationCount += mother.Mother.DegenerationCount - mother.InitialDegenerations;
                economy[slot] = seat;
            }
        }

        private static void FeedCysts(NativeList<Body> bodies, DynamicBuffer<SeatEconomy> economy,
            ref MapBlueprintBlob map,float extractionMultiplier)
        {
            for (int i = 0; i < bodies.Length; i++)
            {
                var cyst = bodies[i];
                if (cyst.Hp <= 0 || !cyst.Def.Identity.IsSiphonCyst) continue;
                int parent = Find(bodies, cyst.Cyst.ParentMotherId);
                if (parent < 0) continue;
                var mother = bodies[parent];
                var cell = cyst.Cyst.DepositCell;
                if (!mother.IsMother || mother.Hp <= 0 || mother.Owner.SeatIndex != cyst.Owner.SeatIndex ||
                    !math.all(Cell(cyst.Pose.Position, map.CellSize) == cell) || !IsDeposit(ref map, cell) ||
                    DepositBlocked(bodies, cell, map.CellSize, i)) continue;

                float rate = cyst.Def.Economy.ExtractionRate * extractionMultiplier;
                float amount = rate * EconomySystem.Step;
                MotherMassRules.SetMass(ref mother, mother.Hp + amount);
                bodies[parent] = mother;
                int slot = EconomySlot(economy, mother.Owner.SeatIndex);
                if (slot < 0) continue;
                var seat = economy[slot];
                seat.MassGeneration += rate;
                seat.TotalMassGenerated += amount;
                economy[slot] = seat;
            }
        }

        private static void Fission(AmalgamFissionCommand command, NativeList<Body> bodies,
            DynamicBuffer<SeatState> seats, DynamicBuffer<DoctrineOutcome> outcomes, ref UnitCatalogBlob catalog, ref MapBlueprintBlob map,
            ref MatchState match, ref EntityCommandBuffer commands, DynamicBuffer<SeatLedger> ledger)
        {
            int index = Find(bodies, command.MotherSimId);
            if (index < 0) return;
            var mother = bodies[index];
            if (mother.Entity == Entity.Null || !mother.IsMother || mother.Hp <= 0 || !catalog.TryGetById(command.UnitId, out var target) ||
                target.Identity.Faction != Faction.Amalgam ||
                (!target.Identity.IsCommandCore && target.Identity.Tier > mother.Mother.CurrentTier) ||
                (target.Identity.IsStructure && !target.Identity.IsSiphonCyst)) return;

            bool core = target.Identity.IsCommandCore;
            float cost = core ? command.SplitMass : target.Combat.MassCost;
            if (!math.isfinite(cost) || cost < MotherMassRules.T1Mass ||
                mother.Hp - cost < (command.ProtectTierFloor!=0 ? MotherMassRules.Floor(mother.Mother.CurrentTier) : MotherMassRules.T1Mass)) return;

            bool cyst = target.Identity.IsSiphonCyst;
            if (cyst && (!IsDeposit(ref map, command.SpawnCell) ||
                DepositBlocked(bodies, command.SpawnCell, map.CellSize))) return;

            float radius = core ? MotherMassRules.Radius(cost) : target.ChassisRadius;
            float2 position = ((float2)command.SpawnCell + .5f) * map.CellSize;
            if (!DomainMovement.CanPlace(ref map, position, radius, target.Identity, out float elevation)) return;
            for (int i = 0; i < bodies.Length; i++)
            {
                var other = bodies[i];
                if (other.Hp <= 0 || !DomainMovement.SharesMovementPlane(other.Def.Identity.Domain, target.Identity.Domain))
                    continue;
                float otherRadius = i == index ? MotherMassRules.Radius(mother.Hp - cost) : other.Def.ChassisRadius;
                float combined = radius + otherRadius;
                if (math.distancesq(position, other.Pose.Position) < combined * combined) return;
            }

            MotherMassRules.SetMass(ref mother, mother.Hp - cost);
            bodies[index] = mother;
            var pose = new UnitPose { Position = position, Elevation = elevation };
            var binding = cyst ? new SiphonCystState { ParentMotherId = mother.Id, DepositCell = command.SpawnCell } : default;
            uint id = ++match.NextSimId;
            SimulationUnitFactory.Create(commands, target, pose, mother.Owner, id, core ? cost : 0, binding);
            SeatLedger.RecordBuilt(ledger, mother.Owner.SeatIndex, target.Identity);
            if (outcomes.IsCreated && SeatLedger.IsExperimental(target.Identity))
                outcomes.Add(new DoctrineOutcome { Kind = DoctrineOutcomeKind.ExperimentalCompleted,
                    Actor = mother.Id, Seat = mother.Owner.SeatIndex, Product = target.Identity.UnitId, Position = position });
            target.ChassisRadius = radius;
            bodies.Add(new Body { Id = id, Def = target, Pose = pose, Owner = mother.Owner, Cyst = binding,
                Hp = core ? cost : target.Combat.MaxHealth, Mother = core ? MotherMassRules.Create(cost) : default });
            if (!core) return;
            if(outcomes.IsCreated && command.ProtectTierFloor!=0) outcomes.Add(new DoctrineOutcome { Kind=DoctrineOutcomeKind.Split, Actor=mother.Id, Seat=mother.Owner.SeatIndex, Product=target.Identity.UnitId, Position=position });
            for (int i = 0; i < seats.Length; i++)
            {
                var seat = seats[i];
                if (seat.SeatIndex != mother.Owner.SeatIndex) continue;
                seat.LiveCores++;
                seats[i] = seat;
                break;
            }
        }

        internal static int2 Cell(float2 position, float cellSize) => (int2)math.floor(position / cellSize);

        private static bool DepositBlocked(NativeList<Body> bodies, int2 cell, float cellSize, int except = -1)
        {
            for (int i = 0; i < bodies.Length; i++)
            {
                var unit = bodies[i];
                if (i == except || unit.Hp <= 0 ||
                    (!unit.Def.Identity.IsStructure && unit.Def.Economy.ExtractionRate <= 0)) continue;
                if (math.all(Cell(unit.Pose.Position, cellSize) == cell)) return true;
            }
            return false;
        }

        private static int EconomySlot(DynamicBuffer<SeatEconomy> economy, byte seat)
        {
            for (int i = 0; i < economy.Length; i++)
                if (economy[i].SeatIndex == seat) return i;
            return -1;
        }

        private static int Find(NativeList<Body> bodies, uint id)
        {
            int lo = 0, hi = bodies.Length - 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) / 2;
                uint candidate = bodies[mid].Id;
                if (candidate == id) return mid;
                if (candidate < id) lo = mid + 1;
                else hi = mid - 1;
            }
            return -1;
        }
    }
}
