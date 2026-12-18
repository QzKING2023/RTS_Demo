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
public sealed class AtlasM1dReview : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod]
    static void Run()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("M1D_STAGE"))) return;
        Application.runInBackground = true;
        Application.logMessageReceived += (_, _, level) =>
        {
            if (level is LogType.Exception or LogType.Assert) Application.Quit(3);
        };
        new GameObject("Atlas M1d Art Review").AddComponent<AtlasM1dReview>();
    }

    readonly List<AtlasBuildingStudy> studies = new();
    readonly WaitForEndOfFrame end = new();
    readonly string[] groups = { "arc", "vault", "sentinel", "halo" };
    const float Cell = 4f / 3;
    readonly Vector2 focus = new(144, 34);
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
        path = Environment.GetEnvironmentVariable("M1D_STAGE");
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
        shade = boot.GetComponent<BattlefieldRenderer>().GetComponent<MeshRenderer>().sharedMaterials[1];
        shadow = UnitMeshLibrary.BuildStructureShadow();
        Trace($"M1d | isolated land studies | {Application.buildGUID} | {Screen.width}x{Screen.height} | {SystemInfo.graphicsDeviceType} | {SystemInfo.graphicsDeviceName}");
        for (int f = 0; f < groups.Length; f++)
        {
            int first = 160 + 2 * f;
            string key = groups[f];
            ResetStage();
            Put(first, f < 2 ? -2.85f : -2);
            Put(first + 1, f < 2 ? 1.85f : 1.5f);
            yield return null;
            foreach (var v in new[] { SpectatorView.Near, SpectatorView.Tactical })
            {
                bool near = v == SpectatorView.Near;
                string label = key + (near ? "-near" : "-tactical");
                Pose(true, 0, 0, near ? UnitDetail.Lod0 : UnitDetail.Lod2, 0);
                yield return Native(label, v);
            }
            // Inspect the same angle and scene while changing only the display state.
            Pose(true, 1.8f, 1, UnitDetail.Lod0, 4);
            Fit(f == 1 ? 55 : 31, f == 0 ? -29 : -15);
            yield return Save(key + "-active");
            Pose(false, 1.8f, 1, UnitDetail.Lod0, 4);
            yield return Save(key + "-off");
            Pose(true, 0, 0, UnitDetail.Lod1, 8);
            yield return Save(key + "-mid");
            if (f == 0) yield return SideView("arc-profile");
        }
        // Retain the native preset for every individual, even for deep structures that fill a group frame.
        for (int id = 160; id <= 167; id++)
        {
            ResetStage();
            Put(id, 0);
            Pose(true, 0, 0, UnitDetail.Lod0, 0);
            yield return Native(id + "-near", SpectatorView.Near);
            if (id == 161) yield return SideView("161-profile");
        }
        ResetStage();
        Trace("COMPLETE");
        Application.Quit();
    }

    IEnumerator SideView(string name)
    {
        Pose(true, 0, 0, UnitDetail.Lod0, 0);
        foreach (var study in studies)
            ((AtlasStrategicAppearance)study.Model).Crown.localRotation = Quaternion.Euler(0, 90, 0);
        yield return Native(name, SpectatorView.Near);
    }

    void ResetStage()
    {
        foreach (var s in studies)
        {
            s.Model.gameObject.SetActive(false);
            Destroy(s.Model.gameObject);
        }
        studies.Clear();
        distance = 0;
        zoom.SetView(SpectatorView.Near, focus);
    }

    void Put(int id, float x)
    {
        var study = new AtlasBuildingStudy((ushort)id);
        studies.Add(study);
        var model = study.Model;
        float radius = model.StudyRadius;
        model.transform.SetPositionAndRotation(ground + new Vector3(x * Cell, radius, 0), Quaternion.Euler(0,180,0));
        model.transform.localScale = radius * Vector3.one;
        var foot = new GameObject("Contact");
        foot.transform.SetParent(model.transform,false);
        foot.transform.position = model.transform.position + new Vector3(.18f*radius,.025f-radius,-.18f*radius);
        foot.AddComponent<MeshFilter>().sharedMesh = shadow;
        foot.AddComponent<MeshRenderer>().sharedMaterial = shade;
    }

    void Pose(bool powered, float phase, float stroke, UnitDetail detail, int seat)
    {
        foreach (var s in studies)
        {
            var model = (AtlasStrategicAppearance)s.Model;
            model.Powered = powered;
            model.SetColors(UnitSeatColor.FromSeat((byte)(seat % 8), seat == 8).Value, new Vector4(1,0,0,0));
            s.Pose(new UnitMotion { GroundNormal = Vector3.up, Time = phase }, stroke, detail);
        }
    }

    Vector3[] Vertices()
    {
        var points = new List<Vector3>();
        foreach (var s in studies)
        foreach (var d in s.Model.Details)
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

    void Fit(float pitch, float yaw)
    {
        rotation = Quaternion.Euler(pitch, yaw, 0);
        var inverse = Quaternion.Inverse(rotation);
        var vertices = Vertices();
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
        var saved = RenderTexture.active;
        try
        {
            RenderPipeline.SubmitRenderRequest(lens, new RenderPipeline.StandardRequest { destination = surface });
            RenderTexture.active = surface;
            pixels.ReadPixels(new Rect(0,0,Screen.width,Screen.height),0,0,false);
            File.WriteAllBytes(Path.Combine(path, name + ".png"), pixels.EncodeToPNG());
        }
        finally { RenderTexture.active = saved; }
        var tick = boot.ActiveWorld.EntityManager.GetComponentData<MatchState>(boot.ActiveMatch).Tick;
        var ids = string.Join(",", studies.Select(s => s.Model.UnitId));
        Trace($"{name} ids={ids} {studies[0].Model.Detail} tick={tick} pitch={lens.transform.eulerAngles.x:F2} yaw={lens.transform.eulerAngles.y:F2} fov={lens.fieldOfView:F1} margin={margin:F4} mode={(distance > 0 ? "framed" : "native")}");
    }
}
