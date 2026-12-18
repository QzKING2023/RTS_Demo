// Temporary Windows evidence harness. Keep outside Assets for normal builds.
using System.Collections;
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

public sealed class AtlasReview : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod]
    static void StartReview()
    {
        if (System.Environment.GetEnvironmentVariable("ATLAS_REVIEW") == null) return;
        Application.runInBackground = true;
        Time.captureFramerate = 30;
        new GameObject("Review").AddComponent<AtlasReview>();
    }

    SpectatorBootstrap boot;
    EntityManager Manager => boot.ActiveWorld.EntityManager;
    uint Tick => Manager.GetComponentData<MatchState>(boot.ActiveMatch).Tick;
    Camera cameraView;
    StrategicZoomController zoom;
    SpectatorHudController hud;
    readonly WaitForEndOfFrame end = new();
    string output;

    void Pause(bool pause)
    {
        boot.PlaybackState.IsPaused = pause;
        boot.PlaybackState.ApplyTimeScale();
    }

    Entity[] Units()
    {
        using var query = Manager.CreateEntityQuery(typeof(UnitIdentity),typeof(UnitSeatTeam),typeof(UnitPose));
        using var units = query.ToEntityArray(Allocator.Temp);
        return units.Where(u => Manager.GetComponentData<UnitIdentity>(u).UnitId == 111)
            .OrderBy(u => Manager.GetComponentData<SimId>(u).Value).ToArray();
    }

    void Display(bool clean)
    {
        if (boot.PlaybackState.CleanView != clean) hud.ToggleCleanView();
    }

    void Place(Entity u, float2 xz, float angle)
    {
        using var maps = Manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
        using var catalogs = Manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
        ref var map = ref maps.GetSingleton<MapBlueprintSingleton>().Blueprint.Value;
        var def = catalogs.GetSingleton<UnitCatalogSingleton>().Catalog.Value.GetByIndex(
            Manager.GetComponentData<UnitIdentity>(u).CatalogIndex);
        var site = UnitPlacement.At(ref map, def, xz);
        if (!site.Allowed) throw new System.Exception("Site blocked " + xz);
        Manager.SetComponentData(u, new UnitPose
            { Position=xz, Elevation=site.Center.y, HeadingRadians=math.radians(angle) });
        Manager.SetComponentData(u, new UnitTurretYaw { WorldYawRadians=math.radians(angle) });
    }

    IEnumerator Save(string name)
    {
        yield return null;
        yield return null;
        yield return end;
        var shot = new Texture2D(Screen.width,Screen.height,TextureFormat.RGB24,false);
        shot.ReadPixels(new Rect(0,0,Screen.width,Screen.height),0,0,false);
        File.WriteAllBytes(Path.Combine(output, name+".png"), shot.EncodeToPNG());
        Destroy(shot);
        var rows = FindObjectsByType<LinebackerAppearance>().Select(m =>
            $"{m.name} {m.Detail} {m.transform.position} {m.Motion.Tick}");
        File.AppendAllText(Path.Combine(output,"frames.txt"),
            $"{name} {Application.buildGUID} {Screen.width}x{Screen.height} tick {Tick} pitch {cameraView.transform.eulerAngles.x:F2} zoom {zoom.ZoomPercent:F3} 111 count {Units().Length}\n" +
            string.Join("\n",rows)+"\n");
    }

    Vector3 inspectCenter;
    float inspectPitch, inspectYaw = 9, distance = 2.65f;

    void LateUpdate()
    {
        if (inspectPitch == 0) return;
        var rotation = Quaternion.Euler(inspectPitch, inspectYaw, 0);
        cameraView.transform.SetPositionAndRotation(inspectCenter - rotation * Vector3.forward * distance, rotation);
    }

    IEnumerator Orbit(Entity u)
    {
        Place(u,new float2(144,50),148);
        zoom.SetView(SpectatorView.Near,new Vector2(144,50));
        inspectCenter = (Vector3)Manager.GetComponentData<UnitPose>(u).Center + Vector3.down*.136f;
        distance = 3.07f;
        inspectYaw = -73;
        inspectPitch = 26;
        yield return Save("solo");
        var rgb = new Texture2D(Screen.width,Screen.height,TextureFormat.RGB24,false);
        var rect = new Rect(0,0,Screen.width,Screen.height);
        using (var video = File.Create(Path.Combine(output,"orbit.rgb")))
        {
            for (int i = 0; i < 240; i++)
            {
                float t = i / 240f;
                inspectYaw = -73 + 360*t;
                inspectPitch = 26 + 23 * Mathf.Pow(Mathf.Sin(Mathf.PI*t), 2);
                yield return null;
                yield return end;
                rgb.ReadPixels(rect,0,0,false);
                video.Write(rgb.GetRawTextureData());
            }
        }
        Destroy(rgb);
    }

    void Update() { if (Time.realtimeSinceStartup > 160) Application.Quit(2); }

    IEnumerator Start()
    {
        output = System.Environment.GetEnvironmentVariable("ATLAS_REVIEW");
        yield return end;
        boot = FindAnyObjectByType<SpectatorBootstrap>();
        cameraView = Camera.main;
        zoom = cameraView.GetComponent<StrategicZoomController>();
        hud = FindAnyObjectByType<SpectatorHudController>();
        Pause(true);
        var config = MatchLaunchConfig.CreateDefault(4);
        for (int i = 0; i < 8; i++) config.SetSeatFaction(i, Faction.Atlas);
        config.Scenario = new ScenarioDeployment(ScenarioKind.Static,16,new[] {1,0,0,0});
        boot.LaunchMatch(config);
        Display(true);
        zoom.InputBlocked = true;
        if (System.Environment.GetEnvironmentVariable("ATLAS_ORBIT") == "1")
        {
            yield return Orbit(Units().First());
            Application.Quit();
            yield break;
        }
        var formation = Units().GroupBy(u => Manager.GetComponentData<UnitSeatTeam>(u).SeatIndex)
            .OrderBy(g => g.Key).Select(g => g.First()).ToArray();
        if (formation.Length != 8) throw new System.Exception("Check deployment "+formation.Length);
        for (int i = 0; i < 8; i++)
            Place(formation[i], new float2(144+(i%4-1.5f)*2.77f+(i<4?-.46f:.46f),i<4?48.46f:51.54f), 148);
        var point = new Vector2(144,50);
        zoom.SetView(SpectatorView.Near,point);
        yield return Save("near55");
        zoom.SetView(SpectatorView.Tactical,point);
        yield return Save("tactical65");
        zoom.SetView(SpectatorView.Near,point);
        Display(false);
        yield return Save("formation-hud");
        Display(true);
        hud.ToggleCommonColor();
        yield return Save("neutral");
        hud.ToggleCommonColor();
        var focus = (Vector3)Manager.GetComponentData<UnitPose>(formation[0]).Center;
        foreach (int pitch in new[] {24, 55})
        {
            inspectCenter = focus + Vector3.down*.118f;
            inspectPitch = pitch;
            yield return Save("detail"+pitch);
        }

        inspectPitch = 0;
        // A separate ordinary opening. No deployment override, camera follows a real production.
        Display(false);
        boot.LaunchMatch(MatchLaunchConfig.CreateDefault(1));
        boot.PlaybackState.Speed = 4;
        Pause(false);
        zoom.SetView(SpectatorView.FullMap);
        for (int i=0; i<520 && Tick<1700; i++)
        {
            yield return end;
            if (Tick<535 || Units().Length==0) continue;
            Pause(true);
            var u = Units().First();
            var position = Manager.GetComponentData<UnitPose>(u).Position;
            zoom.SetView(SpectatorView.Near,new Vector2(position.x,position.y));
            yield return Save("ordinary-hud");
            Display(true);
            yield return Save("ordinary-near");
            zoom.SetView(SpectatorView.Tactical,new Vector2(position.x,position.y));
            yield return Save("ordinary-tactical");
            Display(false);
            zoom.SetView(SpectatorView.FullMap);
            yield return Save("ordinary-map");
            break;
        }
        Application.Quit();
    }
}
