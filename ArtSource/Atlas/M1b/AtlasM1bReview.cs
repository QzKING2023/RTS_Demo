// Windows URP proof player only. Keep outside Assets when building the normal game.
// Studio objects are not simulated. The ordinary pass only observes a standard Atlas 1v1.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Presentation.UI;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;
using Form = RtsDemo.Presentation.AtlasBuildingStudy.CoreForm;
using Site = RtsDemo.Presentation.AtlasBuildingStudy.Site;
using Module = RtsDemo.Simulation.FactoryModuleKind;

[DefaultExecutionOrder(19000)]
public class AtlasM1bReview : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod]
    static void Run()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("M1B_STAGE"))) return;
        Application.runInBackground = true;
        Time.captureFramerate = 30;
        new GameObject("M1b Art Review").AddComponent<AtlasM1bReview>();
    }

    SpectatorBootstrap boot;
    Camera lens;
    StrategicZoomController zoom;
    SpectatorHudController hud;
    EntityManager Manager => boot.ActiveWorld.EntityManager;
    uint Tick => Manager.GetComponentData<MatchState>(boot.ActiveMatch).Tick;
    readonly WaitForEndOfFrame end = new();
    readonly List<UnitAppearance> placed = new();
    readonly List<AtlasBuildingStudy> studies = new();
    Vector3 ground, water, target, stage;
    Mesh slab, wheel;
    Material shade;
    float yaw, pitch, distance;
    Texture2D pixels, overlay;
    RenderTexture color, hudSurface;
    void Capture(bool withHud)
    {
        var saved = RenderTexture.active;
        try
        {
            RenderPipeline.SubmitRenderRequest(lens, new RenderPipeline.StandardRequest { destination = color });
            RenderTexture.active = color;
            pixels.ReadPixels(frame, 0, 0, false);
            if (!withHud) return;
            RenderTexture.active = hudSurface;
            overlay.ReadPixels(frame, 0, 0, false);
            var front = overlay.GetPixels32();
            var back = pixels.GetPixels32();
            int covered = 0;
            for (int i = 0; i < front.Length; i++)
            {
                var u=front[i];
                if (u.a==0) continue;
                covered++;
                // UI Toolkit's panel target carries premultiplied alpha. Combine in linear light.
                Color a = ((Color)u).linear;
                Color b = ((Color)back[i]).linear;
                Color value = (a+(1-a.a)*b).gamma;
                value.a=1;
                back[i]=value;
            }
            Trace("Panel pixels "+covered);
            if (covered>0 && covered<front.Length) pixels.SetPixels32(back);
        }
        finally { RenderTexture.active=saved; }
    }
    string path;
    Rect frame;
    const float Cell = 4f/3;
    Vector2 focus = new(144,34);
    void Pause(bool paused)
    {
        boot.PlaybackState.IsPaused = paused;
        boot.PlaybackState.ApplyTimeScale();
    }
    void Display(bool clean)
    {
        if (boot.PlaybackState.CleanView != clean) hud.ToggleCleanView();
    }
    void Update()
    {
        if (Time.realtimeSinceStartup > 1500) Application.Quit(2);
    }
    void LateUpdate()
    {
        if (distance <= 0) return;
        var rotation = Quaternion.Euler(pitch,yaw,0);
        lens.transform.SetPositionAndRotation(target - rotation * Vector3.forward * distance, rotation);
    }
    void FrameAt(Vector3 center, float range, float elevation, float angle=0)
    {
        target = center;
        distance = range;
        pitch = elevation;
        yaw = angle;
    }
    void Trace(string text) => File.AppendAllText(Path.Combine(path,"record.txt"), text + Environment.NewLine);
    IEnumerator Save(string name)
    {
        yield return null;
        yield return null;
        yield return end;
        Capture(!boot.PlaybackState.CleanView);
        File.WriteAllBytes(Path.Combine(path, name+".png"), pixels.EncodeToPNG());
        Trace($"{name}  tick={Tick}  pitch={lens.transform.eulerAngles.x:F2}  yaw={lens.transform.eulerAngles.y:F2}  fov={lens.fieldOfView:F1}");
        foreach (var m in placed)
        {
            var roles = string.Join(",",m.SeatRegions.Where(r=>r.enabled && r.gameObject.activeInHierarchy).Select(r=>r.name));
            Trace($"  Study {m.UnitId} {m.transform.position:F3} {m.Detail} {roles}");
        }
    }

    IEnumerator Start()
    {
        path = Environment.GetEnvironmentVariable("M1B_STAGE");
        string pass = Environment.GetEnvironmentVariable("M1B_PASS") ?? "all";
        Directory.CreateDirectory(path);
        yield return end;
        boot = FindAnyObjectByType<SpectatorBootstrap>();
        lens = Camera.main;
        zoom = lens.GetComponent<StrategicZoomController>();
        hud = FindAnyObjectByType<SpectatorHudController>();
        Pause(true);
        var config = MatchLaunchConfig.CreateDefault(4);
        for (int i=0; i<8; i++) config.SetSeatFaction(i, Faction.Atlas);
        config.Scenario = new ScenarioDeployment(ScenarioKind.Static, 16, new[]{1,0,0,0});
        boot.LaunchMatch(config);
        Display(true);
        zoom.InputBlocked = true;
        zoom.SetView(SpectatorView.Near,focus);
        pixels = new Texture2D(Screen.width,Screen.height,TextureFormat.RGB24,false);
        frame = new Rect(0,0,Screen.width,Screen.height);
        color = new RenderTexture(Screen.width,Screen.height,24);
        color.Create();
        lens.aspect=(float)Screen.width/Screen.height;
        if (pass != "movie")
        {
            hudSurface = new RenderTexture(Screen.width,Screen.height,24, RenderTextureFormat.ARGB32);
            hudSurface.Create();
            var panel=hud.GetComponent<PanelRenderer>();
            // Preserve the original visual tree on the active panel.
            panel.panelSettings.clearColor = true;
            panel.panelSettings.colorClearValue = Color.clear;
            panel.panelSettings.targetTexture=hudSurface;
            overlay=new Texture2D(Screen.width,Screen.height,TextureFormat.RGBA32,false);
        }
        Trace($"pass={pass} guid={Application.buildGUID} {Screen.width}x{Screen.height} {SystemInfo.graphicsDeviceType} {SystemInfo.graphicsDeviceName}");
        var map = config.BuildMap();
        ground = new Vector3(focus.x,map.Elevations.PlainsY,focus.y);
        water = AtlasBuildingStudy.WaterSite(map,6.1f);
        Trace($"Stage {ground} / sea {water}");
        using (var maps = Manager.CreateEntityQuery(typeof(MapBlueprintSingleton)))
        {
            var blob = maps.GetSingleton<MapBlueprintSingleton>().Blueprint;
            for (int x=-8; x<=8; x++)
            for (int z=-6; z<=6; z++)
                if (!MapQuery.TryGetSurfaceHeight(ref blob.Value,new float2(ground.x+x,ground.z+z),out float y)
                    || Mathf.Abs(y-ground.y)>.001f) throw new InvalidOperationException("Studio site is not flat.");
            for (int x=-6; x<=6; x++)
            for (int z=-6; z<=6; z++)
                if (!MapQuery.TryGetSurfaceHeight(ref blob.Value,new float2(water.x+x,water.z+z),out float bed)
                    || bed>=water.y) throw new InvalidOperationException("Water patch crosses land.");
        }

        if (pass is "all" or "gallery" or "movie")
        {
            Trace($"STUDIO: isolated linked models / 02B cell {Cell} / ground {ground}");
            shade = boot.GetComponent<BattlefieldRenderer>().GetComponent<MeshRenderer>().sharedMaterials[1];
            slab = UnitMeshLibrary.BuildStructureShadow();
            wheel = UnitMeshLibrary.BuildTreadShadow(.851f,.92f);
            if (pass=="movie") yield return Movie();
            else yield return Gallery();
            ResetStage();
            distance=0;
            yield return null;
        }
        if (pass is "all" or "ordinary") yield return Ordinary();
        Trace("COMPLETE");
        Application.Quit();
    }

    void ResetStage(bool sea = false)
    {
        foreach (var m in placed)
        {
            m.gameObject.SetActive(false);
            Destroy(m.gameObject);
        }
        placed.Clear();
        studies.Clear();
        stage=sea ? water : ground;
        distance=0;
        zoom.SetView(SpectatorView.Near,new Vector2(stage.x,stage.z));
    }

    void Place(UnitAppearance m, float radius, float x, float z, float elevation, float yaw, byte seat, bool common)
    {
        placed.Add(m);
        m.transform.SetPositionAndRotation(stage+new Vector3(x*Cell,radius+elevation,z*Cell),Quaternion.Euler(0,180+yaw,0));
        m.transform.localScale=radius*Vector3.one;
        m.SetColors(UnitSeatColor.FromSeat(seat,common).Value,new Vector4(1,0,0,0));
        if (stage == water) return;
        var shadow = new GameObject("Contact");
        shadow.transform.SetParent(m.transform,false);
        shadow.transform.position=m.transform.position+new Vector3(.18f*radius,.025f-radius-elevation,-.18f*radius);
        shadow.AddComponent<MeshFilter>().sharedMesh=m.UnitId==106 ? wheel : slab;
        shadow.AddComponent<MeshRenderer>().sharedMaterial=shade;
    }

    AtlasBuildingStudy Put(ushort id, float x=0, float z=0, int t=0, Module module=Module.Land, Form form=Form.Base,
        bool flying=false, float yaw=0, byte seat=0, bool common=false)
    {
        var study = new AtlasBuildingStudy(id,t,module,form,flying ? Site.Flight : stage==water ? Site.Water : Site.Ground);
        studies.Add(study);
        var m=study.Model;
        Place(m,m.StudyRadius,x,z,study.HeightOffset,yaw,seat,common);
        study.Pose(new UnitMotion{GroundNormal=Vector3.up},0);
        return study;
    }

    void Engineer(float x,float z,float yaw)
    {
        var engineer=Instantiate(Resources.Load<GameObject>("UnitAppearances/106").GetComponent<EngineerAppearance>());
        Place(engineer,.6f,x,z,0,yaw,0,false);
        engineer.Pose(new UnitMotion { GroundNormal=Vector3.up });
    }

    void Pose(float time, float work, int level=0)
    {
        foreach (var study in studies)
            study.Pose(new UnitMotion { GroundNormal=Vector3.up, Time=time },work,(UnitDetail)(level+1));
    }

    // Fit to projected mesh extents with an explicit border. Maintain this camera across LOD comparisons.
    void Fit(float elevation,float angle,float fill=.84f)
    {
        var inverse=Quaternion.Inverse(Quaternion.Euler(elevation,angle,0));
        var models=placed.SelectMany(m=>m.SeatRegions).Where(r=>r.enabled && r.gameObject.activeInHierarchy).ToArray();
        var bounds=models[0].bounds;
        foreach (var r in models) bounds.Encapsulate(r.bounds);
        var center=bounds.center;
        float half=Mathf.Tan(.5f*lens.fieldOfView*Mathf.Deg2Rad)*fill;
        float range=0;
        foreach (var r in models)
        {
            var world=r.transform.localToWorldMatrix;
            foreach (var v in r.GetComponent<MeshFilter>().sharedMesh.vertices)
            {
                var p=inverse*(world.MultiplyPoint3x4(v)-center);
                range=Mathf.Max(range,Mathf.Max(Mathf.Abs(p.y),Mathf.Abs(p.x)/lens.aspect)/half-p.z);
            }
        }
        FrameAt(center,range,elevation,angle);
    }

    void Yard(bool separate=false,bool common=false)
    {
        ResetStage();
        byte Team(byte s) => separate ? s : (byte)0;
        Put(170,-3.5f,1.5f,seat:Team(0),common:common);
        Put(171,0,2,seat:Team(1),common:common);
        Put(174,3.5f,1.5f,seat:Team(2),common:common);
        Put(107,-3,-2,3,seat:Team(3),common:common);
        foreach ((int x,int z) in new[]{(-4,-2),(-2,-2),(-3,-1),(-3,-3)})
            Put(172,x,z,3,seat:Team(4),common:common);
        Put(173,0,-1,3,seat:Team(5),common:common);
        Put(173,2,-1,2,seat:Team(6),common:common);
        Put(173,4,-1,1,seat:Team(7),common:common);
        Put(109,0,-3,seat:Team(0),common:common);
        Engineer(2.24f,-2.81f,32);
        placed[^1].SetColors(UnitSeatColor.FromSeat(0,common).Value,new Vector4(1,0,0,0));
    }

    static readonly (ushort id,int tier,string label)[] products = {
        (170,2,"170"),(171,3,"171"),(172,1,"172"),(172,2,"172-2"),(172,3,"172-3"),
        (173,1,"173"),(173,2,"173-2"),(173,3,"173-3"),(174,3,"174") };

    IEnumerator Gallery()
    {
        Yard();
        Fit(40,-14);
        yield return Save("site");
        Yard(true);
        Fit(40,-14);
        yield return Save("seats");
        Yard(false,true);
        Fit(40,-14);
        yield return Save("common");
        Yard();
        Fit(55,0);
        yield return Save("site55");
        distance=0;
        yield return Save("near");
        zoom.SetView(SpectatorView.Tactical,focus);
        Pose(0,0,2);
        yield return Save("site65");
        foreach (var p in products)
        {
            ResetStage();
            var unit=Put(p.id,t:p.tier);
            yield return Save(p.label+"-near55");
            Fit(31,-31,.799f);
            for (int n=0;n<3;n++)
            {
                Pose(0,0,n);
                yield return Save(p.label+"-lod"+n);
            }
            Pose(.83f,1);
            unit.Model.SetColors(UnitSeatColor.FromSeat(4,false).Value,new Vector4(1,0,0,0));
            Fit(24,25);
            yield return Save(p.label+"-turn");
            Pose(0,0);
            Fit(41,-19,.83f);
            for (byte s=0;s<=8;s++)
            {
                unit.Model.SetColors(UnitSeatColor.FromSeat((byte)(s%8),s==8).Value,new Vector4(1,0,0,0));
                yield return Save($"{p.label}-seat{s}");
            }
        }
        ResetStage();
        Put(109,-3); Put(170,-1.124f); Put(171,1.784f);
        Fit(33,-12);
        yield return Save("power");
        Fit(65,0);
        yield return Save("power65");
        ResetStage();
        for (int i=1;i<=3;i++)
        {
            Put(172,(i-2)*1.36f,-.873f,i);
            Put(173,(i-2)*1.36f,.873f,i);
        }
        Fit(39,-12);
        yield return Save("storage");
        Fit(65,0);
        yield return Save("storage65");
        ResetStage();
        for (int i=1;i<=3;i++) Put(107,(i-2)*1.45f,0,i);
        Pose(.717f,0);
        Fit(32,-8);
        yield return Save("mine");
        ResetStage();
        Put(107,t:3);
        foreach ((int x,int z) in new[]{(-1,0),(1,0),(0,1),(0,-1)}) Put(172,x,z,3);
        Pose(.75f,0);
        Fit(43,-26);
        yield return Save("quad");
        Fit(65,0);
        yield return Save("quad65");
        for (int level=1;level<=3;level++)
        {
            ResetStage();
            Put(108,-4.14f,0,level,Module.Land,yaw:54);
            Put(108,0,0,level,Module.Air,yaw:54);
            Put(108,4.14f,0,level,Module.Naval,yaw:54);
            Fit(31,-1,.895f);
            yield return Save("factory"+level);
            Fit(65,-1,.91f);
            yield return Save("factory"+level+"-65");
            ResetStage();
            Put(175,-5.67f,0,level);
            Put(175,0,0,level,form:Form.Fortress);
            Put(175,5.67f,0,level,form:Form.Radar);
            Fit(31,-6,.898f);
            yield return Save("core"+level);
            Fit(65,-4,.91f);
            yield return Save("core"+level+"-65");
        }

        foreach (Site mode in new[]{Site.Ground,Site.Flight,Site.Water})
        {
            ResetStage(mode==Site.Water);
            bool fly=mode==Site.Flight;
            Put(175,-1.96f,0,3,form:Form.Radar,flying:fly);
            Put(108,2.68f,0,3,Module.Air,flying:fly,yaw:36);
            Fit(26,-11,.89f);
            yield return Save("transfer-"+mode);
            if (fly)
            {
                Fit(-11,-12,.89f);
                yield return Save("transfer-keel");
            }
        }
        ResetStage(true);
        Put(109,-3,-1); Put(172,-1,-1,2); Put(173,1,-1,3);
        Put(170,-2.5f,1.5f); Put(174,2.5f,1.5f); Put(171,0,4);
        Fit(33,-13);
        yield return Save("water");
        ResetStage(true);
        Put(174);
        Fit(12,-21,.697f);
        yield return Save("float");
        foreach (var spec in new[]{"fort","scan","dock","mine3"})
        {
            ResetStage();
            switch (spec)
            {
                case "fort": Put(175,t:3,form:Form.Fortress); break;
                case "scan": Put(175,t:3,form:Form.Radar); break;
                case "dock": Put(108,t:3,module:Module.Naval,yaw:40); break;
                case "mine3": Put(107,t:3); break;
            }
            Fit(30,-16,.787f);
            for (int lod=0;lod<3;lod++)
            {
                Pose(0,.27f,lod);
                yield return Save($"{spec}-lod{lod}");
            }
        }
    }

    IEnumerator Movie()
    {
        const int count=240;
        foreach (var p in products)
        {
            ResetStage();
            var m=Put(p.id,t:p.tier).Model;
            var center=m.transform.TransformPoint(m.VisualBounds.center);
            float range=m.StudyRadius*(p.id switch { 170=>4.84f,171=>4.71f,174=>4.8f,_=>4.94f });
            FrameAt(center,range,25,-25);
            yield return null;
            yield return end;
            var geometry=m.Details.Select(d => (part:d.Filter.transform,points:d.Filter.sharedMesh.vertices)).ToArray();
            float margin=1;
            using var video=File.Create(Path.Combine(path,p.label+".rgb"));
            for (int i=0;i<count;i++)
            {
                float t=i/(float)count;
                float high=Mathf.Pow(Mathf.Sin(t*Mathf.PI),2);
                float work=Mathf.SmoothStep(0,1,Mathf.Pow(Mathf.Sin(2*t*Mathf.PI),2));
                float seconds=t*(p.id switch { 170=>720f/92f,171=>720f/92f,174=>360f/36f,_=>8f });
                FrameAt(center,range*(1+.108f*high),25+35*high,-25+360*t);
                Pose(seconds,work);
                if (p.id == 171)
                {
                    // Integral turns keep the orbit seamless at the edit point.
                    foreach (var rotor in ((AtlasIndustryAppearance)m).Rotors)
                    {
                        if (rotor.Part.name == "Rotor") rotor.Part.localRotation=Quaternion.Euler(0,-360*t,0);
                        if (rotor.Part.name == "Inductor") rotor.Part.localRotation=Quaternion.Euler(0,180*t,0);
                    }
                }
                yield return null;
                yield return end;
                var view=lens.projectionMatrix*lens.worldToCameraMatrix;
                foreach (var (part,points) in geometry)
                {
                    var clip=view*part.localToWorldMatrix;
                    foreach (var point in points)
                    {
                        var ndc=clip.MultiplyPoint(point);
                        margin=Mathf.Min(margin,.5f*(1-Mathf.Max(Mathf.Abs(ndc.x),Mathf.Abs(ndc.y))));
                    }
                }
                Capture(false);
                video.Write(pixels.GetRawTextureData());
            }
            Trace($"ORBIT {p.label} {count} frames minimum margin={margin:P2}");
        }
    }
    Entity[] Units(ushort id)
    {
        using var query=Manager.CreateEntityQuery(typeof(UnitIdentity),typeof(UnitPose),typeof(UnitSeatTeam));
        using var units=query.ToEntityArray(Allocator.Temp);
        return units.Where(u=>Manager.GetComponentData<UnitIdentity>(u).UnitId==id && Manager.HasComponent<Health>(u))
            .OrderBy(u=>Manager.GetComponentData<SimId>(u).Value).ToArray();
    }

    Vector3 Position(Entity e) => Manager.GetComponentData<UnitPose>(e).Center;
    uint Id(Entity e) => Manager.GetComponentData<SimId>(e).Value;

    void Snapshot(string tag)
    {
        Trace($"STATE {tag} {Tick}");
        foreach (ushort id in new ushort[]{101,175,107,109,108,106,113,111})
        foreach (var e in Units(id))
        {
            var owner=Manager.GetComponentData<UnitSeatTeam>(e);
            var p=Manager.GetComponentData<UnitPose>(e);
            var suffix=Manager.HasComponent<UniversalFactoryState>(e)
                ? " module="+Manager.GetComponentData<UniversalFactoryState>(e).ActiveModule + " tier="+Manager.GetComponentData<UniversalFactoryState>(e).BaseTier : "";
            Trace($"  SimId {Id(e)} seat={owner.SeatIndex} unit={id} xyz={p.Center.x:F3},{p.Center.y:F3},{p.Center.z:F3} yaw={math.degrees(p.HeadingRadians):F1}{suffix}");
        }
        foreach (var order in Manager.GetBuffer<WorkOrder>(boot.ActiveMatch,true))
            if (order.SeatIndex==0 && order.Status is WorkStatus.Active or WorkStatus.Paused)
                Trace($"  Order {order.Id} unit={order.UnitId} {order.Kind} {order.Status} progress={order.Progress:F4} producer={order.ProducerId} xz={order.Position.x:F2},{order.Position.y:F2} blocked={order.ExitBlocked}");
    }

    // The mirror game consumes only ordinary AI commands. Never inject a study into the World.
    IEnumerator Ordinary()
    {
        var config=MatchLaunchConfig.CreateDefault(1,MapPreset.TwinStraits,42);
        config.SetSeatFaction(0,Faction.Atlas);
        config.SetSeatFaction(4,Faction.Atlas);
        boot.LaunchMatch(config);
        zoom.InputBlocked=true;
        boot.PlaybackState.Speed=1;
        Trace("ORDINARY Twin Straits / seed 42 / 1v1 / Atlas mirror / default deployment");
        Entity[] Home(ushort id) => Units(id).Where(e=>Manager.GetComponentData<UnitSeatTeam>(e).SeatIndex==0).ToArray();
        Pause(true);
        yield return null;
        yield return null;
        Snapshot("opening");
        if (new ushort[]{170,171,172,173,174,175}.Any(id=>Units(id).Length>0)) throw new InvalidOperationException("Unexpected study");
        Display(false);
        distance=0;
        var start=Position(Home(101).First());
        zoom.SetView(SpectatorView.Near,new Vector2(start.x,start.z));
        yield return Save("opening");
        foreach (uint at in new uint[] {360,482,540,1560})
        {
            Pause(false);
            while (Tick<at) yield return end;
            Pause(true);
            Snapshot("normal-"+at);
            var factory=Home(108).First();
            var p=Manager.GetComponentData<UnitPose>(factory);
            var angle=math.degrees(p.HeadingRadians);
            Vector3 location=p.Center;
            var center=new Vector2(location.x,location.z);
            distance=0;
            Display(false);
            zoom.SetView(SpectatorView.Near,center);
            yield return Save("ai-"+at+"-hud");
            Display(true);
            zoom.SetView(SpectatorView.Near,center);
            yield return Save("ai-"+at+"-near");
            FrameAt(location+Vector3.down*.13f,3.56f,28,angle+135);
            yield return Save("ai-"+at+"-detail");
            var current=FindObjectsByType<UniversalFactoryAppearance>()
                .OrderBy(r=>(r.transform.position-location).sqrMagnitude).First();
            var active=string.Join(",",current.SeatRegions.Where(r=>r.gameObject.activeInHierarchy).Select(r=>r.name));
            Trace($"VISIBLE factory Tick={Tick} {current.Detail} scale={current.transform.localScale.x:F2} {active}");
            if (at==540)
            {
                var b=Position(Home(111).First());
                FrameAt((location+b)/2+Vector3.down*.14f,Mathf.Max(4.7f,2.08f*Vector3.Distance(location,b)),37,143);
                yield return Save("ai-exit");
            }
            if (at==1560)
            {
                FrameAt(location+new Vector3(-1.65f,.24f,2.42f),20.92f,52,211);
                yield return Save("ai-network");
            }
            distance=0;
            zoom.SetView(SpectatorView.Tactical,center);
            yield return Save("ai-"+at+"-tactical");
            zoom.SetView(SpectatorView.FullMap);
            Display(false);
            yield return Save("ai-"+at+"-map");
        }
        // Observe later AI upgrades or module changes at normal spectator speed controls.
        boot.PlaybackState.Speed=4;
        var seen=new HashSet<(Module, TechTier)>{(Module.Land,TechTier.T1),(Module.None,TechTier.T1)};
        Pause(false);
        while (Tick<36000 && !Manager.GetComponentData<MatchState>(boot.ActiveMatch).Finished)
        {
            yield return end;
            if (Tick%12!=0) continue;
            foreach (var unit in Units(108))
            {
                var state=Manager.GetComponentData<UniversalFactoryState>(unit);
                if (!seen.Add((state.ActiveModule,state.BaseTier))) continue;
                Pause(true);
                var p=Manager.GetComponentData<UnitPose>(unit);
                var seat=Manager.GetComponentData<UnitSeatTeam>(unit).SeatIndex;
                var key=$"later-{state.ActiveModule}-{state.BaseTier}";
                Trace($"NEW equipment {Tick} seat={seat} module={state.ActiveModule} tier={state.BaseTier} simId={Id(unit)}");
                Display(true);
                distance=0;
                zoom.SetView(SpectatorView.Near,new Vector2(p.Center.x,p.Center.z));
                yield return Save(key+"-near");
                FrameAt((Vector3)p.Center+Vector3.down*.13f,3.54f,29,math.degrees(p.HeadingRadians)+132);
                yield return Save(key+"-detail");
                var rendered=FindObjectsByType<UniversalFactoryAppearance>()
                    .OrderBy(r=>(r.transform.position-(Vector3)p.Center).sqrMagnitude).FirstOrDefault();
                if (rendered)
                    Trace($"VISIBLE later {key} {rendered.Detail} "
                          +string.Join(",",rendered.SeatRegions.Where(r=>r.gameObject.activeInHierarchy).Select(r=>r.name)));
                distance=0;
                Pause(false);
            }
        }
        Pause(true);
        var result=Manager.GetComponentData<MatchState>(boot.ActiveMatch);
        Trace($"ORDINARY end Tick={Tick} finished={result.Finished} winner={result.WinningTeam}");
        distance=0;
        Display(false);
        zoom.SetView(SpectatorView.FullMap);
        yield return Save("ai-final");
    }
}
