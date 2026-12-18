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
public sealed class AtlasBatch1Review : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod]
    static void Run()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ATLAS_BATCH1_STAGE"))) return;
        Application.runInBackground = true;
        Application.logMessageReceived += (_, _, level) =>
        {
            if (level is LogType.Exception or LogType.Assert) Application.Quit(3);
        };
        new GameObject("Atlas Mobile Art Review").AddComponent<AtlasBatch1Review>();
    }

    readonly List<AtlasMobileStudyAppearance> studies = new();
    readonly WaitForEndOfFrame end = new();
    readonly (string key, int left, int right, float spacing)[] groups =
    {
        ("tanks", 102, 125, 3.26f), ("support", 115, 126, 4.52f), ("air", 116, 127, 2.95f),
        ("engineers", 168, 169, 2.84f), ("walker", 125, 118, 4.56f)
    };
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
    Mesh shadow;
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
        path = Environment.GetEnvironmentVariable("ATLAS_BATCH1_STAGE");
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
        shadow = UnitMeshLibrary.BuildTreadShadow(.91f, .97f);
        Trace($"Atlas 01 | isolated mobile studies | {Application.buildGUID} | {Screen.width}x{Screen.height} | {SystemInfo.graphicsDeviceType} | {SystemInfo.graphicsDeviceName}");
        bool pairOnly = Environment.GetEnvironmentVariable("ATLAS_BATCH1_PAIR") == "1";
        foreach (var pair in groups)
        {
            ResetStage();
            if (pairOnly && pair.key != "air" && pair.key != "walker") continue;
            Put(pair.left, -.5f * pair.spacing);
            Put(pair.right, .5f * pair.spacing);
            yield return null;
            Pose(0, UnitDetail.Lod0, 0);
            yield return Native(pair.key + "-near", SpectatorView.Near);
            Pose(0, UnitDetail.Lod2, 0);
            yield return Native(pair.key + "-tactical", SpectatorView.Tactical);

            Pose(pair.key == "tanks" ? .25f : pair.key == "walker" ? .424f : .5f, UnitDetail.Lod0, 4);
            Fit(pair.key == "walker" ? 18 : 26, -12);
            yield return Save(pair.key + "-active");
            Pose(0, UnitDetail.Lod1, 8);
            Fit(37, -12);
            yield return Save(pair.key + "-mid");
            if (pair.key == "support") yield return Deployment();
            if (pair.key == "air")
            {
                Pose(0, UnitDetail.Lod0, 0);
                Fit(9, 24);
                yield return Save("air-front");
                ResetStage();
                Put(116, 0);
                Pose(0, UnitDetail.Lod0, 0);
                Fit(26, 349);
                yield return Save("air-twin");
            }
            if (pair.key == "walker")
            {
                ResetStage();
                Put(118, 0);
                Pose(0, UnitDetail.Lod0, 0);
                Fit(16, 62);
                yield return Save("walker-arm");
                Fit(20, 346);
                yield return Save("walker-cab");
                Fit(6, 114);
                yield return Save("walker-side");
            }
        }
        foreach (int id in groups.SelectMany(p => new[] { p.left, p.right }).Distinct())
        {
            ResetStage();
            if (pairOnly && id != 116 && id != 118) continue;
            Put(id, 0);
            Pose(0, UnitDetail.Lod0, 0);
            yield return Native(id + "-near", SpectatorView.Near);
        }

        if (!pairOnly)
        {
            ground = AtlasBuildingStudy.WaterSite(config.BuildMap(), 7);
            focus = new Vector2(ground.x, ground.z);
            ResetStage();
            Put(168, -1.42f, true);
            Put(169, 1.42f, true);
            Pose(.5f, UnitDetail.Lod0, 0);
            yield return Native("engineers-water", SpectatorView.Near);
        }
        ResetStage();
        Trace("COMPLETE");
        Application.Quit();
    }

    IEnumerator Deployment()
    {
        // The same camera, color and two hull locations throughout the rig demonstration.
        // Progress is a review parameter. This does not step the game or instantiate projectiles.
        var poses = new (string key, float phase)[]
        {
            ("travel",0), ("extend",.135f), ("plant",.25f), ("raise",.44f), ("kick",.5f)
        };
        var sweep = new List<Vector3>();
        foreach (var step in poses)
        {
            Pose(step.phase, UnitDetail.Lod0, 0);
            sweep.AddRange(Vertices());
        }
        Fit(24, -3, sweep.ToArray());
        foreach (var step in poses)
        {
            Pose(step.phase, UnitDetail.Lod0, 0);
            yield return Save("support-" + step.key);
        }
        if (Environment.GetEnvironmentVariable("ATLAS_BATCH1_DEPLOY") != "1") yield break;
        Directory.CreateDirectory(Path.Combine(path, "motion"));
        // Hold at the ends. Keep the short recoil snappy, with a slower return to battery.
        var keys = new (int frame, float pose)[] {
            (0,0), (15,0), (45,.135f), (73,.25f), (83,.25f), (113,.44f), (126,.45f),
            (130,.5f), (144,.55f), (151,.56f), (177,.75f), (207,.865f), (233,1), (245,1)
        };
        int segment = 1;
        for (int i = 0; i <= keys[^1].frame; i++)
        {
            if (i > keys[segment].frame) segment++;
            var a = keys[segment-1];
            var b = keys[segment];
            Pose(Mathf.Lerp(a.pose,b.pose,(i-a.frame)/(float)(b.frame-a.frame)), UnitDetail.Lod0, 0);
            yield return Save($"motion/{i:D3}", true);
        }
    }

    void ResetStage()
    {
        foreach (var model in studies)
        {
            model.gameObject.SetActive(false);
            Destroy(model.gameObject);
        }
        studies.Clear();
        distance = 0;
        zoom.SetView(SpectatorView.Near, focus);
    }

    void Put(int id, float x, bool water = false)
    {
        var prefab = Resources.Load<GameObject>("UnitArtStudies/" + id);
        var model = Instantiate(prefab.GetComponent<AtlasMobileStudyAppearance>());
        if (model.UnitId != id) throw new InvalidDataException(prefab.name);
        studies.Add(model);
        var contact = model.CreateContact(shadow, shade);
        model.Place(contact, ground + Vector3.right * x, 204, water);
        float height = (water ? model.Waterline : model.Ground).position.y;
        if (Mathf.Abs(height - ground.y) > .001f) throw new InvalidDataException("Contact " + id);
    }

    void Pose(float progress, UnitDetail detail, int seat)
    {
        phase = progress;
        tint = seat;
        foreach (var model in studies)
        {
            model.SetColors(UnitSeatColor.FromSeat((byte)(seat % 8), seat == 8).Value, new Vector4(1,0,0,0));
            model.Preview(phase, detail);
        }
    }

    Vector3[] Vertices()
    {
        var points = new List<Vector3>();
        foreach (var s in studies)
        foreach (var d in s.Details)
        {
            if (!d.Filter.gameObject.activeInHierarchy) continue;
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
        if (motionFrame) yield break;
        var ids = string.Join(",", studies.Select(s => s.UnitId));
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
