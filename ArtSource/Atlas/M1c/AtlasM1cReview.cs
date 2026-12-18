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
public class AtlasM1cReview : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod]
    static void Run()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("M1C_STAGE"))) return;
        Application.runInBackground = true;
        Time.captureFramerate = 30;
        Application.logMessageReceived += (_, _, level) =>
        {
            if (level is LogType.Exception or LogType.Assert) Application.Quit(3);
        };
        new GameObject("M1c Art Review").AddComponent<AtlasM1cReview>();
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
    Mesh slab;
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
            if (covered==0 || covered==front.Length) throw new InvalidOperationException("No transparent HUD layer");
            pixels.SetPixels32(back);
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
        path = Environment.GetEnvironmentVariable("M1C_STAGE");
        string pass = Environment.GetEnvironmentVariable("M1C_PASS") ?? "all";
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

        if (pass is "all" or "gallery" or "movie" or "lines")
        {
            Trace($"STUDIO: isolated linked models / 02B cell {Cell} / ground {ground}");
            shade = boot.GetComponent<BattlefieldRenderer>().GetComponent<MeshRenderer>().sharedMaterials[1];
            slab = UnitMeshLibrary.BuildStructureShadow();
            if (pass=="movie") yield return Movie();
            else if (pass == "lines") yield return Lines();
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
        shadow.AddComponent<MeshFilter>().sharedMesh=slab;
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

    void Pose(float time, float work, int level=0, float angle=0)
    {
        foreach (var study in studies)
            study.Pose(new UnitMotion { GroundNormal=Vector3.up, Time=time, AimDegrees=angle },work,(UnitDetail)(level+1));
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


    static readonly string[] families={"ground","air","marine","radar","sonar"};

    void Paint(int index)
    {
        foreach (var model in placed)
            model.SetColors(UnitSeatColor.FromSeat((byte)(index%8),index==8).Value,new Vector4(1,0,0,0));
    }

    void Power(bool running)
    {
        foreach (var model in placed)
            if (model is AtlasDefenseAppearance tower) tower.Powered=running;
    }

    IEnumerator Gallery()
    {
        for (ushort id=145; id<=159; id++)
        {
            ResetStage(AtlasDefenseAppearance.IsMarine(id));
            Put(id);
            yield return Save(id+"-near55");
            Fit(31,-31,.81f);
            for (int n=0; n<3; n++)
            {
                Pose(0,0,n);
                yield return Save(id+"-lod"+n);
            }
            Pose(.36f,1,0,37);
            Paint(4);
            Fit(23,24,.8f);
            yield return Save(id+"-turn");
            Pose(0,0);
            Fit(41,-19,.8f);
            for (int s=0; s<=8; s++)
            {
                Paint(s);
                yield return Save(id+"-seat"+s);
            }
            if (AtlasDefenseAppearance.IsStation(id))
            {
                Paint(0);
                Power(false);
                Pose(.4f,1);
                yield return Save(id+"-off");
            }
            ResetStage(true);
            Put(id);
            Fit(14,-22,.76f);
            yield return Save(id+"-water");
        }

        for (int f=0; f<5; f++)
        {
            Row(f);
            Fit(28,-15);
            yield return Save(families[f]);
            Fit(65,0);
            yield return Save(families[f]+"65");
        }

        foreach (var key in new[]{"land","sea","float"})
        {
            ResetStage(key!="land");
            ushort[] roots=key=="sea" ? new ushort[]{151,157} : new ushort[]{145,148,154};
            for (int i=0; i<roots.Length; i++)
            for (int j=0; j<3; j++)
            {
                int basis=roots[i];
                bool wide=basis is 145 or 151;
                float x=wide ? new[]{-3.5f,-.5f,3}[j] : new[]{-3f,-.5f,2.5f}[j];
                float z=3f*(i-.5f*(roots.Length-1));
                Put((ushort)(basis+j),x,z);
            }
            Fit(33,-16);
            yield return Save(key);
            Fit(55,-5);
            yield return Save(key+"55");
            Fit(65,0);
            Pose(0,0,1);
            yield return Save(key+"65");
            Paint(8);
            yield return Save(key+"-common");
            Paint(0);
            distance=0;
            zoom.SetView(SpectatorView.Near,new Vector2(stage.x,stage.z));
            Pose(0,0);
            yield return Save(key+"-near");
            zoom.SetView(SpectatorView.Tactical,new Vector2(stage.x,stage.z));
            Pose(0,0,2);
            yield return Save(key+"-tactical");
        }

        ResetStage();
        Put(175,-2.5f,0,3,form:Form.Radar);
        Put(154,1,-1);
        Put(155,1.5f,1.5f);
        Put(156,4,1.5f);
        Fit(32,-17);
        yield return Save("core");
        ResetStage(true);
        for (int n=0; n<6; n++) Put((ushort)(154+n),-3+3*(n%3),n<3 ? 1.5f : -1.5f);
        Fit(32,-14);
        foreach (var state in new[]{true,false})
        {
            Power(state);
            Pose(0,0);
            yield return Save(state ? "on" : "off");
        }
    }

    void Row(int f)
    {
        int first=145+3*f;
        ResetStage(AtlasDefenseAppearance.IsMarine((ushort)first));
        float[] xs=f is 0 or 2 ? new[]{-3.5f,-.5f,3} : new[]{-3f,-.5f,2.5f};
        for (int j=0; j<3; j++) Put((ushort)(first+j),xs[j]);
    }

    // Same real spectator camera as the wide shots. One family at a time fits in the near view.
    IEnumerator Lines()
    {
        for (int f=0; f<5; f++)
        {
            Row(f);
            var center=new Vector2(stage.x,stage.z);
            foreach (var view in new[]{SpectatorView.Near,SpectatorView.Tactical})
            {
                var label=families[f]+(view==SpectatorView.Near ? "-near" : "-tactical");
                zoom.SetView(view,center);
                int level=view==SpectatorView.Near ? 0 : 2;
                Power(true);
                Pose(0,0,level);
                yield return Save(label);
                if (f>=3)
                {
                    Power(false);
                    Pose(0,0,level);
                    yield return Save(label+"-off");
                }
            }
        }
    }

    // Sample one closed path to establish a fixed distance for the entire shot, including every articulated part.
    IEnumerator Movie()
    {
        if (Screen.width!=1920 || Screen.height!=1080) throw new InvalidOperationException("Expected full HD output");
        const int count=240;
        for (ushort id=145; id<=159; id++)
        {
            ResetStage(AtlasDefenseAppearance.IsMarine(id));
            var m=Put(id).Model;
            var center=m.transform.TransformPoint(m.VisualBounds.center);
            var geometry=m.Details.Select(d => (part:d.Filter.transform,points:d.Filter.sharedMesh.vertices)).ToArray();
            float range=0, margin=1;
            float half=Mathf.Tan(.5f*lens.fieldOfView*Mathf.Deg2Rad)*.84f;
            void Sample(int i)
            {
                float t=i/(float)count;
                float high=Mathf.Pow(Mathf.Sin(t*Mathf.PI),2);
                float wave=Mathf.Sin(t*2*Mathf.PI);
                Pose(3*t,Mathf.SmoothStep(0,1,wave*wave),0,24*wave);
                FrameAt(center,range,23+33*high,-26+360*t);
            }
            for (int i=0; i<count; i+=4)
            {
                Sample(i);
                var inverse=Quaternion.Inverse(Quaternion.Euler(pitch,yaw,0));
                foreach (var (part,points) in geometry)
                {
                    var world=part.localToWorldMatrix;
                    foreach (var point in points)
                    {
                        var p=inverse*(world.MultiplyPoint3x4(point)-center);
                        range=Mathf.Max(range,Mathf.Max(Mathf.Abs(p.y),Mathf.Abs(p.x)/lens.aspect)/half-p.z);
                    }
                }
            }
            Sample(0);
            yield return null;
            yield return end;
            using var video=File.Create(Path.Combine(path,id+".rgb"));
            for (int i=0; i<count; i++)
            {
                Sample(i);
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
            Trace($"ORBIT {id} {count} frames minimum margin={margin:P2}");
            if (margin < .045f) throw new InvalidOperationException("Framing too tight on "+id);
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
        if (UnitAppearance.LoadDefaults().Any(m=>m.UnitId is >=145 and <=159) ||
            FindObjectsByType<AtlasDefenseAppearance>().Length>0)
            throw new InvalidOperationException("Unexpected M1c appearance");
        using var query=Manager.CreateEntityQuery(typeof(UnitIdentity));
        using var identities=query.ToComponentDataArray<UnitIdentity>(Allocator.Temp);
        foreach (var u in identities)
            if (u.UnitId is >=145 and <=159) throw new InvalidOperationException("Unexpected M1c unit");
        Trace($"  {identities.Length} unit identities. No M1c defaults, instances or entities.");
        foreach (ushort id in new ushort[]{101,107,108,109,106,111,113})
        {
            var list=Units(id);
            if (list.Length>0) Trace($"  unit={id} count={list.Length} first SimId={Id(list[0])}");
        }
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
        Display(false);
        distance=0;
        var start=Position(Home(101).First());
        zoom.SetView(SpectatorView.Near,new Vector2(start.x,start.z));
        yield return Save("ai-opening");
        foreach (uint at in new uint[]{540,1560})
        {
            Pause(false);
            while (Tick<at) yield return end;
            Pause(true);
            Snapshot("normal-"+at);
            var location=Position(Home(108).First());
            var center=new Vector2(location.x,location.z);
            Display(false);
            zoom.SetView(SpectatorView.Near,center);
            yield return Save("ai-"+at+"-hud");
            Display(true);
            yield return Save("ai-"+at+"-near");
            zoom.SetView(SpectatorView.Tactical,center);
            yield return Save("ai-"+at+"-tactical");
            zoom.SetView(SpectatorView.FullMap);
            Display(false);
            yield return Save("ai-"+at+"-map");
        }
        boot.PlaybackState.Speed=4;
        Pause(false);
        while (Tick<36000 && !Manager.GetComponentData<MatchState>(boot.ActiveMatch).Finished) yield return end;
        Pause(true);
        Snapshot("end");
        var result=Manager.GetComponentData<MatchState>(boot.ActiveMatch);
        Trace($"ORDINARY end Tick={Tick} finished={result.Finished} winner={result.WinningTeam}");
        distance=0;
        Display(false);
        zoom.SetView(SpectatorView.FullMap);
        yield return Save("ai-final");
    }
}
