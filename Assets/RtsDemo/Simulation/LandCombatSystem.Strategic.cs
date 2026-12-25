using System;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    public partial struct LandCombatSystem
    {
        private void ProcessStrategicLaunches(ref MatchState match, ref MapBlueprintBlob map,
            DynamicBuffer<AtlasStrategicCommand> commands, DynamicBuffer<Projectile> shots,
            DynamicBuffer<ProjectileEvidence> trace, ComponentLookup<EnergyConsumer> consumers,
            ComponentLookup<AtlasMissileSiloState> silos, ComponentLookup<AtlasSubmarineStrategicState> submarines,
            ComponentLookup<AtlasStrategicApertureState> apertures)
        {
            commands.AsNativeArray().Sort();
            int index = 0;
            foreach (var cmd in commands)
            {
                if (match.Finished) break;
                if (cmd.Kind != AtlasStrategicCommandKind.LaunchMissile) continue;
                while (index < bodies.Length && bodies[index].Id < cmd.ActorSimId) index++;
                if (index == bodies.Length) break;
                ref var b = ref bodies.ElementAt(index);
                float2 target = cmd.TargetPosition;
                if (b.Id != cmd.ActorSimId || b.Hp <= 0 || b.Owner.SeatIndex != cmd.SeatIndex ||
                    b.Def.Identity.Faction != Faction.Atlas || b.Building.IsSite || !b.Building.IsDeployed ||
                    b.LeavingFactory || !math.all(math.isfinite(target)) ||
                    !AtlasStrategicRules.TryGetLaunchProfile(b.Def.Identity.UnitId, out var tier, out float range,
                        out float damage, out float radius, out float seconds, out float gravity) ||
                    math.distancesq(b.Pose.Position, target) > range * range ||
                    !MapQuery.TryGetSurfaceHeight(ref map, target, out float ground)) continue;

                float originY = b.TopY;
                if (AtlasStrategicRules.IsNuclearSubmarine(b.Def.Identity.UnitId))
                {
                    if (!submarines.TryGetComponent(b.Entity, out var sub) || !sub.RefitUnlocked ||
                        sub.LoadedMissiles == 0 || SubmarineWork.Active(sub) || b.Weapon.LastFireTick == match.Tick ||
                        math.any(b.Pose.Position != b.StartPosition) || b.Weapon.HasPreviousPose &&
                        math.distancesq(b.StartPosition, b.Weapon.PreviousPosition) > 1e-6f ||
                        SubmarineWork.Moving(b.Order, b.Pose.Position, map.CellSize)) continue;
                    sub.LoadedMissiles = 0;
                    sub.HasPendingTarget = false;
                    sub.LastStrategicLaunchTick = match.Tick;
                    submarines[b.Entity] = sub;
                    b.SubmarineWeaponsBusy = true;
                    originY = map.WaterY;
                }
                else
                {
                    if (!silos.TryGetComponent(b.Entity, out var silo) || silo.LoadedMissiles == 0 ||
                        b.SensorsOffline || !consumers.TryGetComponent(b.Entity, out var power) ||
                        power.PoweredSeconds <= 0) continue;
                    silo.LoadedMissiles = 0;
                    silo.HasPendingTarget = false;
                    silos[b.Entity] = silo;
                }

                var aperture = apertures[b.Entity];
                aperture.LastLaunchTick = match.Tick;
                apertures[b.Entity] = aperture;
                var origin = new float3(b.Pose.Position.x, originY + .1f, b.Pose.Position.y);
                // 战略弹道从出水后开始，水下行程不参与拦截。保留射程原点、出水高度和飞行时间。
                if (map.HeightField.IsCreated && AtlasStrategicRules.IsNuclearSubmarine(b.Def.Identity.UnitId))
                    origin.xz += math.rotate(quaternion.RotateY(b.Pose.HeadingRadians), UnitGeometryCatalog.NuclearHatch).xz;
                else if (map.HeightField.IsCreated && b.Def.Identity.UnitId is 162 or 163)
                    origin = b.Pose.Center - math.up() * b.Def.Space.HalfHeight +
                        math.rotate(quaternion.RotateY(b.Pose.HeadingRadians), UnitGeometryCatalog.StrategicPort(b.Def.Identity.UnitId));
                var velocity = (new float3(target.x, math.max(ground, map.WaterY), target.y) - origin) / seconds;
                velocity.y += .5f * gravity * seconds;
                var shot = new Projectile
                {
                    ShotId = ++match.NextShotId, LaunchTick = match.Tick, SourceId = b.Id,
                    Team = b.Owner.TeamIndex, SourceSeat = b.Owner.SeatIndex,
                    Origin = origin, Velocity = velocity, Gravity = gravity, AimPosition = target,
                    TargetDomains = CombatDomainMask.Land | CombatDomainMask.SeaSurface,
                    StrategicTier = tier, Lifetime = Projectile.FlightLifetime(seconds, gravity),
                    Damage = damage, SplashRadius = radius
                };
                shots.Add(shot);
                if (trace.IsCreated)
                    ProjectileEvidence.Record(trace, ProjectileEvent.Launch, match.Tick, shot, default, groundLaunch: true);
            }
            commands.Clear();
        }

        private struct InterceptCandidate : IComparable<InterceptCandidate>
        {
            public float Entry;
            public uint ShotId, DefenderId;
            public int Slot, Defender;
            public float3 Point;

            public int CompareTo(InterceptCandidate other)
            {
                if (Entry != other.Entry) return Entry.CompareTo(other.Entry);
                if (ShotId != other.ShotId) return ShotId.CompareTo(other.ShotId);
                return DefenderId.CompareTo(other.DefenderId);
            }
        }

        private static bool DefenseEntry(float2 offset, float2 velocity, float radius, float dt, out float entry)
        {
            entry = 0;
            float c = math.lengthsq(offset) - radius * radius;
            if (c <= 0) return true;
            float b = math.dot(offset, velocity);
            if (b >= 0) return false;
            float discriminant = b * b - math.lengthsq(velocity) * c;
            if (discriminant < 0) return false;
            entry = c / (-b + math.sqrt(discriminant));
            return entry <= dt;
        }

        private void ProcessMissileDefense(ref MapBlueprintBlob map, uint tick, DynamicBuffer<Projectile> shots,
            DynamicBuffer<ProjectileEvidence> trace, DynamicBuffer<ProjectileEnd> ends, CombatCapture capture,
            ComponentLookup<EnergyConsumer> consumers, ComponentLookup<AtlasMissileDefenseState> defenses,
            ComponentLookup<AtlasStrategicApertureState> apertures)
        {
            int first = 0;
            while (first < shots.Length && shots[first].StrategicTier == StrategicMissileTier.None) first++;
            if (first == shots.Length) return;
            using var candidates = new NativeList<InterceptCandidate>(Allocator.Temp);
            for (int slot = first; slot < shots.Length; slot++)
            {
                var shot = shots[slot];
                if (shot.StrategicTier == StrategicMissileTier.None) continue;
                float age = (tick - shot.LaunchTick) / (float)MatchState.TickRate;
                float dt = math.min(1f / MatchState.TickRate, shot.Lifetime - age);
                if (dt <= 0) continue;
                float2 start = shot.PositionAt(age).xz;
                // 重力只改变竖直速度，水平轨迹始终是一条直线。
                for (int i = 0; i < bodies.Length; i++)
                {
                    ref var body = ref bodies.ElementAt(i);
                    ushort id = body.Def.Identity.UnitId;
                    if (!AtlasStrategicRules.CanIntercept(id, shot.StrategicTier) ||
                        body.Hp <= 0 || body.Owner.TeamIndex == shot.Team || body.SensorsOffline ||
                        !defenses.TryGetComponent(body.Entity, out var defense) || defense.CooldownRemaining > 0 ||
                        !consumers.TryGetComponent(body.Entity, out var power) ||
                        !DefenseEntry(start - body.Pose.Position, shot.Velocity.xz,
                            AtlasStrategicRules.DefenseRadiusOf(id), dt, out float entry) ||
                        entry >= power.PoweredSeconds) continue;
                    float3 point = shot.PositionAt(age + entry);
                    if (entry > 0 && (!MapQuery.TryGetSurfaceHeight(ref map, point.xz, out float ground) ||
                        point.y <= math.max(ground, map.WaterY))) continue;
                    candidates.Add(new InterceptCandidate
                    {
                        Entry = entry, ShotId = shot.ShotId, DefenderId = body.Id,
                        Slot = slot, Defender = i, Point = point
                    });
                }
            }

            candidates.AsArray().Sort();
            foreach (var candidate in candidates)
            {
                if (shotResults[candidate.Slot] == 2) continue;
                var body = bodies[candidate.Defender];
                var defense = defenses[body.Entity];
                if (defense.CooldownRemaining > 0) continue;
                shotResults[candidate.Slot] = 2;
                defense.CooldownRemaining = AtlasStrategicRules.DefenseCooldownOf(body.Def.Identity.UnitId);
                defense.LastInterceptTick = tick;
                defense.InterceptCount++;
                defenses[body.Entity] = defense;
                var aperture = apertures[body.Entity];
                aperture.LastInterceptTick = tick;
                apertures[body.Entity] = aperture;

                var shot = shots[candidate.Slot];
                var impact = new Impact(candidate.Entry, shot, candidate.Defender, candidate.Slot,
                    candidate.Point, ProjectileImpact.AntiMissile);
                if (trace.IsCreated)
                    ProjectileEvidence.Record(trace, ProjectileEvent.Intercepted, tick, shot, body, impact: impact);
                capture.End(impact, body);
                if (ends.IsCreated) ProjectileEnd.Record(ends, tick, shot, impact, body);
            }
        }
    }
}
