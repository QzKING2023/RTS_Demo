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

[DefaultExecutionOrder(19000)]
public sealed class AtlasBatch3Review : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod]
    static void Run()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ATLAS_BATCH3_STAGE"))) return;
        Application.runInBackground = true;
        Application.logMessageReceived += (_, _, level) =>
        {
            if (level is LogType.Exception or LogType.Assert) Application.Quit(3);
        };
        new GameObject("Atlas Anchorage").AddComponent<AtlasBatch3Review>();
    }

    readonly List<AtlasVesselStudyAppearance> vessels = new();
    readonly List<UnitAppearance> studies = new();
    readonly Dictionary<int, AtlasAircraftStudyAppearance> aircraft = new();
    readonly WaitForEndOfFrame end = new();
    float phase;
    Vector2 focus;
    int tint;
    Vector3 ground, target;
    float distance;
    Quaternion rotation;
    SpectatorBootstrap boot;
    StrategicZoomController zoom;
    Camera lens;
    Texture2D pixels;
    RenderTexture surface;
    string path;

    void Trace(string s) => File.AppendAllText(Path.Combine(path, "record.txt"), s + Environment.NewLine);
    void Update()
    {
        if (Time.realtimeSinceStartup > 600) Application.Quit(2);
    }
    void LateUpdate()
    {
        if (distance > 0) lens.transform.SetPositionAndRotation(target - rotation * Vector3.forward * distance, rotation);
        if (orthoHalf > 0) { lens.orthographic = true; lens.orthographicSize = orthoHalf; }
    }

    IEnumerator Start()
    {
        path = Environment.GetEnvironmentVariable("ATLAS_BATCH3_STAGE");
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
        var map = config.BuildMap();
        ground = AtlasBuildingStudy.WaterSite(map, 7);
        focus = new Vector2(ground.x, ground.z);
        zoom.SetView(SpectatorView.Near, focus);
        pixels = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
        surface = new RenderTexture(Screen.width, Screen.height, 24);
        surface.Create();
        lens.aspect = (float)Screen.width / Screen.height;
        var pipeline = GraphicsSettings.currentRenderPipeline;
        if (!pipeline || !pipeline.GetType().Name.Contains("Universal"))
            throw new InvalidDataException("Use the project's URP pipeline.");
        Trace($"Atlas 03 | isolated vessel studies | {Application.buildGUID} | {Screen.width}x{Screen.height} | {SystemInfo.graphicsDeviceType} | {SystemInfo.graphicsDeviceName} | {pipeline.name} | water={ground:F4}");

        if (Path.GetFileName(path).StartsWith("Submerged",StringComparison.Ordinal))
        {
            yield return Submerged();
            Trace("COMPLETE");
            Application.Quit();
            yield break;
        }

        foreach (var id in new[]{114,117,142,143,144,119})
        {
            ResetStage();
            Put(id, 0, 0, 225, false);
            Pose(0, UnitDetail.Lod0, 0);
            yield return Native(id + "-near", SpectatorView.Near);
            Pose(0, UnitDetail.Lod2, 0);
            yield return Native(id + "-tactical", SpectatorView.Tactical);
            Pose(0, UnitDetail.Lod0, 0);
            Fit(31, 169);
            yield return Save(id + "-detail");
            Pose(0, UnitDetail.Lod0, 4);
            yield return Save(id + "-seat");
            Pose(1, UnitDetail.Lod0, 4);
            Fit(41, 274);
            yield return Save(id + "-active");
            if (id is 143 or 144)
            {
                ResetStage();
                Put(id, 0, 0, 197, true);
                Pose(0, UnitDetail.Lod0, 0);
                Fit(72, 330);
                yield return Save(id + "-deck");
                Pose(1, UnitDetail.Lod0, 4);
                Fit(28, 56);
                yield return Save(id + "-service");
            }
        }
        foreach (string key in new[]{"escorts","capital","deck","line"})
        {
            ResetStage();
            if (key == "escorts")
            {
                Put(114,-2.13f,0,201);
                Put(117,-.24f,0,201);
                Put(142,2.04f,0,201);
            }
            else if (key == "capital")
            {
                Put(143,-4.7f,.32f,194);
                Put(144,.51f,.12f,194);
                Put(119,4.89f,-.55f,194);
            }
            else if (key == "deck")
            {
                Put(143,-2.85f,0,5);
                Put(144,2.37f,0,5);
            }
            else
            {
                Put(114,-8.67f,.33f,180);
                Put(117,-6.93f,0,180);
                Put(142,-4.72f,0,180);
                Put(143,-1.01f,0,180);
                Put(144,4.25f,0,180);
                Put(119,8.75f,0,180);
            }
            Pose(0, UnitDetail.Lod0, 0);
            yield return Native(key+"-near",SpectatorView.Near);
            Pose(0, UnitDetail.Lod2, 0);
            yield return Native(key+"-tactical",SpectatorView.Tactical);
            Pose(0, UnitDetail.Lod0, 0);
            Fit(68, 0);
            yield return Save(key+"-formation");
            Pose(1, UnitDetail.Lod0, 4);
            Fit(38, 328);
            yield return Save(key+"-active");
            Pose(.5f, UnitDetail.Lod1, 8);
            Fit(45, 345);
            yield return Save(key+"-mid");
        }
        ResetStage();
        Trace("COMPLETE");
        Application.Quit();
    }

    // Restrict the evidence camera to preview objects. Leave the water datum, map and gameplay alone.
    const int StudyLayer = 29;
    bool cutaway;
    float orthoHalf;
    IEnumerator Submerged()
    {
        cutaway = true;
        lens.cullingMask = 1 << StudyLayer;
        lens.clearFlags = CameraClearFlags.SolidColor;
        var sea = Color.Lerp(Palette.GetColor(PaletteToken.TerrainSeabed), Palette.GetColor(PaletteToken.CoastWater), .29f);
        sea.a = 1;
        lens.backgroundColor = sea;
        Trace("CUTAWAY water and terrain excluded. Native presets retain their map plane and lens. Only formation and depth use orthographic projection.");
        foreach (var id in new[]{104,120})
        {
            ResetStage();
            Put(id, 0, 0, 225, false);
            Pose(0, UnitDetail.Lod0, 0);
            yield return Native(id+"-near", SpectatorView.Near);
            Pose(0, UnitDetail.Lod2, 0);
            yield return Native(id+"-tactical", SpectatorView.Tactical);
            Pose(0, UnitDetail.Lod0, 0);
            Fit(26, 106);
            yield return Save(id+"-detail");
            Pose(0, UnitDetail.Lod0, 4);
            yield return Save(id+"-seat");
            Pose(1, UnitDetail.Lod0, 4);
            Fit(49, 338);
            yield return Save(id+"-active");
            var model = vessels.Single();
            var p = model.Center.position;
            var tip = model.Bow.position - Vector3.up * (id == 104 ? .053f : .074f);
            var stern = model.Stern.position - Vector3.up * (id == 104 ? .063f : .101f);
            float clip = lens.nearClipPlane;
            lens.nearClipPlane = .012f;
            Vector3 bow = tip - model.transform.forward * .06f;
            float width = id == 104 ? .514f : .653f;
            Pose(0, UnitDetail.Lod0, 0);
            yield return Detail(id+"-closed", bow, 4, 45, width);
            Pose(.025f, UnitDetail.Lod0, 0);
            yield return Detail(id+"-first", bow, 4, 45, width);
            Pose(.52f, UnitDetail.Lod0, 0);
            yield return Detail(id+"-swing", bow, 4, 45, width);
            Pose(1, UnitDetail.Lod0, 0);
            yield return Detail(id+"-launch", bow, 4, 45, width);
            yield return Detail(id+"-stern", stern + model.transform.forward * .215f, 21, 190, id==104 ? .98f : 1.43f);
            if (id==120)
            {
                var silo = p - model.transform.forward * 1.352f + Vector3.up * .27f;
                yield return Detail(id+"-hatch", silo, 49, 117, 1.98f);
            }
            lens.nearClipPlane = clip;
        }
        ResetStage();
        Put(104,-1.64f,-.38f,205);
        Put(120,1.4f,.52f,205);
        Pose(0, UnitDetail.Lod0, 0);
        yield return Native("subs-near",SpectatorView.Near);
        Pose(0, UnitDetail.Lod2, 0);
        yield return Native("subs-tactical",SpectatorView.Tactical);
        Pose(.5f, UnitDetail.Lod1, 8);
        Fit(68, 314);
        yield return Save("subs-mid");
        Pose(1, UnitDetail.Lod0, 4);
        Fit(74, 353);
        yield return Save("subs-active");
        ResetStage();
        Put(104,0,.906f,270);
        Put(120,0,-.906f,270);
        Pose(0, UnitDetail.Lod0, 0);
        yield return Parallel("subs-formation", 90);
        yield return Parallel("subs-depth", 0);
        ResetStage();
    }

    IEnumerator Parallel(string name, float pitch)
    {
        var vertices = Vertices();
        rotation = Quaternion.Euler(pitch,0,0);
        var bounds = new Bounds(vertices[0],Vector3.zero);
        foreach (var v in vertices) bounds.Encapsulate(v);
        target = bounds.center;
        orthoHalf = Mathf.Max(bounds.extents.x/lens.aspect, pitch==0 ? bounds.extents.y : bounds.extents.z) * 1.2f;
        distance = 18;
        yield return Save(name);
        orthoHalf = 0;
        lens.orthographic = false;
    }

    IEnumerator Detail(string name, Vector3 center, float pitch, float yaw, float width)
    {
        rotation = Quaternion.Euler(pitch,yaw,0);
        target = center;
        distance = width / lens.aspect / (2 * Mathf.Tan(lens.fieldOfView * Mathf.Deg2Rad*.5f));
        // Margins are relative to the specified local inspection area, not the entire submarine.
        Vector3 u = rotation * Vector3.right * (.42f*width);
        Vector3 v = rotation * Vector3.up * (.42f*width/lens.aspect);
        yield return Save(name, new[] {center-u-v,center+u+v});
    }

    void ResetStage()
    {
        foreach (var model in studies)
        {
            model.gameObject.SetActive(false);
            Destroy(model.gameObject);
        }
        vessels.Clear();
        aircraft.Clear();
        studies.Clear();
        distance = 0;
        zoom.SetView(SpectatorView.Near, focus);
    }

    void Put(int id, float x, float z, float heading, bool embark = true)
    {
        var model = Instantiate(Resources.Load<GameObject>("UnitArtStudies/" + id).GetComponent<AtlasVesselStudyAppearance>());
        if (model.UnitId != id) throw new InvalidDataException(model.name);
        if (cutaway)
            foreach (var t in model.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = StudyLayer;
        vessels.Add(model);
        studies.Add(model);
        model.Place(ground + new Vector3(x,0,z), heading);
        if (Mathf.Abs((model.Depth > 0 ? model.Center : model.Keel).position.y
            - (ground.y - (model.Depth > 0 ? model.Depth : model.Draft))) > .001f)
            throw new InvalidDataException("Datum " + id);
        Trace($"PUT {id} {model.FinishVersion} radius={model.StudyRadius:F3} heading={heading} draft={model.Draft:F4} depth={model.Depth:F3}");
        if (cutaway) Trace($"AXIS {id} center={model.Center.position:F4} waterY={ground.y:F3}");
        if (!embark || model.ParkedAircraft == 0) return;
        var air = Instantiate(Resources.Load<GameObject>("UnitArtStudies/" + model.ParkedAircraft)
            .GetComponent<AtlasAircraftStudyAppearance>());
        aircraft.Add(id,air);
        studies.Add(air);
        Trace($"DECK {id} / {air.UnitId} display={model.ParkScale:P0} stop={model.Stop.position:F4}");
    }

    void Pose(float progress, UnitDetail detail, int seat)
    {
        phase = progress;
        tint = seat;
        foreach (var model in vessels)
        {
            model.Preview(phase, detail);
            if (aircraft.TryGetValue(model.UnitId,out var air)) model.Embark(air,detail);
        }
        foreach (var model in studies)
            model.SetColors(UnitSeatColor.FromSeat((byte)(seat % 8), seat == 8).Value, new Vector4(1,0,0,0));
    }

    Vector3[] Vertices()
    {
        var points = new List<Vector3>();
        foreach (var s in studies)
        foreach (var d in s.Details)
        {
            if (!d.Filter.GetComponent<Renderer>().enabled) continue;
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

    IEnumerator Save(string name, Vector3[] inspection = null)
    {
        yield return null;
        yield return null;
        yield return end;
        float margin = Margin(Projection(inspection ?? Vertices()));
        if (margin < .015f && !name.EndsWith("-raw"))
            throw new InvalidOperationException("Cropped " + name + " " + margin);
        var saved = RenderTexture.active;
        try
        {
            RenderPipeline.SubmitRenderRequest(lens, new RenderPipeline.StandardRequest { destination = surface });
            RenderTexture.active = surface;
            pixels.ReadPixels(new Rect(0,0,Screen.width,Screen.height),0,0,false);
            CheckMaterial(name);
            File.WriteAllBytes(Path.Combine(path, name + ".png"), pixels.EncodeToPNG());
        }
        finally { RenderTexture.active = saved; }
        var tick = boot.ActiveWorld.EntityManager.GetComponentData<MatchState>(boot.ActiveMatch).Tick;
        if (tick != 0) throw new InvalidOperationException("Match clock advanced");
        var ids = string.Join(",", studies.Select(s => s.UnitId));
        Trace($"{name} ids={ids} {studies[0].Detail} seat={tint} phase={phase:F3} tick={tick} pitch={lens.transform.eulerAngles.x:F2} yaw={lens.transform.eulerAngles.y:F2} fov={lens.fieldOfView:F1} margin={margin:F4} mode={(inspection != null ? "detail" : orthoHalf > 0 ? "parallel" : distance > 0 ? "framed" : "native")}");
    }

    void CheckMaterial(string name)
    {
        var rgb = pixels.GetRawTextureData<byte>();
        for (int i = 0; i < rgb.Length; i += 3)
            if (rgb[i] > 248 && rgb[i+1] < 6 && rgb[i+2] > 248)
                throw new InvalidDataException("Error shader in " + name);
    }
}
