// Temporary Windows capture bootstrap. Only the dedicated evidence build includes this file.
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
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using Factory = RtsDemo.Presentation.AtlasColossusStudyAppearance;
using Mode = RtsDemo.Presentation.AtlasColossusStudyAppearance.Study;

[DefaultExecutionOrder(19000)]
public sealed class AtlasBatch4Review : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod]
    static void Run()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ATLAS_BATCH4_STAGE"))) return;
        Application.runInBackground = true;
        Application.logMessageReceived += (_, _, level) =>
        {
            if (level is LogType.Exception or LogType.Assert) Application.Quit(3);
        };
        new GameObject("Atlas Colossus Art Review").AddComponent<AtlasBatch4Review>();
    }

    [Serializable] public class Paths { public Route[] vehicles; }
    [Serializable] public class Route { public int id; public float radius; public Vector3[] stations; }
    readonly List<UnitAppearance> studies = new();
    readonly WaitForEndOfFrame end = new();
    readonly Dictionary<int, UnitAppearance> fleet = new();
    readonly Dictionary<int, Transform> patches = new();
    Vector2 focus;
    Vector3 home, target;
    int tint;
    float phase, distance;
    Quaternion rotation;
    Camera lens;
    SpectatorBootstrap boot;
    StrategicZoomController zoom;
    Texture2D pixels;
    RenderTexture surface;
    string path;
    Factory factory;
    Transform shadow;
    Material shade;
    Paths data;
    bool closeup;

    void Trace(string s) => File.AppendAllText(Path.Combine(path, "record.txt"), s + Environment.NewLine);
    void Update()
    {
        if (Time.realtimeSinceStartup > 1800) Application.Quit(2);
    }
    void LateUpdate()
    {
        if (distance > 0) lens.transform.SetPositionAndRotation(target - rotation * Vector3.forward * distance, rotation);
    }

    IEnumerator Start()
    {
        path = Environment.GetEnvironmentVariable("ATLAS_BATCH4_STAGE");
        yield return end;
        boot = FindAnyObjectByType<SpectatorBootstrap>();
        lens = Camera.main;
        zoom = lens.GetComponent<StrategicZoomController>();
        boot.PlaybackState.IsPaused = true;
        boot.PlaybackState.ApplyTimeScale();
        var config = MatchLaunchConfig.CreateDefault(4);
        for (int i = 0; i < 8; i++) config.SetSeatFaction(i, Faction.Atlas);
        config.Scenario = new ScenarioDeployment(ScenarioKind.Static, 16, new[] { 1, 0, 0, 0 });
        boot.LaunchMatch(config);
        if (!boot.PlaybackState.CleanView) FindAnyObjectByType<SpectatorHudController>().ToggleCleanView();
        zoom.InputBlocked = true;
        data = JsonUtility.FromJson<Paths>(File.ReadAllText(Path.Combine(path, "path.json")));
        using (var maps = boot.ActiveWorld.EntityManager.CreateEntityQuery(typeof(MapBlueprintSingleton)))
        {
            var blob = maps.GetSingleton<MapBlueprintSingleton>().Blueprint;
            float plains = config.BuildMap().Elevations.PlainsY;
            // Keep the entire tracked run and delivery apron level. No terrain is created for the shot.
            bool flat = false;
            for (int i = 0; i < 39 && !flat; i++)
            for (int j = 0; j < 39 && !flat; j++)
            {
                int x = 144 + (i % 2 == 0 ? 1 : -1) * ((i + 1) / 2) * 3;
                int z = 34 + (j % 2 == 0 ? 1 : -1) * ((j + 1) / 2) * 3;
                if (z < 19) continue;
                flat = true;
                for (int u = -12; u <= 12 && flat; u++)
                for (int v = -15; v <= 14; v++)
                    if (!MapQuery.TryGetSurfaceHeight(ref blob.Value, new float2(x+u,z+v), out float y)
                        || Mathf.Abs(y-plains) > .001f) { flat = false; break; }
                if (flat) home = new Vector3(x,plains,z);
            }
            if (!flat) throw new InvalidOperationException("No level patch for the factory");
        }
        focus = new Vector2(home.x, home.z);
        zoom.SetView(SpectatorView.Near, focus);
        pixels = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
        surface = new RenderTexture(Screen.width, Screen.height, 24);
        surface.Create();
        lens.aspect = (float)Screen.width / Screen.height;
        shade = boot.GetComponent<BattlefieldRenderer>().GetComponent<MeshRenderer>().sharedMaterials[1];
        factory = Instantiate(Resources.Load<GameObject>("UnitArtStudies/122").GetComponent<Factory>());
        studies.Add(factory);
        shadow = Contact(factory, UnitMeshLibrary.BuildTreadShadow(.97f,1.57f));
        Trace($"Atlas 04 | 122 {factory.FinishVersion} | {Application.buildGUID} | {Screen.width}x{Screen.height} | {SystemInfo.graphicsDeviceType} | {SystemInfo.graphicsDeviceName} | {GraphicsSettings.currentRenderPipeline.name} | plain {home:F3}");
        if (Environment.GetEnvironmentVariable("ATLAS_BATCH4_ONLY_MOTION") != "1")
        {
            Place(0, Mode.Formation);
            yield return Native("122-near", SpectatorView.Near);
            Place(0, Mode.Formation, UnitDetail.Lod2);
            yield return Native("122-tactical", SpectatorView.Tactical);
            foreach (var level in new[]{ UnitDetail.Lod0, UnitDetail.Lod1, UnitDetail.Lod2 })
            {
                Place(0, Mode.Formation, level);
                Fit(28, 142);
                yield return Save("122-" + level);
            }
            Place(.027f,Mode.Formation,UnitDetail.Lod0,4);
            Fit(13,105);
            yield return Save("122-side");
            Place(0,Mode.Formation,UnitDetail.Lod0,8);
            Fit(68,180);
            yield return Save("122-top");
            Place(.38f,Mode.Assembly);
            Fit(69,18);
            yield return Save("122-assembly");
            Place(.61f,Mode.Operation);
            Fit(18,17);
            yield return Save("122-hangar");
            Place(.66f,Mode.Sealed);
            Fit(24,18);
            yield return Save("122-sealed");
            Place(0,Mode.Formation);
            Put(111, home+new Vector3(7.14f,0,3.82f),.6f,-17);
            Put(115, home+new Vector3(7.14f,0,-.22f),.9f,-17);
            Put(108, home+new Vector3(-8.77f,0,0),2f,-12);
            Fit(44,170);
            yield return Save("122-lineup");
            foreach (var r in data.vehicles)
            {
                Place(.04f,Mode.Launch);
                Deliver(r,.592f);
                Fit(22,16);
                yield return Save("122-launch-"+r.id);
                CheckPath(r);
            }
            Place(0,Mode.Formation);
            closeup = true;
            SetCamera(home+new Vector3(-3.35f,3.09f,0),22,109,6.2f);
            yield return Save("122-twin");
            closeup = false;
        }
        bool movie=Environment.GetEnvironmentVariable("ATLAS_BATCH4_MOVIE") == "1";
        if (movie) yield return Movie();
        yield return Dive(config.BuildMap(),movie);
        Trace("COMPLETE");
        Application.Quit();
    }

    Transform Contact(UnitAppearance unit, Mesh mesh)
    {
        var pad = new GameObject("Contact").transform;
        pad.SetParent(unit.transform,false);
        pad.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        pad.gameObject.AddComponent<MeshRenderer>().sharedMaterial = shade;
        return pad;
    }

    void Place(float t, Mode mode, UnitDetail level = UnitDetail.Lod0, int seat = 0,
               float travel = 0, float heading = 0, float offset = 0)
    {
        foreach (var car in fleet.Values) car.gameObject.SetActive(false);
        tint = seat;
        phase = t;
        var sole = home + Vector3.forward * offset;
        factory.Place(sole,heading);
        shadow.position = sole + new Vector3(.21f,.027f,-.21f);
        factory.SetColors(UnitSeatColor.FromSeat((byte)(seat % 8),seat==8).Value,new Vector4(1,0,0,0));
        var p = Factory.Sample(t,mode);
        p.Travel = travel;
        p.TurnRadians = heading * Mathf.Deg2Rad;
        factory.Apply(p,level);
        if (Vector3.Distance(factory.Ground.position,sole) > .0001f)
            throw new InvalidDataException("Bad unit origin");
    }

    UnitAppearance Put(int id,Vector3 at,float radius,float yaw,float pitch=0)
    {
        if (!fleet.TryGetValue(id,out var model))
        {
            var pf=Resources.Load<GameObject>("UnitArtStudies/"+id) ?? Resources.Load<GameObject>("UnitAppearances/"+id);
            model=Instantiate(pf.GetComponent<UnitAppearance>());
            if (model.UnitId!=id) throw new InvalidDataException(pf.name);
            studies.Add(model);
            fleet.Add(id,model);
            patches.Add(id,Contact(model,id==108 ? UnitMeshLibrary.BuildStructureShadow() : UnitMeshLibrary.BuildTreadShadow(.86f,.94f)));
            model.Pose(new UnitMotion{GroundNormal=Vector3.up});
        }
        model.gameObject.SetActive(true);
        var rot=Quaternion.Euler(pitch,yaw,0);
        model.transform.localScale=Vector3.one*radius;
        model.transform.SetPositionAndRotation(at+rot*Vector3.up*radius,rot);
        model.SetColors(UnitSeatColor.FromSeat((byte)(tint%8),tint==8).Value,new Vector4(1,0,0,0));
        patches[id].gameObject.SetActive(at.y-home.y<.015f);
        patches[id].position=at+new Vector3(.07f,.022f,-.07f);
        return model;
    }

    void Deliver(Route route, float t)
    {
        var pos=Mathf.Clamp01(t)*(route.stations.Length-1);
        int i=Mathf.FloorToInt(pos);
        var v=Vector3.Lerp(route.stations[i],route.stations[Mathf.Min(i+1,route.stations.Length-1)],pos-i);
        Put(route.id,home+new Vector3(0,v.y,-v.x),route.radius,180,v.z);
    }

    void CheckPath(Route r)
    {
        if (r.stations.Length != 161) throw new InvalidDataException("Lost path");
        var model = fleet[r.id];
        var corners = new List<Vector3>();
        foreach (var d in model.Details)
        {
            var m=model.transform.worldToLocalMatrix*d.Filter.transform.localToWorldMatrix;
            foreach(var v in d.Filter.sharedMesh.vertices) corners.Add(m.MultiplyPoint3x4(v));
        }
        float top=100,side=100,support=100;
        for (int sample=0;sample<r.stations.Length;sample++)
        {
            Deliver(r, sample/(float)(r.stations.Length-1));
            var m=model.transform.localToWorldMatrix;
            foreach (var p in corners)
            {
                var q=m.MultiplyPoint3x4(p)-home;
                float z=-q.z;
                if (z<6.8f) { top=Mathf.Min(top,2.437f-q.y); side=Mathf.Min(side,1.3f-Mathf.Abs(q.x)); }
                float h=z <= 6.57f ? .282f : z < 8.017f ? .284f-(z-6.57f)*.185339f : 0;
                support=Mathf.Min(support,q.y-h);
            }
        }
        Trace($"PATH {r.id} stations={r.stations.Length} top={top:F5} side={side:F5} support={support:F5}");
        if (top<0 || side<0 || support<-.004) throw new InvalidDataException("Vehicle path "+r.id);
    }

    void SetCamera(Vector3 point,float pitch,float yaw,float width)
    {
        target=point;
        rotation=Quaternion.Euler(pitch,yaw,0);
        distance=width/(2*lens.aspect*Mathf.Tan(.5f*lens.fieldOfView*Mathf.Deg2Rad));
    }

    IEnumerator Movie()
    {
        Directory.CreateDirectory(Path.Combine(path,"motion"));
        var hammer=data.vehicles.Single(o=>o.id==115);
        int f=0;
        // Each cut samples absolute poses. The match clock is frozen throughout.
        for(int cut=0;cut<7;cut++)
        {
            int frames=new[]{135,90,88,102,192,102,101}[cut];
            for(int i=0;i<frames;i++)
            {
                float t=i/(frames-1f), s=Mathf.SmoothStep(0,1,t);
                if(cut==0)
                {
                    float run=1.6f*i/30f;
                    Place(i/360f,Mode.Formation,travel:run,offset:run-4);
                    SetCamera(home+new Vector3(0,1.69f,run-4),25+10*s,143-27*s,26.5f);
                }
                else if(cut==1)
                {
                    float yaw=Mathf.Lerp(-13,13,s);
                    Place(.047f+t*.25f,Mode.Formation,heading:yaw);
                    SetCamera(home+new Vector3(-2.22f,2.11f,0),10+6*s,88+yaw,18.69f);
                }
                else if(cut==2)
                {
                    Place(.308f+t*.24f,Mode.Formation);
                    SetCamera(home+new Vector3(-3.35f,3.36f,0),25+12*s,122-27*s,5.65f);
                }
                else if(cut==3)
                {
                    Place(.047f+t*.28f,Mode.Operation);
                    SetCamera(home+new Vector3(0,2.66f,-4.84f),62+14*s,-30+49*s,10.8f);
                }
                else if(cut==4)
                {
                    float a=.33f+.46f*t;
                    Place(a,Mode.Operation);
                    // The product starts behind the door. It keeps its world position across the next cut.
                    Deliver(hammer,Mathf.SmoothStep(0,1,(t-.24f)/.754f));
                    SetCamera(home+new Vector3(0,1.82f,-5.61f-2.39f*s),16+5*s,18+15*s,15.35f);
                }
                else if(cut==5)
                {
                    Place(.781f+t*.219f,Mode.Operation);
                    Put(hammer.id,home+Vector3.back*(hammer.stations[^1].x+7*t*t),hammer.radius,180);
                    SetCamera(home+new Vector3(0,1.985f,-2.19f+2.15f*s),23+12*s,36+10*s,27.25f);
                }
                else
                {
                    Place(.15f+t*.2f,Mode.Sealed,travel:t*3.2f,offset:t*3.2f-1.6f);
                    SetCamera(home+new Vector3(0,1.91f,t*3.2f-1.6f),36-10*s,57+23*s,25);
                }
                yield return Save("motion/"+(f++).ToString("D4"),true);
            }
            Trace($"FILM shot={cut+1} frames={f}");
        }
    }

    // The rear board is a scale reference, in world units. Both line and vehicle are rendered by URP.
    GameObject DepthSection(Vector3 water, int depth)
    {
        var points=new List<Vector3>();
        var colors=new List<Color32>();
        var triangles=new List<int>();
        void Band(float x,float y,float w,float h,Color32 low,Color32 high)
        {
            int k=points.Count;
            points.Add(new Vector3(7,y,-x));
            points.Add(new Vector3(7,y+h,-x));
            points.Add(new Vector3(7,y+h,-x-w));
            points.Add(new Vector3(7,y,-x-w));
            colors.Add(low);colors.Add(high);colors.Add(high);colors.Add(low);
            triangles.AddRange(new[]{k,k+1,k+2,k+2,k+3,k});
        }
        Color32 surface=Palette.GetColor(PaletteToken.CoastWater);
        Color32 bottom=Palette.GetColor(PaletteToken.TerrainSeabed);
        Color32 foam=Palette.GetColor(PaletteToken.CoastFoam);
        Color32 rock=Palette.GetColor(PaletteToken.UnitInkOutline);
        Color32 steel=Palette.GetColor(PaletteToken.WreckageNeutral);
        surface.a=255;
        Band(-40,-depth,80,depth,bottom,surface);
        Band(-40,0,80,.055f,foam,foam);
        Band(-40,-depth-10,80,10,rock,bottom);
        Band(-40,-depth-.049f,80,.049f,steel,steel);
        for(int q=-25;q<=25;q++)Band(q-1,-depth-.095f,.046f,.086f,steel,steel);
        for(int i=0;i<=depth;i++)
            for(int j=-1;j<=1;j+=2)Band(j*8.15f-.15f,-i-.014f,i%2 == 0 ? .44f : .21f,.03f,foam,foam);
        var mesh=new Mesh { name="Profile / world units" };
        mesh.SetVertices(points);mesh.SetColors(colors);
        mesh.SetUVs(0,new Vector2[points.Count]);mesh.SetTriangles(triangles,0);
        var board=new GameObject("Water and seabed datum") {layer=29};
        board.transform.position=water;
        board.AddComponent<MeshFilter>().sharedMesh=mesh;
        board.AddComponent<MeshRenderer>().sharedMaterial=shade;
        return board;
    }

    IEnumerator Dive(MapBlueprint map,bool movie)
    {
        // True sealed height and the same submerged pose at all three requested water depths.
        var water = AtlasBuildingStudy.WaterSite(map, 8f);
        Place(0,Mode.Sealed);
        shadow.gameObject.SetActive(false);
        foreach(var t in factory.GetComponentsInChildren<Transform>(true)) t.gameObject.layer=29;
        lens.cullingMask=1 << 29;
        lens.clearFlags=CameraClearFlags.SolidColor;
        lens.backgroundColor=Color.Lerp(Palette.GetColor(PaletteToken.TerrainSeabed),Palette.GetColor(PaletteToken.UnitInkOutline),.2f);
        lens.orthographic=true;
        foreach(int depth in new[]{6,8,14})
        {
            var sole=water-Vector3.up*depth;
            factory.Place(sole,0);
            float head=water.y-factory.Crown.position.y;
            if(Mathf.Abs(head-(depth-factory.Height))>.001f || head<=0) throw new InvalidOperationException("Not submerged");
            Trace($"DIVE depth={depth} topBelow={head:F3} sole={factory.Ground.position.y-water.y:F3}");
            var board=DepthSection(water,depth);
            target=water-Vector3.up*(depth*.5f);
            rotation=Quaternion.Euler(0,90,0);
            distance=28;
            lens.orthographicSize=Mathf.Max(5.88f,(depth+2.45f)*.5f);
            yield return Save("122-depth-"+depth);
            if (depth==8 && movie)
            {
                lens.orthographicSize=6.587f;
                for(int i=0;i<150;i++)
                {
                    float run=i/30f*.81f;
                    factory.Place(sole+Vector3.forward*(run-2),0);
                    factory.Apply(new Factory.PoseInput{Sealed=true,Travel=run},UnitDetail.Lod0);
                    yield return Save("motion/"+(810+i).ToString("D4"),true);
                }
                Trace("FILM shot=8 frames=960");
            }
            board.SetActive(false);
            Destroy(board);
        }
    }

    Vector3[] Vertices()
    {
        var points = new List<Vector3>();
        foreach (var s in studies)
        foreach (var d in s.Details)
        {
            if (!d.Filter.gameObject.activeInHierarchy || !d.Filter.GetComponent<Renderer>().enabled) continue;
            var matrix = d.Filter.transform.localToWorldMatrix;
            foreach (var v in d.Filter.sharedMesh.vertices) points.Add(matrix.MultiplyPoint3x4(v));
        }
        return points.ToArray();
    }

    Bounds Projection(Vector3[] points)
    {
        var result = new Bounds(lens.WorldToViewportPoint(points[0]), Vector3.zero);
        foreach (var p in points) result.Encapsulate(lens.WorldToViewportPoint(p));
        return result;
    }

    static float Margin(Bounds p) => Mathf.Min(Mathf.Min(p.min.x, 1-p.max.x), Mathf.Min(p.min.y, 1-p.max.y));

    IEnumerator Native(string name, SpectatorView view)
    {
        // Pan on the map without changing pitch, yaw, FoV or preset distance.
        distance = 0;
        var center = focus;
        var vertices = Vertices();
        zoom.SetView(view, center);
        for (int i = 0; i < 8; i++)
        {
            var b = Projection(vertices);
            var right = lens.transform.right;
            var up = lens.transform.up;
            var error = b.center - new Vector3(.5f,.5f,0);
            float scale = 2 * b.center.z * Mathf.Tan(.5f*lens.fieldOfView*Mathf.Deg2Rad);
            center += .65f * scale * (new Vector2(right.x,right.z)*error.x*lens.aspect
                + new Vector2(up.x,up.z)*error.y / Mathf.Max(.25f,1-up.y*up.y));
            zoom.SetView(view, center);
        }
        yield return null;
        if (Margin(Projection(vertices)) < .018f)
        {
            Trace($"WIDE {name} cannot fit preset margin={Margin(Projection(vertices)):F4}");
            yield return Save(name + "-raw");
            Fit(view == SpectatorView.Near ? 55 : 65, lens.transform.eulerAngles.y);
            yield return Save(name + "-fit");
        }
        else yield return Save(name);
    }

    void Fit(float pitch, float yaw, Vector3[] samples = null)
    {
        rotation = Quaternion.Euler(pitch, yaw, 0);
        var inverse = Quaternion.Inverse(rotation);
        var vertices = samples ?? Vertices();
        var bounds = new Bounds(vertices[0], Vector3.zero);
        foreach (var v in vertices) bounds.Encapsulate(v);
        target = bounds.center;
        distance = 0;
        float half = Mathf.Tan(.5f*lens.fieldOfView*Mathf.Deg2Rad)*.81f;
        foreach (var p in vertices)
        {
            var v = inverse * (p - target);
            distance = Mathf.Max(distance, Mathf.Max(Mathf.Abs(v.y),Mathf.Abs(v.x)/lens.aspect)/half-v.z);
        }
    }

    IEnumerator Save(string name, bool motionFrame = false)
    {
        if (!motionFrame) yield return null;
        yield return end;
        float margin = !motionFrame ? Margin(Projection(Vertices())) : 0.1f;
        if (margin < .015f && !closeup && !name.EndsWith("-raw"))
            throw new InvalidOperationException("Cropped " + name + " " + margin);
        var saved = RenderTexture.active;
        try
        {
            RenderPipeline.SubmitRenderRequest(lens, new RenderPipeline.StandardRequest { destination = surface });
            RenderTexture.active = surface;
            pixels.ReadPixels(new Rect(0,0,Screen.width,Screen.height),0,0,false);
            CheckMaterial(name);
            byte[] file = motionFrame ? pixels.EncodeToJPG(97) : pixels.EncodeToPNG();
            File.WriteAllBytes(Path.Combine(path, name + (motionFrame ? ".jpg" : ".png")), file);
        }
        finally { RenderTexture.active = saved; }
        var tick = boot.ActiveWorld.EntityManager.GetComponentData<MatchState>(boot.ActiveMatch).Tick;
        if (tick != 0) throw new InvalidOperationException("Match clock advanced");
        if (motionFrame) yield break;
        var ids = string.Join(",", studies.Where(s => s.gameObject.activeSelf).Select(s => s.UnitId));
        Trace($"{name} ids={ids} {studies[0].Detail} seat={tint} phase={phase:F3} tick={tick} pitch={lens.transform.eulerAngles.x:F2} yaw={lens.transform.eulerAngles.y:F2} fov={lens.fieldOfView:F1} margin={margin:F4} mode={(distance > 0 ? "framed" : "native")}");
    }

    void CheckMaterial(string name)
    {
        var rgb = pixels.GetRawTextureData<byte>();
        for (int i = 0; i < rgb.Length; i += 3)
            if (rgb[i] > 248 && rgb[i+1] < 6 && rgb[i+2] > 248)
                throw new InvalidDataException("Error shader in " + name);
    }
}
