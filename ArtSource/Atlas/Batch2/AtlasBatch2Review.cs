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
public sealed class AtlasBatch2Review : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod]
    static void Run()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ATLAS_BATCH2_STAGE"))) return;
        Application.runInBackground = true;
        Application.logMessageReceived += (_, _, level) =>
        {
            if (level is LogType.Exception or LogType.Assert) Application.Quit(3);
        };
        new GameObject("Atlas Flight Line").AddComponent<AtlasBatch2Review>();
    }

    readonly List<AtlasAircraftStudyAppearance> studies = new();
    readonly WaitForEndOfFrame end = new();
    readonly (string key, int[] ids, float[] x, float pose)[] groups =
    {
        ("fighters", new[]{105,131,137}, new[]{-2.84f,-.57f,2.47f}, .25f),
        ("bombers", new[]{128,132,138}, new[]{-4.206f,-1.151f,3.114f}, .5f),
        ("lifters", new[]{129,133,139}, new[]{-5.55f,-1.794f,3.919f}, .265f),
        ("scouts", new[]{130,134,121}, new[]{-3.615f,-1.108f,2.551f}, .25f),
        ("gunships", new[]{135,140}, new[]{-2.01f,1.953f}, .25f),
        ("maritime", new[]{136,141}, new[]{-2.21f,1.822f}, .5f)
    };
    bool powered, bands;
    readonly Vector2 land = new(144, 34);
    Vector2 focus;
    int tint;
    float phase;
    Vector3 ground, target;
    float distance;
    Quaternion rotation;
    SpectatorBootstrap boot;
    StrategicZoomController zoom;
    Camera lens;
    Material shade;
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
    }

    IEnumerator Start()
    {
        path = Environment.GetEnvironmentVariable("ATLAS_BATCH2_STAGE");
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
        focus = land;
        zoom.SetView(SpectatorView.Near, focus);
        pixels = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
        surface = new RenderTexture(Screen.width, Screen.height, 24);
        surface.Create();
        lens.aspect = (float)Screen.width / Screen.height;
        ground = new Vector3(focus.x, config.BuildMap().Elevations.PlainsY, focus.y);
        using (var maps = boot.ActiveWorld.EntityManager.CreateEntityQuery(typeof(MapBlueprintSingleton)))
        {
            var blob = maps.GetSingleton<MapBlueprintSingleton>().Blueprint;
            for (int x = -8; x <= 8; x++)
            for (int z = -6; z <= 6; z++)
                if (!MapQuery.TryGetSurfaceHeight(ref blob.Value, new float2(ground.x + x,ground.z + z), out float y)
                    || Mathf.Abs(y-ground.y) > .001f) throw new InvalidOperationException("Uneven studio floor");
        }
        // This isolated preview uses ordinary MeshRenderers, not Entities Graphics.
        shade = boot.GetComponent<BattlefieldRenderer>().GetComponent<MeshRenderer>().sharedMaterials[1];
        Trace($"Atlas 02 | isolated aircraft studies | {Application.buildGUID} | {Screen.width}x{Screen.height} | {SystemInfo.graphicsDeviceType} | {SystemInfo.graphicsDeviceName}");

        Trace($"Equal-height groups at {ground.y + FlightProfile.Default.LowOffset:F2}, ground {ground.y:F2}. Separate band study at Y={FlightProfile.Default.HighY} for high flight.");
        foreach (var series in groups)
        {
            ResetStage();
            // Keep every transport inside the native 55-degree field of view
            // without rescaling, then return to the line for framed detail shots.
            if (series.key == "lifters")
            {
                Put(129, -4.12f, 2.53f);
                Put(133, -2.26f, -1.37f);
                Put(139, 3.45f, 1.035f);
            }
            else for (int i = 0; i < series.ids.Length; i++) Put(series.ids[i], series.x[i]);
            yield return null;
            Pose(0, UnitDetail.Lod0, 0);
            yield return Native(series.key + "-near", SpectatorView.Near);
            Pose(0, UnitDetail.Lod2, 0);
            yield return Native(series.key + "-tactical", SpectatorView.Tactical);
            if (series.key == "lifters")
                for (int i = 0; i < studies.Count; i++)
                    studies[i].transform.position = ground + Vector3.right * series.x[i];
            Pose(series.pose, UnitDetail.Lod0, 4);
            float pitch = series.key switch { "bombers" or "maritime" or "lifters" => 10, "gunships" => 16, _ => 32 };
            Fit(pitch, -15);
            yield return Save(series.key + "-active");
            Pose(0, UnitDetail.Lod1, 8);
            Fit(37, -12);
            yield return Save(series.key + "-mid");
        }
        foreach (int id in groups.SelectMany(g => g.ids))
        {
            ResetStage();
            Put(id, 0);
            Pose(0, UnitDetail.Lod0, 0);
            yield return Native(id + "-near", SpectatorView.Near);
        }
        foreach (var item in new[] {
            (id:139, key:"cargo", pitch:9, yaw:76),
            (id:138, key:"bay", pitch:6, yaw:42),
            (id:141, key:"fish", pitch:-6, yaw:53),
            (id:136, key:"cradle", pitch:3, yaw:321),
            (id:129, key:"vector", pitch:8, yaw:145),
            (id:140, key:"salvo", pitch:13, yaw:8),
            (id:121, key:"radar", pitch:26, yaw:338),
            (id:140, key:"chin", pitch:9, yaw:342)
        })
        {
            ResetStage();
            Put(item.id, 0);
            var steps = item.key switch
            {
                "cargo" => new[] { ("hover",0f), ("open",.11f), ("transfer",.265f), ("stowed",.425f), ("landed",.5f) },
                "bay" or "fish" or "cradle" => new[] { ("held",0f), ("open",.2f), ("released",.5f) },
                "vector" => new[] { ("cruise",0f), ("tilt",.056f), ("hover",.106f) },
                "salvo" => new[] { ("cruise",0f), ("aim",.5f) },
                "radar" => new[] { ("on",.25f), ("off",.25f) },
                "chin" => new[] { ("left",.25f), ("right",.75f) },
                _ => throw new InvalidDataException(item.key)
            };
            var sweep = new List<Vector3>();
            foreach (var (_, t) in steps)
            {
                Pose(t, UnitDetail.Lod0, 0);
                sweep.AddRange(Vertices());
            }
            Fit(item.pitch, item.yaw, sweep.ToArray());
            foreach (var (key, t) in steps)
            {
                Pose(t, UnitDetail.Lod0, 0, key != "off");
                yield return Save(item.key + "-" + key);
            }
        }
        ResetStage();
        Put(105, -2.2f);
        Put(121, 2.2f);
        Pose(0, UnitDetail.Lod0, 0, true, true);
        Fit(24, -8);
        yield return Save("bands");
        ResetStage();
        Trace("COMPLETE");
        Application.Quit();
    }

    void ResetStage()
    {
        foreach (var model in studies)
        {
            Destroy(model.transform.Find("Contact").GetComponent<MeshFilter>().sharedMesh);
            model.gameObject.SetActive(false);
            Destroy(model.gameObject);
        }
        studies.Clear();
        distance = 0;
        zoom.SetView(SpectatorView.Near, focus);
    }

    void Put(int id, float x, float dz = 0)
    {
        var prefab = Resources.Load<GameObject>("UnitArtStudies/" + id);
        var model = Instantiate(prefab.GetComponent<AtlasAircraftStudyAppearance>());
        if (model.UnitId != id) throw new InvalidDataException(prefab.name);
        studies.Add(model);
        var patch = new GameObject("Contact");
        patch.transform.SetParent(model.transform, false);
        patch.AddComponent<MeshFilter>().sharedMesh = model.BuildShadow();
        patch.AddComponent<MeshRenderer>().sharedMaterial = shade;
        model.transform.position = ground + new Vector3(x, 0f, dz);
    }

    void Pose(float progress, UnitDetail detail, int seat, bool power = true, bool flight = false)
    {
        phase = progress;
        tint = seat;
        powered = power;
        bands = flight;
        foreach (var model in studies)
        {
            model.SetColors(UnitSeatColor.FromSeat((byte)(seat % 8), seat == 8).Value, new Vector4(1,0,0,0));
            model.Preview(phase, detail, 1, powered);
            float height = bands && model.High ? FlightProfile.Default.HighY - ground.y : FlightProfile.Default.LowOffset;
            var floor = new Vector3(model.transform.position.x, ground.y, model.transform.position.z);
            model.Place(model.transform.Find("Contact"), floor, 204, height);
            if (model.Landing == 1)
            {
                if (model.Feet.Any(p => Mathf.Abs(p.position.y - floor.y) > .001f)) throw new InvalidDataException("Footing");
            }
            else if (model.Landing == 0 && Mathf.Abs(model.Center.position.y - floor.y - height) > .001f)
                throw new InvalidDataException("Altitude " + model.UnitId);
        }
        if (Vertices().Min(v => v.y) < ground.y - .002f) throw new InvalidDataException("Ground intrusion");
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

    IEnumerator Save(string name)
    {
        yield return null;
        yield return null;
        yield return end;
        float margin = Margin(Projection(Vertices()));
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
        Trace($"{name} ids={ids} {studies[0].Detail} seat={tint} phase={phase:F3} power={powered} bands={bands} tick={tick} pitch={lens.transform.eulerAngles.x:F2} yaw={lens.transform.eulerAngles.y:F2} fov={lens.fieldOfView:F1} margin={margin:F4} mode={(distance > 0 ? "framed" : "native")}");
    }

    void CheckMaterial(string name)
    {
        var rgb = pixels.GetRawTextureData<byte>();
        for (int i = 0; i < rgb.Length; i += 3)
            if (rgb[i] > 248 && rgb[i+1] < 6 && rgb[i+2] > 248)
                throw new InvalidDataException("Error shader in " + name);
    }
}
