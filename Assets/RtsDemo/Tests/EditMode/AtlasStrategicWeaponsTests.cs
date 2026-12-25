using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;
using static RtsDemo.Simulation.AtlasStrategicCommandKind;

namespace RtsDemo.Tests
{
    public sealed class AtlasStrategicWeaponsTests
    {
        static CombatTestWorld Scenario(ushort[] friendly, ushort[] enemy, bool allies = false, bool continuous = false)
        {
            var seats = allies
                ? new[] { CombatTestWorld.Funded(0, 3, 3, friendly), CombatTestWorld.Funded(1, 3, 9, 175),
                    CombatTestWorld.Funded(4, 44, 3, enemy), CombatTestWorld.Funded(5, 44, 9, 175, 111) }
                : new[] { CombatTestWorld.Funded(0, 3, 3, friendly), CombatTestWorld.Funded(4, 44, 3, enemy) };
            for (int i = 0; i < seats.Length; i++)
            {
                seats[i].StartingMass = 30000;
                seats[i].StartingEnergy = 100000;
            }
            var cells = new MapCell[48 * 24];
            for (int i = 0; i < cells.Length; i++)
                cells[i] = new MapCell(i / 48 < 12 ? ElevationTier.Plains : ElevationTier.Seabed);
            var map = new MapBlueprint(new int2(48, 24), 4, MapElevations.Default, MapSymmetry.MirrorX,
                cells, System.Array.Empty<int2>(), bakeCliffs: continuous);
            var w = new CombatTestWorld(map, new MatchSetup { Seats = seats }, unit =>
            {
                if (unit.UnitId != 120) unit.Combat.MoveSpeed = 0;
                if (unit.UnitId != 175) return;
                unit.Economy.MassStorage = 30000;
                unit.Economy.EnergyStorage = 100000;
            }, reverseAllocation: true);
            var controlled = w.Manager.AddBuffer<AiControlledSeat>(w.Match);
            foreach (var seat in seats) controlled.Add(new AiControlledSeat { SeatIndex = seat.SeatIndex });
            w.Manager.AddBuffer<ProjectileEvidence>(w.Match);
            w.Manager.AddBuffer<ProjectileEnd>(w.Match);
            return w;
        }

        static T Read<T>(CombatTestWorld w, int index) where T : unmanaged, IComponentData =>
            w.Manager.GetComponentData<T>(w.Units[index]);
        static void Set<T>(CombatTestWorld w, int index, T value) where T : unmanaged, IComponentData =>
            w.Manager.SetComponentData(w.Units[index], value);
        static uint Id(CombatTestWorld w, int index) => Read<SimId>(w, index).Value;
        static float Hp(CombatTestWorld w, int index) => Read<Health>(w, index).Current;
        static DynamicBuffer<Projectile> Shots(CombatTestWorld w) => w.Manager.GetBuffer<Projectile>(w.Match);
        static AtlasMissileSiloState Silo(CombatTestWorld w, int index = 1) => Read<AtlasMissileSiloState>(w, index);
        static AtlasSubmarineStrategicState Sub(CombatTestWorld w, int index = 1) =>
            Read<AtlasSubmarineStrategicState>(w, index);
        static AtlasMissileDefenseState Defense(CombatTestWorld w, int index) =>
            Read<AtlasMissileDefenseState>(w, index);

        static void Command(CombatTestWorld w, int index, AtlasStrategicCommandKind kind,
            float2 target = default, byte seat = 0, int sequence = 0, bool resume = false) =>
            w.Manager.GetBuffer<AtlasStrategicCommand>(w.Match).Add(new AtlasStrategicCommand
            {
                ActorSimId = Id(w, index), SeatIndex = seat, Kind = kind,
                TargetPosition = target, Sequence = sequence, ResumeRequested = resume
            });

        static void Stock(CombatTestWorld w, float mass, float energy, bool massStall = false, bool energyStall = false)
        {
            var economy = w.Economy;
            var seat = economy[0];
            seat.MassStored = mass;
            seat.EnergyStored = energy;
            seat.MassStalled = massStall;
            seat.EnergyStalled = energyStall;
            economy[0] = seat;
        }

        [Test]
        public void BothSilosLaunchAtImportedPortsOnlyOnContinuousTerrain()
        {
            foreach (bool continuous in new[] { true, false })
            {
                using var w = Scenario(new ushort[] { 175, 162, 163 }, new ushort[] { 175 }, continuous: continuous);
                for (int i = 1; i <= 2; i++)
                {
                    w.Place(w.Units[i], 18, 10 + i * 12);
                    Set(w, i, new AtlasMissileSiloState { LoadedMissiles = 1 });
                    Command(w, i, LaunchMissile, w.Pose(i).Position + new float2(120, 0));
                }
                w.StepEconomy();
                var shots = Shots(w);
                Assert.AreEqual(2, shots.Length);
                foreach (var shot in shots)
                {
                    int i = shot.SourceId == Id(w, 1) ? 1 : 2;
                    Assert.AreEqual(Id(w, i), shot.SourceId);
                    var pose = w.Pose(i);
                    ushort id = Read<UnitIdentity>(w, i).UnitId;
                    Assert.IsTrue(w.Catalog.TryGetById(id, out var def));
                    var expected = continuous ? pose.BottomY(def.Space) + UnitGeometryCatalog.StrategicPort(id).y
                        : pose.TopY(def.Space) + .1f;
                    Assert.AreEqual(expected, shot.Origin.y, .00003f);
                    Assert.AreEqual(pose.Position, shot.Origin.xz);
                    Assert.AreEqual(i == 1 ? 6 : 12, shot.AimDuration);
                    Assert.Less(math.distance(shot.PositionAt(shot.AimDuration).xz, shot.AimPosition), .001f);
                }
            }
        }

        [Test]
        public void SiloProductionSeparatesUpkeepFromAmmoAndFiresDuringMassStallWhilePowerLossPausesAll()
        {
            using var w = Scenario(new ushort[] { 175, 162, 163 }, new ushort[] { 175 });
            w.Place(w.Units[1], 18, 22);
            Command(w, 1, ProduceMissile, seat: 4);
            w.StepEconomy();
            Assert.That(Silo(w).ProducingMissile, Is.False);
            Assert.That(w.Economy[0].EnergySpent, Is.EqualTo(72f / 30).Within(.0001));
            Command(w, 1, ProduceMissile);
            Command(w, 2, ProduceMissile);
            w.StepEconomy();
            Assert.That(Silo(w).CompletedSeconds, Is.EqualTo(1d / 30).Within(1e-9));
            Assert.That(Silo(w).InvestedMass, Is.EqualTo(600f / 1350).Within(.0001));
            Assert.That(Silo(w, 2).InvestedEnergy, Is.EqualTo(8).Within(.0001));
            Assert.That(w.Economy[0].EnergySpent, Is.EqualTo((72 + 48 + 240) / 30f).Within(.0001));
            Command(w, 2, CancelProduction);
            Command(w, 1, PauseStrategicWork, sequence: 2);
            Command(w, 1, ProduceMissile, sequence: 1);
            float balance = w.Economy[0].MassStored;
            w.StepEconomy();
            Assert.That(Silo(w, 2).InvestedMass, Is.Zero);
            Assert.That(w.Economy[0].MassStored, Is.LessThan(balance + .1f));
            Assert.That(Silo(w).Paused, Is.True);
            var saved = Silo(w).CompletedSeconds;
            Stock(w, 1000, 0, energyStall: true);
            Command(w, 1, ProduceMissile);
            w.StepEconomy();
            Assert.That(Silo(w).CompletedSeconds, Is.EqualTo(saved));
            Assert.That(Read<EnergyConsumer>(w, 1).PoweredSeconds, Is.Zero);
            Stock(w, 1000, 3000, energyStall: true);
            Command(w, 1, ProduceMissile, resume: true);
            w.StepEconomy();
            Assert.That(Silo(w).CompletedSeconds, Is.GreaterThan(saved));
            Assert.That(Silo(w).ResumeRequested, Is.False);
            Set(w, 1, new EnergyConsumer { Paused = true });
            saved = Silo(w).CompletedSeconds;
            w.StepEconomy();
            Assert.That(Silo(w).CompletedSeconds, Is.EqualTo(saved));
            Set(w, 1, new EnergyConsumer());
            Stock(w, 1000, 10000);
            w.StepEconomy(1347);
            Assert.That(Silo(w).LoadedMissiles, Is.Zero);
            Assert.That(Silo(w).InvestedEnergy, Is.EqualTo(2160 - 1.6).Within(.001));
            w.StepEconomy();
            Assert.That(Silo(w).LoadedMissiles, Is.EqualTo(1));
            Assert.That(Silo(w).CompletedSeconds, Is.Zero);
            Stock(w, 1000, 0, energyStall: true);
            Command(w, 1, LaunchMissile, new float2(138, 22));
            w.StepEconomy();
            Assert.That(Silo(w).LoadedMissiles, Is.EqualTo(1));
            Stock(w, 0, 1000, massStall: true);
            Command(w, 2, ProduceMissile);
            Command(w, 1, LaunchMissile, new float2(139, 22));
            Command(w, 1, LaunchMissile, new float2(float.NaN), sequence: 1);
            Command(w, 1, LaunchMissile, new float2(-1, 22), sequence: 2);
            w.StepEconomy();
            Assert.That(Shots(w).Length, Is.Zero);
            Command(w, 1, LaunchMissile, new float2(138, 22));
            Command(w, 1, LaunchMissile, new float2(30, 22), sequence: 1);
            w.StepEconomy();
            Assert.That(w.Economy[0].MassStalled, Is.True);
            Assert.That(Silo(w, 2).CompletedSeconds, Is.Zero);
            Assert.That(w.Economy[0].EnergySpent, Is.EqualTo(72f / 30).Within(.0001));
            Assert.That(Silo(w).LoadedMissiles, Is.Zero);
            Assert.That(Shots(w).Length, Is.EqualTo(1));
            Assert.That(Shots(w)[0].AimPosition, Is.EqualTo(new float2(138, 22)));
            Assert.That(Read<AtlasStrategicApertureState>(w, 1).LastLaunchTick, Is.EqualTo(w.State.Tick));
        }

        [Test]
        public void TacticalAndStrategicMissilesHitSurfaceCoordinatesRespectShieldsAndNeverSplashAirOrSub()
        {
            foreach (bool nuclear in new[] { false, true })
            {
                using var w = Scenario(new ushort[] { 175, nuclear ? (ushort)163 : (ushort)162, 109 },
                    new ushort[] { 175, 106, 143, 130, 104, 166 });
                w.Place(w.Units[1], 22, 22);
                var target = new float2(102, nuclear ? 74 : 22);
                int victim = nuclear ? 5 : 4;
                w.Place(w.Units[victim], 105, target.y);
                w.Place(w.Units[2], 100, target.y);
                w.Place(w.Units[6], 102, target.y);
                w.Place(w.Units[7], 102, 74);
                w.Place(w.Units[8], 152, 34);
                Set(w, victim, new Health { Current = 30000 });
                float friend = Hp(w, 2), air = Hp(w, 6), submerged = Hp(w, 7);
                Set(w, 1, new AtlasMissileSiloState { LoadedMissiles = 1 });
                Command(w, 1, LaunchMissile, target);
                w.StepEconomy();
                var shot = Shots(w)[0];
                Assert.That(shot.StrategicTier, Is.EqualTo(nuclear ? StrategicMissileTier.Strategic : StrategicMissileTier.Tactical));
                Assert.That(shot.GroundSplashOnly || shot.Waterborne || shot.AnonymousAim, Is.False);
                Assert.That(shot.AimDuration, Is.EqualTo(nuclear ? 12 : 6));
                Assert.That(shot.Gravity, Is.EqualTo(nuclear ? 10 : 12));
                Assert.That(shot.SplashRadius, Is.EqualTo(nuclear ? 14 : 5));
                Assert.That(math.distance(shot.PositionAt(shot.AimDuration).xz, target), Is.LessThan(.001f));
                Assert.That(MapQuery.TryGetSurfaceHeight(ref w.Map, target, out float height));
                Assert.That(shot.PositionAt(shot.AimDuration).y, Is.EqualTo(math.max(height, w.Map.WaterY)).Within(.001));
                w.Kill(1);
                w.Step((int)shot.AimDuration * 30);
                Assert.That(Hp(w, victim), Is.EqualTo(30000 - (nuclear ? 21600 : 3600)));
                Assert.That(Hp(w, 2), Is.EqualTo(friend));
                Assert.That(Hp(w, 6), Is.EqualTo(air));
                Assert.That(Hp(w, 7), Is.EqualTo(submerged));
                Assert.That(Shots(w).Length, Is.Zero);
            }

            using var shieldWorld = Scenario(new ushort[] { 175, 163 }, new ushort[] { 175, 166, 111 });
            shieldWorld.Place(shieldWorld.Units[3], 102, 22);
            shieldWorld.Place(shieldWorld.Units[4], 105, 22);
            var shield = Read<EnergyShield>(shieldWorld, 3);
            shield.Current = 1;
            shield.RechargeRate = 0;
            Set(shieldWorld, 3, shield);
            Set(shieldWorld, 1, new AtlasMissileSiloState { LoadedMissiles = 1 });
            Command(shieldWorld, 1, LaunchMissile, new float2(102, 22));
            float hp = Hp(shieldWorld, 4);
            shieldWorld.StepEconomy();
            shieldWorld.Step(360);
            Assert.That(Read<EnergyShield>(shieldWorld, 3).Current, Is.Zero);
            Assert.That(Hp(shieldWorld, 4), Is.EqualTo(hp));
        }

        static void Incoming(CombatTestWorld w, uint id, StrategicMissileTier tier, float x, float speed = 0, float vertical = 0)
        {
            Shots(w).Add(new Projectile
            {
                ShotId = id, SourceId = Id(w, 1), SourceSeat = 0, Team = 0, LaunchTick = w.State.Tick + 1,
                StrategicTier = tier, Origin = new float3(x, 20, 22), Velocity = new float3(speed, vertical, 0),
                Lifetime = 2, Damage = 21600, SplashRadius = 14, TargetDomains = CombatDomainMask.Land
            });
        }

        [Test]
        public void TieredMissileDefenseInterceptsDeterministicallyProtectsAlliesAndPausesCooldownWithoutPower()
        {
            using var w = Scenario(new ushort[] { 175, 162 }, new ushort[] { 175, 164, 164, 165, 166 }, true);
            // 两座战术反导设施等距保护另一席的坦克，战略反导设施暂时关闭。
            w.Place(w.Units[4], 104, 18);
            w.Place(w.Units[5], 104, 26);
            w.Place(w.Units[6], 124, 22);
            w.Place(w.Units[7], 100, 22);
            w.Place(w.Units[9], 102, 22);
            Set(w, 6, new EnergyConsumer { Paused = true });
            float hp = Hp(w, 9), shield = Read<EnergyShield>(w, 7).Current;
            w.Manager.AddBuffer<CombatSample>(w.Match);
            Incoming(w, 3, StrategicMissileTier.Strategic, 102);
            Incoming(w, 2, StrategicMissileTier.None, 102);
            Incoming(w, 1, StrategicMissileTier.Tactical, 102, vertical: -600);
            w.StepEconomy();
            Assert.That(Shots(w).Length, Is.EqualTo(2));
            Assert.That(Defense(w, 4).InterceptCount, Is.EqualTo(1));
            Assert.That(Defense(w, 4).CooldownRemaining, Is.EqualTo(18));
            Assert.That(Defense(w, 5).InterceptCount, Is.Zero);
            var end = w.Manager.GetBuffer<ProjectileEnd>(w.Match)[0];
            Assert.That(end.Impact, Is.EqualTo(ProjectileImpact.AntiMissile));
            Assert.That(end.Target, Is.EqualTo(Id(w, 4)));
            Assert.That(end.Shot, Is.EqualTo(1));
            int interceptions = 0;
            foreach (var sample in w.Manager.GetBuffer<CombatSample>(w.Match, true))
            {
                if (sample.Round.ShotId != 1) continue;
                interceptions++;
                Assert.That(sample.Collision, Is.EqualTo(ProjectileImpact.AntiMissile));
                Assert.That(sample.Point, Is.EqualTo(end.Point));
            }
            Assert.That(interceptions, Is.EqualTo(1));
            Assert.That(Read<AtlasStrategicApertureState>(w, 4).LastInterceptTick, Is.EqualTo(w.State.Tick));
            Set(w, 4, new EnergyConsumer { Paused = true });
            Set(w, 6, new EnergyConsumer());
            w.StepEconomy();
            Assert.That(Defense(w, 4).CooldownRemaining, Is.EqualTo(18));
            Assert.That(Defense(w, 6).CooldownRemaining, Is.EqualTo(36));
            Assert.That(Shots(w).Length, Is.EqualTo(1));
            Assert.That(Shots(w)[0].ShotId, Is.EqualTo(2));
            Assert.That(Hp(w, 9), Is.EqualTo(hp));
            Assert.That(Read<EnergyShield>(w, 7).Current, Is.EqualTo(shield));
            Set(w, 4, new EnergyConsumer());
            var economies = w.Economy;
            var defenderSeat = economies[2];
            defenderSeat.EnergyStored = 0;
            defenderSeat.EnergyStalled = true;
            economies[2] = defenderSeat;
            w.StepEconomy();
            Assert.That(Defense(w, 4).CooldownRemaining, Is.EqualTo(18));
            Assert.That(Defense(w, 6).CooldownRemaining, Is.EqualTo(36));
            defenderSeat.EnergyStored = 1000;
            defenderSeat.EnergyStalled = false;
            economies = w.Economy;
            economies[2] = defenderSeat;
            w.StepEconomy();
            Assert.That(Defense(w, 4).CooldownRemaining, Is.EqualTo(18 - 1f / 30).Within(.0001));
            Assert.That(Defense(w, 6).CooldownRemaining, Is.EqualTo(36 - 1f / 30).Within(.0001));

            // 只剩战略反导设施可用。入圈早的优先，同刻入圈再看弹号，数组顺序相反。
            Shots(w).Clear();
            Set(w, 6, new AtlasMissileDefenseState());
            Set(w, 5, new EnergyConsumer { Paused = true });
            Set(w, 6, new EnergyConsumer { PoweredSeconds = .005f });
            Incoming(w, 8, StrategicMissileTier.Tactical, 67, 60);
            Incoming(w, 7, StrategicMissileTier.Tactical, 67, 60);
            Incoming(w, 4, StrategicMissileTier.Strategic, 66.5f, 60);
            w.Step();
            Assert.That(Shots(w).Length, Is.EqualTo(3));
            Shots(w).Clear();
            Incoming(w, 8, StrategicMissileTier.Tactical, 67, 60);
            Incoming(w, 7, StrategicMissileTier.Tactical, 67, 60);
            Incoming(w, 4, StrategicMissileTier.Strategic, 66.5f, 60);
            w.StepEconomy();
            var trace = w.Manager.GetBuffer<ProjectileEvidence>(w.Match);
            Assert.That(trace.Length, Is.EqualTo(1));
            Assert.That(trace[0].Kind, Is.EqualTo(ProjectileEvent.Intercepted));
            Assert.That(trace[0].Impact, Is.EqualTo(ProjectileImpact.AntiMissile));
            Assert.That(trace[0].Shot, Is.EqualTo(7));
            Assert.That(trace[0].Point.x, Is.EqualTo(68).Within(.001));
            Assert.That(trace[0].Damage, Is.Zero);
        }

        [Test]
        public void NuclearSubmarineRefitRequiresTierThreeNavalPausesOnMoveAndSeparatesTorpedoLaunch()
        {
            using var w = Scenario(new ushort[] { 175, 120, 108 }, new ushort[] { 175, 143 });
            w.Place(w.Units[1], 42, 66);
            w.Place(w.Units[4], 166, 82);
            var pose = w.Pose(1);
            pose.HeadingRadians = 0;
            Set(w, 1, pose);
            var factory = new UniversalFactoryState { BaseTier = TechTier.T3, ActiveModule = FactoryModuleKind.Naval };
            Set(w, 2, factory);
            Command(w, 1, StartSubRefit);
            Command(w, 1, ProduceMissile);
            w.StepEconomy();
            Assert.That(Sub(w).Refitting || Sub(w).ProducingMissile, Is.False);
            var identity = Read<UnitIdentity>(w, 2);
            identity.Tier = TechTier.T3;
            Set(w, 2, identity);
            var retool = factory;
            retool.RetoolTicksRemaining = 3;
            Set(w, 2, retool);
            Command(w, 1, StartSubRefit);
            w.StepEconomy();
            Assert.That(Sub(w).Refitting, Is.False);
            Set(w, 2, factory);
            Command(w, 1, StartSubRefit);
            w.StepEconomy();
            Assert.That(Sub(w).RefitInvestedMass, Is.EqualTo(12420f / 4050).Within(.0001));
            double saved = Sub(w).RefitCompletedSeconds;
            Set(w, 2, new UniversalFactoryState { BaseTier = TechTier.T3, ActiveModule = FactoryModuleKind.Land });
            w.StepEconomy();
            Assert.That(Sub(w).RefitPaused, Is.True);
            Assert.That(Sub(w).RefitCompletedSeconds, Is.EqualTo(saved));
            Set(w, 2, factory);
            Command(w, 1, StartSubRefit);
            w.StepEconomy();
            Assert.That(Sub(w).RefitCompletedSeconds, Is.GreaterThan(saved));
            var move = new LandOrder { HasGoal = true, GoalCell = new int2(10, 21) };
            Set(w, 1, move);
            saved = Sub(w).RefitCompletedSeconds;
            w.StepEconomy();
            Assert.That(Sub(w).RefitPaused, Is.True);
            Assert.That(Sub(w).RefitCompletedSeconds, Is.EqualTo(saved));
            Assert.That(w.Pose(1).Position.y, Is.GreaterThan(66));
            Set(w, 1, new LandOrder());
            Command(w, 1, CancelSubRefit);
            w.StepEconomy();
            Assert.That(Sub(w).RefitInvestedMass, Is.Zero);
            Assert.That(Sub(w).Refitting, Is.False);

            // 从最后两刻核对尾款和永久资格，避免为两个临界点模拟数千个空闲刻。
            Set(w, 1, new AtlasSubmarineStrategicState
            {
                Refitting = true, RefitCompletedSeconds = 135 - 2d / 30,
                RefitInvestedMass = 12420 - 2 * 12420f / 4050, RefitInvestedEnergy = 41400 - 2 * 41400f / 4050
            });
            w.Place(w.Units[4], 42, 82);
            w.StepEconomy();
            Assert.That(Sub(w).RefitUnlocked, Is.False);
            Assert.That(Read<WeaponState>(w, 1).ShotCount, Is.Zero);
            w.Place(w.Units[4], 166, 82);
            w.StepEconomy();
            Assert.That(Sub(w).RefitUnlocked, Is.True);
            Assert.That(Sub(w).RefitInvestedEnergy, Is.EqualTo(41400));
            Assert.That(Sub(w).RefitProgress, Is.EqualTo(1));
            w.Kill(2);
            Command(w, 1, ProduceMissile);
            w.StepEconomy();
            Assert.That(Sub(w).InvestedMass, Is.EqualTo(10800f / 4500).Within(.0001));
            Set(w, 1, move);
            w.StepEconomy();
            Assert.That(Sub(w).ProductionPaused, Is.True);
            Assert.That(Sub(w).CompletedSeconds, Is.EqualTo(1d / 30).Within(1e-9));
            Set(w, 1, new LandOrder());
            Command(w, 1, CancelProduction);
            w.StepEconomy();
            var sub = Sub(w);
            Assert.That(sub.RefitUnlocked, Is.True);
            Assert.That(sub.InvestedEnergy, Is.Zero);
            sub.ProducingMissile = true;
            sub.CompletedSeconds = 150 - 2d / 30;
            sub.InvestedMass = 10800 - 4.8f;
            sub.InvestedEnergy = 36000 - 16;
            Set(w, 1, sub);
            w.Place(w.Units[4], 42, 82);
            w.StepEconomy();
            Assert.That(Read<WeaponState>(w, 1).ShotCount, Is.Zero);
            var target = new float2(122, 22);
            Command(w, 1, LaunchMissile, target);
            w.StepEconomy();
            Assert.That(Sub(w).LastStrategicLaunchTick, Is.EqualTo(w.State.Tick));
            Assert.That(Sub(w).LoadedMissiles, Is.Zero);
            Assert.That(Shots(w).Length, Is.EqualTo(1));
            Assert.That(Shots(w)[0].Origin.y, Is.EqualTo(w.Map.WaterY + .1f));
            Assert.That(Shots(w)[0].StrategicTier, Is.EqualTo(StrategicMissileTier.Strategic));
            Assert.That(Read<WeaponState>(w, 1).ShotCount, Is.Zero);
            w.StepEconomy();
            Assert.That(Read<WeaponState>(w, 1).LastFireTick, Is.EqualTo(w.State.Tick));
            sub = Sub(w);
            sub.LoadedMissiles = 1;
            Set(w, 1, sub);
            Set(w, 1, move);
            Command(w, 1, LaunchMissile, target);
            w.StepEconomy();
            Assert.That(Sub(w).LoadedMissiles, Is.EqualTo(1));
            Set(w, 1, new LandOrder());
            Command(w, 1, LaunchMissile, target);
            w.StepEconomy();
            Assert.That(Sub(w).LoadedMissiles, Is.EqualTo(1));
            Set(w, 1, new EnergyConsumer { Paused = true });
            Command(w, 1, LaunchMissile, w.Pose(1).Position);
            w.StepEconomy();
            Assert.That(Sub(w).LoadedMissiles, Is.Zero);
            Assert.That(Sub(w).LastStrategicLaunchTick, Is.EqualTo(w.State.Tick));
        }

        [Test]
        public void StrategicStatesRespectTeamIntelBoundaryAndZeroFogLeak()
        {
            using var w = Scenario(new ushort[] { 175, 163, 120 }, new ushort[] { 175, 165, 165 });
            w.Place(w.Units[1], 22, 22);
            w.Place(w.Units[2], 22, 66);
            w.Place(w.Units[4], 70, 22);
            w.Place(w.Units[5], 66, 38);
            Set(w, 1, new AtlasMissileSiloState { LoadedMissiles = 1, HasPendingTarget = true });
            Set(w, 2, new AtlasSubmarineStrategicState { RefitUnlocked = true, LoadedMissiles = 1 });
            Set(w, 4, new AtlasMissileDefenseState { CooldownRemaining = 3 });
            var visible = new IntelEcho { Mask = IntelMask.Optical };
            Set(w, 1, new TeamIntel { Team1 = visible });
            Set(w, 2, new TeamIntel { Team1 = visible });
            Set(w, 4, new TeamIntel { Team0 = visible });
            Assert.That(AtlasIntelBoundary.TryInspectMissileSilo(w.Manager, w.Units[1], 0, out var silo));
            Assert.That(silo.LoadedMissiles, Is.EqualTo(1));
            Assert.That(AtlasIntelBoundary.TryInspectMissileSilo(w.Manager, w.Units[1], 1, out silo), Is.False);
            Assert.That(silo, Is.EqualTo(default(AtlasMissileSiloState)));
            Assert.That(AtlasIntelBoundary.TryInspectSubmarineStrategic(w.Manager, w.Units[2], 0, out var sub));
            Assert.That(sub.RefitUnlocked, Is.True);
            Assert.That(AtlasIntelBoundary.TryInspectSubmarineStrategic(w.Manager, w.Units[2], 1, out sub), Is.False);
            Assert.That(sub, Is.EqualTo(default(AtlasSubmarineStrategicState)));
            Assert.That(AtlasIntelBoundary.TryInspectMissileDefense(w.Manager, w.Units[4], 1, out var defense));
            Assert.That(defense.CooldownRemaining, Is.EqualTo(3));
            Assert.That(AtlasIntelBoundary.TryInspectMissileDefense(w.Manager, w.Units[4], 0, out defense), Is.False);
            Assert.That(defense, Is.EqualTo(default(AtlasMissileDefenseState)));
            Set(w, 4, new AtlasMissileDefenseState());
            w.StepEconomy();
            Assert.That(Read<TeamIntel>(w, 1).Team1.Mask, Is.EqualTo(IntelMask.None));
            Assert.That(Read<TeamIntel>(w, 2).Team1.Mask, Is.EqualTo(IntelMask.None));
            Command(w, 2, LaunchMissile, new float2(90, 22));
            Command(w, 1, LaunchMissile, new float2(90, 22));
            w.StepEconomy();
            Assert.That(Shots(w).Length, Is.Zero);
            Assert.That(Defense(w, 4).InterceptCount + Defense(w, 5).InterceptCount, Is.EqualTo(2));
            Assert.That(Silo(w).HasPendingTarget, Is.False);
            Assert.That(Read<TeamIntel>(w, 1).Team1.Mask, Is.EqualTo(IntelMask.None));
            Assert.That(Read<TeamIntel>(w, 2).Team1.Mask, Is.EqualTo(IntelMask.None));
            var trace = w.Manager.GetBuffer<ProjectileEvidence>(w.Match);
            Assert.That(trace.Length, Is.EqualTo(4));
            Assert.That(trace[0].Source, Is.EqualTo(Id(w, 1)));
            Assert.That(trace[1].Source, Is.EqualTo(Id(w, 2)));
            Assert.That(trace[0].Contact, Is.EqualTo(IntelMask.None));
            Assert.That(trace[1].Contact, Is.EqualTo(IntelMask.None));
            Assert.That(w.Manager.GetBuffer<AtlasStrategicCommand>(w.Match).Length, Is.Zero);
        }
    }
}
