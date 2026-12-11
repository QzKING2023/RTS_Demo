using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Editor;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static RtsDemo.Core.CombatDomain;
using static RtsDemo.Core.TacticalRole;
using static RtsDemo.Core.TechTier;
using Object = UnityEngine.Object;

namespace RtsDemo.Tests
{
    public class LatticeRosterAndPresentationTests
    {
        private static readonly (string name, CombatDomain domain, TacticalRole role, TechTier tier, string flags)[] Rows =
        {
            ("Prime Core",Land,DirectFrontline,Experimental,"BSC"), ("Prism",Land,ReconSensor,T1,"HB"),
            ("Tangent",SeaSurface,MobileRaid,T2,"HB"), ("Vector",Submerged,AntiSub,T3,"B"),
            ("Apex",Air,AAInterceptor,T2,"B"), ("Engineer",Land,DirectFrontline,T1,"H"),
            ("Mass Extractor",Land,DirectFrontline,T1,"S"), ("War-Gate",Land,DirectFrontline,T1,"S"),
            ("Generator",Land,DirectFrontline,T1,"S"), ("Shield Generator",Land,DirectFrontline,T1,"S"),
            ("Sub-Core",Land,DirectFrontline,T2,"S"), ("Colonizer Pod",Land,DirectFrontline,T2,"H"),
            ("Lattice Relay",Land,DirectFrontline,T1,"S"), ("Dart",Land,DirectFrontline,T1,"HB"),
            ("Secant",Land,IndirectArtillery,T2,"HB"), ("Fracture",Land,HeavyBreacher,T3,"HB"),
            ("Tesseract",Land,HeavyBreacher,Experimental,"HB")
        };

        [Test]
        public void CatalogMatchesEveryRowAndBakesIdenticallyAfterReversal()
        {
            var asset = UnitRosterFactory.CreateDefaultCatalog();
            try
            {
                using var original = UnitCatalogBlob.Create(asset,Allocator.Persistent);
                Array.Reverse(asset.Definitions);
                using var reversed = UnitCatalogBlob.Create(asset,Allocator.Persistent);
                var combat = new List<UnitIdentity>();
                var lattice = Enumerable.Range(0,original.Value.Count).Select(i => original.Value.GetByIndex(i))
                    .Where(d => d.Identity.Faction == Faction.Lattice).ToArray();
                Assert.That(lattice.Length,Is.EqualTo(Rows.Length));
                for (int i = 0; i < Rows.Length; i++)
                {
                    var row = Rows[i];
                    var def = lattice[i];
                    var id = def.Identity;
                    Assert.That(id.UnitId,Is.EqualTo(201+i));
                    Assert.That(reversed.Value.GetByIndex(id.CatalogIndex),Is.EqualTo(def));
                    Assert.That(def.DisplayName.ToString(),Is.EqualTo(row.name));
                    Assert.That((id.Domain,id.Role,id.Tier),Is.EqualTo((row.domain,row.role,row.tier)));
                    Assert.That(id.IsCommandCore,Is.EqualTo(row.flags.Contains("C")));
                    Assert.That(id.IsStructure,Is.EqualTo(row.flags.Contains("S")));
                    Assert.That(id.Hover,Is.EqualTo(row.flags.Contains("H")));
                    Assert.That(def.Weapon.Mode,Is.EqualTo(row.flags.Contains("B") ? WeaponMode.Beam : WeaponMode.None));
                    Assert.That(id.IsUniversalFactory,Is.False);
                    if (!id.IsStructure && def.Weapon.Mode == WeaponMode.Beam) combat.Add(id);
                }
                Assert.That(combat.Select(i => i.Domain).Distinct(),Is.EquivalentTo(Enum.GetValues(typeof(CombatDomain))));
                Assert.That(combat.Select(i => i.Role).Distinct(),Is.EquivalentTo(Enum.GetValues(typeof(TacticalRole))));
                Assert.That(combat.Select(i => i.Tier).Distinct(),Is.EquivalentTo(Enum.GetValues(typeof(TechTier))));
            }
            finally { UnitVisualTestWorld.DestroyCatalog(asset); }
        }

        [Test]
        public void RepeatedCatalogSyncPreservesSerializedBytesAndSubassetIds()
        {
            const string path = "Assets/RtsDemo/Units/DefaultUnitCatalog.asset";
            SpectatorSceneSetup.SyncDefaultCatalog();
            var bytes = File.ReadAllBytes(path);
            var ids = FileIds();
            SpectatorSceneSetup.SyncDefaultCatalog();
            Assert.That(File.ReadAllBytes(path),Is.EqualTo(bytes));
            Assert.That(FileIds(),Is.EqualTo(ids));
            var saved = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>(path);
            var factory = UnitRosterFactory.CreateDefaultCatalog();
            try
            {
                using var disk = UnitCatalogBlob.Create(saved,Allocator.Persistent);
                using var expected = UnitCatalogBlob.Create(factory,Allocator.Persistent);
                Assert.That(disk.Value.Count,Is.EqualTo(expected.Value.Count));
                for (int i = 0; i < expected.Value.Count; i++)
                    Assert.That(disk.Value.GetByIndex(i),Is.EqualTo(expected.Value.GetByIndex(i)));
            }
            finally { UnitVisualTestWorld.DestroyCatalog(factory); }

            long[] FileIds() => AssetDatabase.LoadAllAssetsAtPath(path).OfType<UnitDefinitionAsset>()
                .OrderBy(a => a.UnitId).Select(a =>
                {
                    Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(a,out string _,out long local),Is.True);
                    return local;
                }).ToArray();
        }

        [Test]
        public void MonochromeCrystalGeometryHasDistinctProfilesAndAnOpenGate()
        {
            using var f = new UnitVisualTestWorld();
            var profiles = new HashSet<string>();
            foreach (ushort id in new ushort[] {201,211,213,208,202,205})
            {
                var unit = f.Spawn(id,0,default,0);
                var layer = f.Manager.GetComponentData<UnitLayerLinks>(unit).ChassisEntity;
                var mesh = f.MeshLibrary.RenderMeshes.GetMesh(f.Manager.GetComponentData<MaterialMeshInfo>(layer));
                float radius = f.GetDefinition(id).ChassisRadius;
                var vertices = mesh.vertices;
                var triangles = mesh.triangles;
                // Rasterize the triangles in world units, discarding every vertex color.
                var mask = new char[81*81];
                for (int i = 0; i < mask.Length; i++)
                {
                    var pt = new Vector2((i%81-40)*.05f,(i/81-40)*.05f);
                    bool inside = false;
                    for (int j = 0; !inside && j < triangles.Length; j += 3)
                    {
                        Vector2 Vertex(int k) { var v = vertices[triangles[j+k]]; return new Vector2(v.x,v.z)*radius; }
                        var a = Vertex(0); var b = Vertex(1); var c = Vertex(2);
                        float Cross(Vector2 u,Vector2 v) => u.x*v.y-u.y*v.x;
                        float x = Cross(b-a,pt-a), y = Cross(c-b,pt-b), z = Cross(a-c,pt-c);
                        inside = Mathf.Abs(Cross(b-a,c-a)) > .000001f &&
                            ((x >= 0 && y >= 0 && z >= 0) || (x <= 0 && y <= 0 && z <= 0));
                    }
                    mask[i] = inside ? '#' : '.';
                }
                Assert.That(profiles.Add(new string(mask)),Is.True,id.ToString());
                Assert.That(mask[40*81+40],Is.EqualTo(id == 208 ? '.' : '#'));
                int tip = Array.FindLastIndex(mask,p => p == '#')/81;
                Assert.That(mask.Skip(tip*81).Take(81).Count(p => p == '#'),Is.LessThan(6));
            }
        }

        [Test]
        public void ReconnectionRestoresSeatFacets()
        {
            using var f = new UnitVisualTestWorld();
            var unit = f.Spawn(208,2,default,0);
            var layer = f.Manager.GetComponentData<UnitLayerLinks>(unit).ChassisEntity;
            f.Manager.AddComponentData(unit,new LatticeConnection { Hops = -1 });
            f.Update();
            Assert.That(f.Manager.GetComponentData<UnitVisualParams>(layer).Value.y,Is.EqualTo(1));
            Assert.That(f.Manager.GetComponentData<UnitSeatColor>(layer).Value,Is.EqualTo(new float4(71,85,105,255)/255f));
            f.Manager.SetComponentData(unit,new LatticeConnection { Hops = 1 });
            f.Update();
            Assert.That(f.Manager.GetComponentData<UnitVisualParams>(layer).Value.y,Is.Zero);
            Assert.That(f.Manager.GetComponentData<UnitSeatColor>(layer).Value,Is.EqualTo(UnitSeatColor.FromSeat(2).Value));
        }

        // A separate camera per capture isolates frame-scoped Graphics.RenderMesh submissions
        // even when several snapshots are taken during the same Editor frame.
        private sealed class OverlayWorld : IDisposable
        {
            public readonly World World = new World("Lattice overlay capture");
            public EntityManager Manager => World.EntityManager;
            public readonly Entity Match, A, B, Zoom;
            public readonly LatticeOverlaySystem Overlay;
            private readonly Material material;
            private readonly EconomyVisualMeshLibrary meshes;
            public static readonly Vector3 Origin = new Vector3(1000,0,1000);

            public OverlayWorld()
            {
                material = new Material(Shader.Find(SpectatorBootstrap.UnitShaderName));
                meshes = new EconomyVisualMeshLibrary(material);
                Overlay = World.GetOrCreateSystemManaged<LatticeOverlaySystem>();
                Match = Manager.CreateEntity(typeof(MatchState));
                Manager.AddBuffer<LatticeLink>(Match);
                Manager.AddBuffer<LaserLance>(Match);
                Zoom = Manager.CreateEntity(typeof(StrategicZoomSingleton));
                SetZoom(.42f);
                A = Node(1,-6,-1.7f);
                B = Node(2,6,1.7f);
            }

            private Entity Node(uint id,float x,float z)
            {
                var e = Manager.CreateEntity(typeof(SimId),typeof(UnitSeatTeam),typeof(UnitPose),typeof(Health),typeof(TeamIntel));
                Manager.SetComponentData(e,new SimId { Value = id });
                Manager.SetComponentData(e,new Health { Current = 1 });
                Manager.SetComponentData(e,new UnitPose { Position = new float2(Origin.x+x,Origin.z+z) });
                return e;
            }

            public void SetZoom(float value) => Manager.SetComponentData(Zoom,new StrategicZoomSingleton
            {
                OrthographicSize = 8, ZoomPercent = value,
                DiegeticBadgesVisible = (byte)(StrategicZoomMath.ComputeWeights(value).DiegeticBadgesVisible ? 1 : 0)
            });

            public Color32[] Capture(int height)
            {
                var go = new GameObject("Lattice test camera");
                var camera = go.AddComponent<Camera>();
                var rt = new RenderTexture(height,height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);
                var pixels = new Texture2D(height,height,TextureFormat.RGBA32,false,true);
                var previous = RenderTexture.active;
                try
                {
                    camera.enabled = false;
                    camera.orthographic = true;
                    camera.orthographicSize = 8;
                    camera.aspect = 1;
                    camera.allowHDR = camera.allowMSAA = false;
                    camera.clearFlags = CameraClearFlags.SolidColor;
                    camera.backgroundColor = Color.black;
                    camera.farClipPlane = 24;
                    camera.transform.SetPositionAndRotation(Origin+Vector3.up*16,Quaternion.Euler(90,0,0));
                    rt.Create();
                    camera.targetTexture = rt;
                    Overlay.Bind(Match,new LatticeOverlayRenderer { Library = meshes, Camera = camera });
                    Overlay.Update();
                    RenderPipeline.SubmitRenderRequest(camera,new RenderPipeline.StandardRequest { destination = rt });
                    RenderTexture.active = rt;
                    pixels.ReadPixels(new Rect(0,0,height,height),0,0);
                    return pixels.GetPixels32();
                }
                finally
                {
                    RenderTexture.active = previous;
                    camera.targetTexture = null;
                    Object.DestroyImmediate(go);
                    Object.DestroyImmediate(rt);
                    Object.DestroyImmediate(pixels);
                }
            }

            public void Dispose()
            {
                World.Dispose();
                meshes.Dispose();
                Object.DestroyImmediate(material);
            }
        }

        private static void RequireGraphics()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Camera readback requires a graphics device.");
        }

        private static bool Lit(Color32 c) => c.r+c.g+c.b > 12;

        [TestCase(128,1,3.2f,.88f)] [TestCase(256,1,3.2f,.88f)]
        [TestCase(128,2,2.4f,.68f)] [TestCase(256,2,2.4f,.68f)]
        [TestCase(128,3,1.6f,.48f)] [TestCase(256,3,1.6f,.48f)]
        public void DiagonalStripHasSpecifiedPixelWidthAndOpacity(int height,int hops,float width,float alpha)
        {
            RequireGraphics();
            using var f = new OverlayWorld();
            f.Manager.GetBuffer<LatticeLink>(f.Match).Add(new LatticeLink { FromId = 1,ToId = 2,Hops = hops });
            var pixels = f.Capture(height);
            float length = math.length(new float2(12,3.4f))*height/16;
            var lit = pixels.Where(Lit).ToArray();
            Assert.That(lit.Length/length,Is.EqualTo(width).Within(.16f));
            var peak = lit.OrderByDescending(c => c.r+c.g+c.b).First();
            var seat = Palette.GetColor(Palette.ForSeat(0));
            Assert.That(peak.r,Is.EqualTo(seat.r*alpha).Within(3));
            Assert.That(peak.g,Is.EqualTo(seat.g*alpha).Within(3));
            Assert.That(peak.b,Is.EqualTo(seat.b*alpha).Within(3));
        }

        [TestCase(-1,"\u2715 DISCONNECTED")] [TestCase(1,"1-HOP \u00b7 100% BP")]
        [TestCase(2,"2-HOP \u00b7 80% BP")] [TestCase(3,"3-HOP \u00b7 67% BP")]
        public void GroundBadgeAppearsOnlyAboveThreshold(int hops,string label)
        {
            RequireGraphics();
            using var f = new OverlayWorld();
            f.Manager.AddComponentData(f.B,new LatticeConnection { Hops = hops });
            foreach (float zoom in new[] { .419f,.42f,.421f })
            {
                f.SetZoom(zoom);
                Assert.That(f.Capture(256).Any(Lit),Is.EqualTo(zoom > .42f));
            }
            Assert.That(Resources.FindObjectsOfTypeAll<Mesh>().Any(m => m.name == "Factory glyph " + label),Is.True);
            f.Manager.DestroyEntity(f.B);
            Assert.That(f.Capture(256).Any(Lit),Is.False);
        }

        [Test]
        public void BothEndpointsNeedOpticalIntelAndSplitRemovesStrip()
        {
            RequireGraphics();
            using var f = new OverlayWorld();
            var observer = f.Manager.CreateEntity(typeof(IntelObserverSingleton));
            f.Manager.SetComponentData(observer,new IntelObserverSingleton { TeamIndex = 1 });
            f.Manager.GetBuffer<LatticeLink>(f.Match).Add(new LatticeLink { FromId = 1,ToId = 2,Hops = 1 });
            var known = new TeamIntel { Team1 = new IntelEcho { Mask = IntelMask.Optical } };
            f.Manager.SetComponentData(f.A,known);
            f.Manager.SetComponentData(f.B,new TeamIntel { Team1 = new IntelEcho { Mask = IntelMask.Radar } });
            Assert.That(f.Capture(128).Any(Lit),Is.False);
            f.Manager.SetComponentData(f.B,known);
            Assert.That(f.Capture(128).Any(Lit),Is.True);
            f.Manager.GetBuffer<LatticeLink>(f.Match).Clear();
            Assert.That(f.Capture(128).Any(Lit),Is.False);
        }

        [Test]
        public void LanceDrawsForExactlyThreeTicksAndMatchTeardownStopsDrawing()
        {
            RequireGraphics();
            using var f = new OverlayWorld();
            f.Manager.GetBuffer<LaserLance>(f.Match).Add(new LaserLance { Tick = 10, SourceId = 1,HitId = 2,
                Start = (float3)OverlayWorld.Origin-new float3(5,0,0),End = (float3)OverlayWorld.Origin+new float3(5,0,0) });
            for (uint tick = 10; tick <= 13; tick++)
            {
                f.Manager.SetComponentData(f.Match,new MatchState { Tick = tick });
                Assert.That(f.Capture(128).Any(Lit),Is.EqualTo(tick < 13));
            }
            f.Manager.SetComponentData(f.Match,new MatchState { Tick = 10 });
            f.Manager.DestroyEntity(f.Match);
            Assert.That(f.Capture(128).Any(Lit),Is.False);
        }
    }
}
