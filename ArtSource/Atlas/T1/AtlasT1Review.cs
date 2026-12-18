// Atlas T1 review player only. Keep this script outside Assets in the normal build.
// The five art models never enter the simulation. The other two passes use the game catalog.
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
public class AtlasT1Review : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod]
    static void Run()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ATLAS_STAGE"))) return;
        Application.runInBackground = true;
        Time.captureFramerate = 30;
        new GameObject("T1 Art Review").AddComponent<AtlasT1Review>();
    }

    SpectatorBootstrap boot;
    Camera lens;
    StrategicZoomController zoom;
    SpectatorHudController hud;
    EntityManager Manager => boot.ActiveWorld.EntityManager;
    uint Tick => Manager.GetComponentData<MatchState>(boot.ActiveMatch).Tick;
    readonly WaitForEndOfFrame end = new();
    readonly ushort[] order = {113, 123, 111, 124, 106};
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
    const float Scale = .6f;
    Vector2 focus = new(144,50);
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
            if (m.UnitId is 106 or 111 or 113 or 123 or 124 &&
                (m.transform.position - lens.transform.position).sqrMagnitude < 1800)
                Trace($"  {m.UnitId} {m.transform.position:F3} {(models.ContainsKey(m.UnitId) ? "manual-lod"+previewLod : m.Detail.ToString())} observed={m.Motion.Tick} travel={m.Motion.Travel:F2}");
    }

    IEnumerator Start()
    {
        path = Environment.GetEnvironmentVariable("ATLAS_STAGE");
        string pass = Environment.GetEnvironmentVariable("ATLAS_PASS") ?? "all";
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
        ground = new Vector3(144,config.BuildMap().Elevations.PlainsY,50);

        if (pass is "all" or "gallery" or "movie")
        {
            CreateModels();
            if (pass=="movie") yield return Movie();
            else yield return Gallery();
            distance=0;
            foreach (var m in models.Values) Destroy(m.gameObject);
            models.Clear();
            yield return null;
        }
        if (pass is "all" or "route") yield return Routes(config);
        if (pass is "all" or "ordinary") yield return Ordinary();
        Trace("COMPLETE");
        Application.Quit();
    }

    void CreateModels()
    {
        var mat = Resources.FindObjectsOfTypeAll<Material>().First(m=>m.name=="UnitDotsUnlit");
        var wide = UnitMeshLibrary.BuildTreadShadow();
        var small = UnitMeshLibrary.BuildTreadShadow(.851f,.92f);
        foreach (var prefab in UnitAppearance.LoadDefaults().Concat(UnitAppearance.LoadStudies()))
        {
            ushort id = prefab.UnitId;
            if (!order.Contains(id)) continue;
            var m=Instantiate(prefab);
            models.Add(id,m);
            foreach (var d in m.Details) originals[d.Filter] = d.Filter.sharedMesh;
            m.transform.localScale=Vector3.one*Scale;
            var contact=new GameObject("Contact");
            contact.transform.SetParent(m.transform,false);
            contact.transform.localPosition=new Vector3(.18f,.025f/Scale-1,-.18f);
            contact.AddComponent<MeshFilter>().sharedMesh=id==111 ? wide : small;
            contact.AddComponent<MeshRenderer>().sharedMaterial=mat;
        }
        if (models.Count!=5) throw new InvalidOperationException("Expected all five models");
    }
    void Place(ushort id,float x,float z,float angle,byte seat=0,bool neutral=false)
    {
        var m=models[id];
        m.gameObject.SetActive(true);
        m.transform.SetPositionAndRotation(ground+new Vector3(x,Scale,z),Quaternion.Euler(0,angle,0));
        m.SetColors(UnitSeatColor.FromSeat(seat,neutral).Value,new Vector4(1,0,0,0));
        m.Pose(new UnitMotion{GroundNormal=Vector3.up});
    }
    int previewLod;
    void Detail(int level)
    {
        previewLod=level;
        foreach (var item in models.Values)
            foreach (var d in item.Details)
                d.Filter.sharedMesh=level==2 ? d.Silhouette : level==1 ? d.Simplified : originals[d.Filter];
    }
    void Solo(ushort id,byte seat=0)
    {
        foreach (var pair in models) pair.Value.gameObject.SetActive(pair.Key==id);
        Place(id,0,0,213,seat);
    }
    void Formation(bool separate=false,bool common=false)
    {
        byte Seat(byte index) => separate ? index : (byte)0;
        Place(113,-1.87f,-.67f,211,Seat(1),common);
        Place(123,-.99f,1.16f,211,Seat(4),common);
        Place(111,0,-.94f,211,Seat(0),common);
        Place(124,.99f,1.16f,211,Seat(6),common);
        Place(106,1.87f,-.67f,211,Seat(3),common);
    }
    IEnumerator Gallery()
    {
        Formation();
        FrameAt(ground+Vector3.up*.485f,7.1f,41);
        yield return Save("squad");
        Formation(true);
        yield return Save("seats");
        Formation(false,true);
        yield return Save("neutral");
        Formation();
        distance=0;
        zoom.SetView(SpectatorView.Near,focus);
        yield return Save("near55");
        zoom.SetView(SpectatorView.Tactical,focus);
        yield return Save("tactical65");
        zoom.SetView(SpectatorView.Near,focus);
        foreach (ushort id in order)
        {
            Solo(id);
            FrameAt(ground+Vector3.up*(id==123 ? .547f : .472f),3.16f,25);
            for (int n=0; n<3; n++)
            {
                Detail(n);
                yield return Save($"{id}-lod{n}");
            }
            Detail(0);
            Place(id,0,0,132,4);
            var m=models[id];
            m.Pose(new UnitMotion {Time=.813f,Turn=.4f,Speed=.4f,AimDegrees=22,GroundNormal=Vector3.up});
            if (m is EngineerAppearance engineer) engineer.PreviewTool(1);
            yield return Save($"{id}-turn");
        }
        for (int i=0; i<5; i++) Place(order[i],(i-2)*1.91f,0,211);
        FrameAt(ground+Vector3.up*.465f,8.62f,36);
        yield return Save("line");
    }


    IEnumerator Movie()
    {
        const int count=240;
        foreach (ushort id in order)
        {
            Solo(id);
            var model=models[id];
            var center=ground+Vector3.up*(id==123 ? .547f : .472f);
            FrameAt(center,3.24f,24);
            yield return null;
            yield return end;
            // Record the actual silhouette's margin over the entire arc, including animated parts.
            var geometry = model.Details.Select(d => (part: d.Filter.transform, points: d.Filter.sharedMesh.vertices)).ToArray();
            var margin = 1f;
            using var video=File.Create(Path.Combine(path,id+".rgb"));
            for (int i=0; i<count; i++)
            {
                float t=i/(float)count;
                float phase=t*2*Mathf.PI;
                float lift=Mathf.Pow(Mathf.Sin(t*Mathf.PI),2);
                // Keep both long silhouettes in frame when viewed from behind. Use the same arc for each revision.
                var rise = id switch { 123 => lift, 124 => .52f*lift, _ => 0f };
                FrameAt(center+Vector3.up*(.172f*rise),3.24f+.145f*lift+.55f*rise,24+29*lift,360*t);
                model.Pose(new UnitMotion{Time=phase/1.64f,AimDegrees=17*Mathf.Sin(phase),GroundNormal=Vector3.up});
                if (model is EngineerAppearance crane) crane.PreviewTool(Mathf.SmoothStep(0,1,lift));
                yield return null;
                yield return end;
                var view = lens.projectionMatrix * lens.worldToCameraMatrix;
                foreach (var (part, points) in geometry)
                {
                    var clip = view * part.localToWorldMatrix;
                    foreach (var point in points)
                    {
                        var ndc = clip.MultiplyPoint(point);
                        margin = Mathf.Min(margin, .5f*(1-Mathf.Max(Mathf.Abs(ndc.x), Mathf.Abs(ndc.y))));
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
    void Route(Entity unit,float2 position,float angle)
    {
        using var maps=Manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
        using var catalogs=Manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
        ref var map=ref maps.GetSingleton<MapBlueprintSingleton>().Blueprint.Value;
        var def=catalogs.GetSingleton<UnitCatalogSingleton>().Catalog.Value.GetByIndex(
            Manager.GetComponentData<UnitIdentity>(unit).CatalogIndex);
        var site=UnitPlacement.At(ref map,def,position);
        if (!site.Allowed) throw new InvalidOperationException("Bad site "+position);
        Manager.SetComponentData(unit,new UnitPose {Position=position,Elevation=site.Center.y,HeadingRadians=math.radians(angle)});
        Manager.SetComponentData(unit,new UnitTurretYaw {WorldYawRadians=math.radians(angle)});
    }
    IEnumerator Routes(MatchLaunchConfig config)
    {
        // Two human-readable rows of actual catalog entries. Additional units are explicitly staged.
        MatchSetup setup;
        using(var catalogs=Manager.CreateEntityQuery(typeof(UnitCatalogSingleton)))
            setup=config.BuildMatchSetup(config.BuildMap(),catalogs.GetSingleton<UnitCatalogSingleton>().Catalog);
        foreach (int seat in new[]{0,4})
            setup.Seats[seat].Loadout=setup.Seats[seat].Loadout.Concat(
                new ushort[]{113,111,106}.Select(id=>new StartingUnit{UnitId=id, Count=1})).ToArray();
        config.Scenario=new ScenarioDeployment(ScenarioKind.Static,22,new[]{1,0,0,0});
        boot.LaunchMatch(config,null,setup);
        Pause(true);
        Display(true);
        var ids=new ushort[]{113,111,106};
        for (int i=0; i<ids.Length; i++)
        {
            var group=Units(ids[i]);
            foreach(int seat in new[]{0,4})
            {
                var u=group.First(e=>Manager.GetComponentData<UnitSeatTeam>(e).SeatIndex==seat);
                Route(u,new float2(144+(i-1)*2.61f+(seat==0 ? -.45f : .45f),seat==0 ? 48.53f : 51.47f),211);
            }
        }
        Trace("STAGED: extra loadout, 113 + 111 + 106 on seats 0 and 4");
        zoom.SetView(SpectatorView.Near,focus);
        yield return Save("route55");
        zoom.SetView(SpectatorView.Tactical,focus);
        yield return Save("route65");
        zoom.SetView(SpectatorView.Near,focus);
        FrameAt(ground+Vector3.up*.49f,8.05f,33);
        yield return Save("route-close");
        distance=0;
        zoom.SetView(SpectatorView.FullMap);
        Display(false);
        yield return Save("route-map");
    }
    IEnumerator Ordinary()
    {
        var config=MatchLaunchConfig.CreateDefault(1);
        config.SetSeatFaction(0,Faction.Atlas);
        config.SetSeatFaction(4,Faction.Atlas);
        boot.LaunchMatch(config);
        Display(false);
        Trace("ORDINARY: Atlas mirror, normal loadout, no scenario overrides");
        zoom.SetView(SpectatorView.FullMap);
        boot.PlaybackState.Speed=4;
        Pause(false);
        var sought=new HashSet<ushort>{106,113};
        for (int i=0;i<1650 && Tick<5700 && sought.Count>0;i++)
        {
            yield return end;
            if (i%4!=0) continue;
            foreach (ushort id in sought.ToArray())
            {
                var array=Units(id);
                if (array.Length==0) continue;
                Pause(true);
                var unit=array[0];
                var p=Manager.GetComponentData<UnitPose>(unit);
                Trace($"DELIVERED {id} {Tick} / count {array.Length} / seat {Manager.GetComponentData<UnitSeatTeam>(unit).SeatIndex} / sim {Manager.GetComponentData<SimId>(unit).Value}");
                zoom.SetView(SpectatorView.Near,new Vector2(p.Position.x,p.Position.y));
                yield return Save($"ai-{id}-hud");
                Display(true);
                yield return Save($"ai-{id}-near");
                // Leave the camera on the low side of the cliff by the engineer spawn.
                if (id==106) FrameAt((Vector3)p.Center+Vector3.down*.12f,4.23f,39,-31);
                else FrameAt((Vector3)p.Center+Vector3.down*.12f,4.28f,33,math.degrees(p.HeadingRadians)-211);
                yield return Save($"ai-{id}-close");
                distance=0;
                zoom.SetView(SpectatorView.Tactical,new Vector2(p.Position.x,p.Position.y));
                yield return Save($"ai-{id}-tactical");
                Display(false);
                zoom.SetView(SpectatorView.FullMap);
                Pause(false);
                sought.Remove(id);
            }
        }
        Pause(true);
        yield return Save("ai-map");
        if(sought.Count>0)Trace("No production seen up to tick "+Tick+" for "+string.Join(", ",sought));
    }
}

