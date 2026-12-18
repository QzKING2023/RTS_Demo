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

[DefaultExecutionOrder(19000)]
public class AtlasM1aReview : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod]
    static void Run()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("M1A_STAGE"))) return;
        Application.runInBackground = true;
        Time.captureFramerate = 30;
        new GameObject("M1a Art Review").AddComponent<AtlasM1aReview>();
    }

    SpectatorBootstrap boot;
    Camera lens;
    StrategicZoomController zoom;
    SpectatorHudController hud;
    EntityManager Manager => boot.ActiveWorld.EntityManager;
    uint Tick => Manager.GetComponentData<MatchState>(boot.ActiveMatch).Tick;
    readonly WaitForEndOfFrame end = new();
    readonly ushort[] buildings = {175,108,107,109};
    readonly ushort[] roster = {175,108,107,109,106,111};
    readonly Dictionary<ushort, UnitAppearance> models = new();
    readonly Dictionary<MeshFilter, Mesh> originals = new();
    Vector3 ground, target;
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
        if (Time.realtimeSinceStartup > 720) Application.Quit(2);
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
        foreach (var m in FindObjectsByType<UnitAppearance>().OrderBy(m=>m.UnitId))
            if (roster.Contains(m.UnitId) &&
                (m.transform.position - lens.transform.position).sqrMagnitude < 1800)
                Trace($"  {m.UnitId} {m.transform.position:F3} {(models.ContainsKey(m.UnitId) ? "manual-lod"+previewLod : m.Detail.ToString())} observed={m.Motion.Tick} travel={m.Motion.Travel:F2}");
    }

    IEnumerator Start()
    {
        path = Environment.GetEnvironmentVariable("M1A_STAGE");
        string pass = Environment.GetEnvironmentVariable("M1A_PASS") ?? "all";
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
        ground = new Vector3(focus.x,config.BuildMap().Elevations.PlainsY,focus.y);
        using (var maps = Manager.CreateEntityQuery(typeof(MapBlueprintSingleton)))
        {
            var blob = maps.GetSingleton<MapBlueprintSingleton>().Blueprint;
            for (int x=-8; x<=8; x++)
            for (int z=-6; z<=6; z++)
                if (!MapQuery.TryGetSurfaceHeight(ref blob.Value,new float2(ground.x+x,ground.z+z),out float y)
                    || Mathf.Abs(y-ground.y)>.001f) throw new InvalidOperationException("Studio site is not flat.");
        }

        if (pass is "all" or "gallery" or "movie")
        {
            Trace($"STUDIO: isolated linked models / 02B cell {Cell} / ground {ground}");
            CreateModels();
            if (pass=="movie") yield return Movie();
            else yield return Gallery();
            distance=0;
            foreach (var m in models.Values) Destroy(m.gameObject);
            models.Clear();
            yield return null;
        }
        if (pass is "all" or "ordinary") yield return Ordinary();
        Trace("COMPLETE");
        Application.Quit();
    }

    int previewLod;
    float Radius(ushort id) => models[id] is AtlasStructureAppearance building ? building.StudyRadius : .6f;
    Vector3 Center(ushort id) => models[id].transform.TransformPoint(models[id].VisualBounds.center);

    void CreateModels()
    {
        // The scene overlay reads the same palette vertex alpha on ordinary MeshRenderers.
        // UnitDotsUnlit is bound through Entities Graphics in the actual match.
        var mat = boot.GetComponent<BattlefieldRenderer>().GetComponent<MeshRenderer>().sharedMaterials[1];
        var wide = UnitMeshLibrary.BuildTreadShadow();
        var small = UnitMeshLibrary.BuildTreadShadow(.851f,.92f);
        var slab = UnitMeshLibrary.BuildStructureShadow();
        foreach (var prefab in UnitAppearance.LoadDefaults().Concat(UnitAppearance.LoadStudies()))
        {
            ushort id = prefab.UnitId;
            if (!roster.Contains(id)) continue;
            var m = Instantiate(prefab);
            models.Add(id,m);
            foreach (var d in m.Details) originals[d.Filter]=d.Filter.sharedMesh;
            float r=Radius(id);
            m.transform.localScale=Vector3.one*r;
            var contact=new GameObject("Contact");
            contact.transform.SetParent(m.transform,false);
            contact.transform.localPosition=new Vector3(.18f,.025f/r-1,-.18f);
            contact.AddComponent<MeshFilter>().sharedMesh=id==111 ? wide : id==106 ? small : slab;
            contact.AddComponent<MeshRenderer>().sharedMaterial=mat;
            m.gameObject.SetActive(false);
        }
        if (models.Count!=roster.Length) throw new InvalidOperationException("Missing study");
    }

    void Place(ushort id, float x=0, float z=0, float angle=180, byte seat=0, bool neutral=false, float floor=0)
    {
        var m=models[id];
        m.gameObject.SetActive(true);
        m.transform.SetPositionAndRotation(ground+new Vector3(x,Radius(id)+floor,z),Quaternion.Euler(0,angle,0));
        var contact=m.transform.Find("Contact");
        contact.position=m.transform.position+new Vector3(.18f*Radius(id),.025f-Radius(id),-.18f*Radius(id));
        m.SetColors(UnitSeatColor.FromSeat(seat,neutral).Value,new Vector4(1,0,0,0));
        m.Pose(new UnitMotion {GroundNormal=Vector3.up});
    }

    void Detail(int level)
    {
        previewLod=level;
        foreach (var item in models.Values)
            foreach (var d in item.Details)
                d.Filter.sharedMesh=level==2 ? d.Silhouette : level==1 ? d.Simplified : originals[d.Filter];
    }

    void Solo(ushort id, byte seat=0, bool neutral=false)
    {
        foreach (var pair in models) pair.Value.gameObject.SetActive(pair.Key==id);
        Place(id,seat:seat,neutral:neutral);
    }

    void Formation(bool separate=false, bool common=false)
    {
        byte Seat(byte index) => separate ? index : (byte)0;
        Place(175,-2*Cell,Cell,180,Seat(0),common);
        Place(108,3*Cell,Cell,180,Seat(4),common);
        Place(107,0,-3*Cell,180,Seat(1),common);
        Place(109,2*Cell,-3*Cell,180,Seat(6),common);
        Place(106,-2*Cell,-3.65f,203,Seat(0),common);
        Place(111,3.25f*Cell,-2.577f,204,Seat(4),common);
    }

    float Range(ushort id) => Radius(id) * (id switch { 109=>4.62f, 107=>4.19f, 108=>4.42f, _=>4.68f });

    void Pose(ushort id,float time,float work)
    {
        var building=(AtlasStructureAppearance)models[id];
        building.Pose(new UnitMotion {GroundNormal=Vector3.up, Time=time});
        building.PreviewCycle(work);
    }

    IEnumerator Gallery()
    {
        Formation();
        FrameAt(ground+Vector3.up*1.09f,17.62f,38,-18);
        yield return Save("site");
        Formation(true);
        yield return Save("seats");
        Formation(false,true);
        yield return Save("neutral");
        Formation();
        FrameAt(ground+Vector3.up*1.07f,17.8f,55,0);
        yield return Save("site55");
        distance=0;
        zoom.SetView(SpectatorView.Tactical,focus);
        yield return Save("site65");
        zoom.SetView(SpectatorView.Near,focus);
        foreach (ushort id in buildings)
        {
            Solo(id);
            distance=0;
            yield return Save($"{id}-near55");
            FrameAt(Center(id),Range(id),29,-33);
            for (int n=0; n<3; n++)
            {
                Detail(n);
                yield return Save($"{id}-lod{n}");
            }
            Detail(0);
            FrameAt(Center(id),Range(id),25,24);
            Solo(id,4);
            Pose(id,.827f,1);
            yield return Save($"{id}-turn");
            FrameAt(Center(id),Range(id),42,-24);
            for (byte seat=0; seat<=8; seat++)
            {
                Solo(id,seat==8 ? (byte)0 : seat,seat==8);
                yield return Save($"{id}-seat{seat}");
            }
        }
        Solo(175);
        Pose(175,1,1);
        Place(106,0,-2.37f,floor:.205f*Cell/2);
        FrameAt(ground+new Vector3(0,1.06f,-2.25f),5.07f,12,-6);
        yield return Save("dispatch");
        Solo(108);
        Pose(108,.827f,1);
        Place(111,0,-.29f,floor:.375f*Cell/2);
        FrameAt(ground+new Vector3(0,1.07f,-.44f),5.84f,13,-7);
        yield return Save("delivery");
        FrameAt(ground+new Vector3(0,1.07f,-.44f),7.23f,53,16);
        yield return Save("delivery-top");
        Solo(107);
        Place(106,-1.88f,0,90);
        ((EngineerAppearance)models[106]).PreviewTool(1);
        FrameAt(ground+new Vector3(-.85f,.54f,0),4.11f,26,-12);
        yield return Save("work");
        Solo(109);
        Place(107,-2*Cell,0);
        Place(106,-1.88f,-1.56f,21);
        FrameAt(ground+new Vector3(-1.25f,.56f,-.63f),5.25f,35,-17);
        yield return Save("utilities");
    }

    IEnumerator Movie()
    {
        const int count=240;
        foreach (ushort id in buildings)
        {
            Solo(id);
            var m=models[id];
            var center=Center(id);
            float range=Range(id)*(id switch { 108=>1.09f, 109=>1.149f, 107=>1.051f, _=>1f });
            FrameAt(center,range,25,-25);
            yield return null;
            yield return end;
            var geometry=m.Details.Select(d => (part:d.Filter.transform, points:d.Filter.sharedMesh.vertices)).ToArray();
            float margin=1;
            using var video=File.Create(Path.Combine(path,id+".rgb"));
            for (int i=0; i<count; i++)
            {
                float t=i/(float)count;
                float high=Mathf.Pow(Mathf.Sin(t*Mathf.PI),2);
                float work=Mathf.SmoothStep(0,1,Mathf.Pow(Mathf.Sin(2*t*Mathf.PI),2));
                float seconds=t*(id switch { 175=>360f/54, 109=>1080f/116, 107=>720f/62, _=>8f });
                FrameAt(center,range*(1+.115f*high),25+35*high,-25+360*t);
                Pose(id,seconds,work);
                yield return null;
                yield return end;
                var view = lens.projectionMatrix * lens.worldToCameraMatrix;
                foreach (var (part, points) in geometry)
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
                ? " module="+Manager.GetComponentData<UniversalFactoryState>(e).ActiveModule : "";
            Trace($"  SimId {Id(e)} seat={owner.SeatIndex} unit={id} xyz={p.Center.x:F3},{p.Center.y:F3},{p.Center.z:F3} yaw={math.degrees(p.HeadingRadians):F1}{suffix}");
        }
        foreach (var order in Manager.GetBuffer<WorkOrder>(boot.ActiveMatch,true))
            if (order.SeatIndex==0 && order.Status is WorkStatus.Active or WorkStatus.Paused)
                Trace($"  Order {order.Id} unit={order.UnitId} {order.Kind} {order.Status} progress={order.Progress:F4} producer={order.ProducerId} xz={order.Position.x:F2},{order.Position.y:F2} blocked={order.ExitBlocked}");
    }

    IEnumerator Sequence(string label, Vector3 pos, float pitch=31, float yaw=147)
    {
        distance=0;
        zoom.SetView(SpectatorView.Near,new Vector2(pos.x,pos.z));
        Display(false);
        yield return Save(label+"-hud");
        Display(true);
        yield return Save(label+"-near");
        if (label!="construction")
        {
            FrameAt(pos+Vector3.down*.13f,3.46f,pitch,yaw);
            yield return Save(label+"-detail");
        }
        distance=0;
        zoom.SetView(SpectatorView.Tactical,new Vector2(pos.x,pos.z));
        yield return Save(label+"-tactical");
        zoom.SetView(SpectatorView.FullMap);
        Display(false);
        yield return Save(label+"-map");
    }

    // Timing and framing only. No extra loadout, spawn or work order in this pass.
    IEnumerator Ordinary()
    {
        var config=MatchLaunchConfig.CreateDefault(1,MapPreset.TwinStraits,42);
        config.SetSeatFaction(0,Faction.Atlas);
        config.SetSeatFaction(4,Faction.Atlas);
        boot.LaunchMatch(config);
        zoom.InputBlocked=true;
        boot.PlaybackState.Speed=1;
        Trace("ORDINARY: Twin Straits / seed 42 / 1v1 / Atlas mirror / default deployment");
        Entity[] Home(ushort id) => Units(id).Where(e=>Manager.GetComponentData<UnitSeatTeam>(e).SeatIndex==0).ToArray();
        Pause(true);
        yield return null;
        yield return null;
        Snapshot("opening");
        if (Units(175).Length>0) throw new InvalidOperationException("Unexpected unit 175");
        yield return Sequence("opening",Position(Home(101).First()),41,-31);
        var sought=new HashSet<ushort>{107,109,106,108,111};
        bool construction=false,production=false,expanded=false;
        Pause(false);
        for (int i=0; i<2500 && Tick<2000; i++)
        {
            yield return end;
            var orders=Manager.GetBuffer<WorkOrder>(boot.ActiveMatch,true).AsNativeArray().ToArray();
            foreach (var order in orders)
            {
                if (order.SeatIndex!=0 || order.Status!=WorkStatus.Active || order.Progress<.35f) continue;
                bool plant=order.UnitId==108 && !construction;
                bool output=order.UnitId==111 && !production;
                if (!plant && !output) continue;
                var label=plant ? "construction" : "production";
                Pause(true);
                Snapshot(label);
                var factory=Home(108);
                var point=plant || factory.Length==0 ? new Vector3(order.Position.x,config.Elevations.PlainsY+.6f,order.Position.y)
                    : Position(factory[0]);
                yield return Sequence(label,point);
                if (plant) construction=true;
                if (output) production=true;
                Pause(false);
            }
            foreach (ushort id in sought.ToArray())
            {
                var entries=Home(id);
                if (entries.Length==0) continue;
                Pause(true);
                var e=entries[0];
                var p=Manager.GetComponentData<UnitPose>(e);
                string tag="ai-"+id;
                Snapshot(tag);
                yield return Sequence(tag,Position(e),id==106 ? 39 : 32,id==106 ? -31 : math.degrees(p.HeadingRadians)+147);
                if (id==111 && Home(108).Length>0)
                {
                    var factory=Home(108)[0];
                    var a=Position(factory);
                    var b=Position(e);
                    Trace($"Delivery gap {Vector3.Distance(a,b):F3} 108 to 111");
                    Display(true);
                    zoom.SetView(SpectatorView.Near,new Vector2(a.x,a.z));
                    FrameAt((a+b)/2+Vector3.down*.14f,Mathf.Max(4.7f,2.08f*Vector3.Distance(a,b)),37,143);
                    yield return Save("ai-exit");
                    FrameAt(a+new Vector3(-1.5f,.09f,0),17.25f,45,209);
                    yield return Save("ai-base");
                    var peer=Units(108).First(u=>Manager.GetComponentData<UnitSeatTeam>(u).SeatIndex==4);
                    var other=Position(peer);
                    zoom.SetView(SpectatorView.Near,new Vector2(other.x,other.z));
                    FrameAt(other+Vector3.down*.13f,3.48f,30,147);
                    yield return Save("ai-bravo");
                    distance=0;
                    Display(false);
                }
                sought.Remove(id);
                Pause(false);
            }
            var pumps=Home(107);
            if (!expanded && pumps.Length>=2)
            {
                Pause(true);
                Snapshot("expansion");
                yield return Sequence("expansion",Position(pumps.Last()));
                var factory=Position(Home(108).First());
                Display(true);
                zoom.SetView(SpectatorView.Near,new Vector2(factory.x,factory.z));
                FrameAt(factory+new Vector3(-1.65f,.24f,2.42f),20.92f,52,211);
                yield return Save("ai-network");
                var upper=Home(109).OrderByDescending(e=>Position(e).y).First();
                FrameAt(Position(upper)+Vector3.down*.1f,4.35f,23,-33);
                yield return Save("ai-plateau");
                distance=0;
                Display(false);
                expanded=true;
                Pause(false);
            }
            if (Tick>=640 && sought.Count==0 && expanded && production && construction) break;
        }
        Pause(true);
        Snapshot("final");
        Trace($"END sought={string.Join(",",sought)} construction={construction} production={production} expansion={expanded}");
    }
}
