using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace RtsDemo.Presentation
{
    public enum SpectatorView { Near, Tactical, FullMap }

    [ExecuteAlways]
    [RequireComponent(typeof(Camera))]
    public sealed class StrategicZoomController : MonoBehaviour
    {
        [SerializeField, Range(StrategicZoomMath.MinZoom, StrategicZoomMath.MaxZoom)]
        private float zoomPercent = StrategicZoomMath.MaxZoom;
        [SerializeField, Min(.01f)] private float framingMargin = StrategicZoomMath.DefaultFramingMargin;
        [SerializeField, Min(1f)] private float iconHeightPixels = 28f;
        [SerializeField, Min(0f)] private float keyboardPanViewHeightsPerSecond = .7f;

        private Camera spectatorCamera;
        private MapBlueprint map;
        private Quaternion overviewRotation;
        private SpectatorView? preset;
        private Vector2 location;
        private Bounds battlefield;
        private Vector3 focus;
        private float cameraDistance;
        private bool configured;
        private World injectedWorld;
        private World publishedWorld;
        private Entity zoomEntity;
        private bool ownsZoomEntity;

        public float ZoomPercent => zoomPercent;
        public SpectatorView? CurrentView => preset;
        public Vector3 FocusPoint => focus;
        internal Vector2 FocusLocation => location;
        public void Recenter()
        {
            if (!configured) return;
            focus = battlefield.center;
            location = new Vector2(focus.x, focus.z);
            ApplyAndSync();
        }
        public bool InputBlocked { get; set; }
        internal VisualElement HudRoot { get; set; }

        public void ConfigureBounds(float width, float depth, float maxElevation, World world = null) =>
            ConfigureBounds(new Bounds(new Vector3(width, maxElevation, depth) * .5f,
                new Vector3(width, maxElevation, depth)), world);

        public void ConfigureBounds(Bounds bounds, World world = null, MapBlueprint terrain = null)
        {
            spectatorCamera = GetComponent<Camera>();
            map = terrain;
            battlefield = bounds;
            focus = bounds.center;
            location = new Vector2(focus.x, focus.z);
            overviewRotation = transform.rotation;
            cameraDistance = Vector3.Dot(focus - transform.position, transform.forward);
            injectedWorld = world;
            configured = true;
            ApplyAndSync();
        }

        public void SetZoom(float zoom)
        {
            zoomPercent = Mathf.Clamp(zoom, StrategicZoomMath.MinZoom, StrategicZoomMath.MaxZoom);
            preset = zoomPercent == StrategicZoomMath.MinZoom ? SpectatorView.FullMap : null;
            ApplyAndSync();
        }

        // Keep only a static map location. Never retain an entity or its altitude.
        public void SetView(SpectatorView view, Vector2? worldXZ = null)
        {
            if (!configured) return;
            if (worldXZ.HasValue) location = worldXZ.Value;
            preset = view;
            zoomPercent = view switch
            {
                SpectatorView.Near => StrategicZoomMath.MaxZoom,
                SpectatorView.Tactical => StrategicZoomMath.BlendStartZoom,
                _ => StrategicZoomMath.MinZoom
            };
            ApplyAndSync();
        }

        public void ZoomBy(float delta) => SetZoom(zoomPercent + delta);

        // Pan is expressed in world units on the camera's right/up plane.
        public void Pan(Vector2 delta)
        {
            MoveFocus(delta);
            ApplyAndSync();
        }

        public void FocusWorldPosition(Vector2 worldXZ, float? minZoom = null)
        {
            if (!configured) return;
            location = worldXZ;
            focus = new Vector3(worldXZ.x, battlefield.center.y, worldXZ.y);
            if (minZoom > zoomPercent) SetZoom(minZoom.Value);
            else ApplyAndSync();
        }

        private float SurfaceHeight(Vector2 xz)
        {
            float2 grid = new float2(xz.x, xz.y) / map.CellSize;
            int2 cell = math.clamp((int2)math.floor(grid), 0, map.Size - 1);
            return Mathf.Max(map.WaterY, MapQuery.SurfaceHeight(map[cell], grid - cell, map.Elevations));
        }

        private float FrameLocal(bool near)
        {
            location.x = Mathf.Clamp(location.x, battlefield.min.x, battlefield.max.x);
            location.y = Mathf.Clamp(location.y, battlefield.min.z, battlefield.max.z);
            focus = new Vector3(location.x, map == null ? battlefield.center.y : SurfaceHeight(location) + .6f, location.y);
            spectatorCamera.orthographic = false;
            spectatorCamera.fieldOfView = 40;
            // Fit a pair along X on both 16:9 and 16:10 displays. Keep the near plane above
            // the highest terrain, even when looking across the shore from a low waterline.
            float halfHeight = (near ? 7.5f : 13f) / Mathf.Min(16f / 9, spectatorCamera.aspect);
            float distance = halfHeight / Mathf.Tan(spectatorCamera.fieldOfView * .5f * Mathf.Deg2Rad);
            float rise = distance * Mathf.Sin((near ? 17f : 46f) * Mathf.Deg2Rad);
            if (map != null)
                rise = Mathf.Max(rise, map.Elevations.PlateauY + spectatorCamera.nearClipPlane + framingMargin - focus.y);
            float pitch = Mathf.Asin(Mathf.Min(1, rise / distance)) * Mathf.Rad2Deg;
            distance = Mathf.Max(distance, rise);
            transform.rotation = Quaternion.Euler(pitch, -8, 0);
            transform.position = focus - transform.forward * distance;
            return distance * Mathf.Tan(spectatorCamera.fieldOfView * .5f * Mathf.Deg2Rad);
        }

        private float FrameOverhead(out Vector3 billboardOffset)
        {
            transform.rotation = overviewRotation;
            Vector3 right = transform.right;
            Vector3 up = transform.up;
            Vector3 forward = transform.forward;
            float aspect = spectatorCamera.aspect;
            float fit = StrategicZoomMath.ComputeFitOrthographicSize(battlefield, right, up, aspect, framingMargin);
            // An outward radar heading spans a full icon height from the anchor. Reserve
            // that many pixels on both sides of the shorter dimension, plus one for AA.
            float markerReach = iconHeightPixels + 1;
            if (zoomPercent == StrategicZoomMath.MinZoom)
            {
                int shortEdge = Mathf.Min(spectatorCamera.pixelWidth, spectatorCamera.pixelHeight);
                fit /= Mathf.Max(.5f, 1 - 2 * markerReach / Mathf.Max(1, shortEdge));
            }
            float size = StrategicZoomMath.ComputeOrthographicSize(zoomPercent, fit);
            focus = StrategicZoomMath.ClampFocusPoint(focus, zoomPercent, battlefield, right, up, aspect, size);
            // Translate only the rendered billboards toward the orthographic camera. Even
            // the lowest marker's bottom clears the terrain without moving its screen anchor.
            float reach = StrategicZoomMath.ComputeIconWorldScale(size, spectatorCamera.pixelHeight, markerReach);
            float drop = reach * Mathf.Sqrt(right.y * right.y + up.y * up.y);
            float bias = forward.y < -.01f ? (battlefield.size.y + drop) / -forward.y : 0;
            billboardOffset = -forward * bias;
            float depth = StrategicZoomMath.ProjectHalfExtent(battlefield.extents, forward);
            float distance = Mathf.Max(cameraDistance, depth + bias + spectatorCamera.nearClipPlane + framingMargin);
            transform.position = focus - forward * distance;
            spectatorCamera.orthographic = true;
            spectatorCamera.farClipPlane = Mathf.Max(spectatorCamera.farClipPlane, distance + depth + framingMargin);
            return size;
        }

        public void ApplyAndSync()
        {
            if (!configured) return;
            Vector3 billboardOffset = default;
            float size = preset is SpectatorView.Near or SpectatorView.Tactical
                ? FrameLocal(preset == SpectatorView.Near) : FrameOverhead(out billboardOffset);
            // In perspective, publish the scale at the focal plane for billboards and panning.
            spectatorCamera.orthographicSize = size;

            if (!isActiveAndEnabled)
                return;

            Vector3 right = transform.right;
            Vector3 up = transform.up;
            Vector3 forward = transform.forward;
            var weights = StrategicZoomMath.ComputeWeights(zoomPercent);
            Publish(new StrategicZoomSingleton
            {
                ZoomPercent = zoomPercent,
                World25DAlpha = weights.World25DAlpha,
                TacticalIconAlpha = weights.TacticalIconAlpha,
                DiegeticBadgesVisible = weights.DiegeticBadgesVisible ? (byte)1 : (byte)0,
                IconWorldScale = StrategicZoomMath.ComputeIconWorldScale(size, spectatorCamera.pixelHeight,
                    iconHeightPixels / TacticalIconMeshLibrary.NominalHeight),
                BillboardOffset = billboardOffset,
                OrthographicSize = size,
                CameraRight = new float3(right.x, right.y, right.z),
                CameraUp = new float3(up.x, up.y, up.z),
                CameraForward = new float3(forward.x, forward.y, forward.z)
            });
        }

        private void OnEnable() => ApplyAndSync();

        private void Update()
        {
            if (!configured || !Application.IsPlaying(gameObject) || InputBlocked)
                return;

            float dt = Time.unscaledDeltaTime;
            float viewHeight = 2f * spectatorCamera.orthographicSize;
            Vector2 pan = Vector2.zero;
            float step = 0;
            SpectatorView? requested = null;

            var mouse = Mouse.current;
            if (mouse != null)
            {
                bool pick = mouse.leftButton.wasPressedThisFrame && preset == SpectatorView.FullMap;
                bool drag = mouse.middleButton.isPressed || mouse.rightButton.isPressed;
                float scroll = mouse.scroll.ReadValue().y;
                Vector2 pointer = mouse.position.ReadValue();
                if ((pick || drag || scroll != 0) && OnBattlefield(pointer))
                {
                    if (pick) FocusMapPoint(pointer);
                    if (drag) pan -= mouse.delta.ReadValue() * (viewHeight / Mathf.Max(1, spectatorCamera.pixelHeight));
                    step = scroll;
                }
            }

            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                bool left = keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed;
                bool right = keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed;
                bool down = keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed;
                bool up = keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed;
                var direction = new Vector2(Axis(right, left), Axis(up, down));
                pan += Vector2.ClampMagnitude(direction, 1f) * (viewHeight * keyboardPanViewHeightsPerSecond * dt);

                if (keyboard.digit1Key.wasPressedThisFrame) requested = SpectatorView.Near;
                if (keyboard.digit2Key.wasPressedThisFrame) requested = SpectatorView.Tactical;
                if (keyboard.digit3Key.wasPressedThisFrame) requested = SpectatorView.FullMap;
                bool zoomIn = keyboard.eKey.wasPressedThisFrame || keyboard.equalsKey.wasPressedThisFrame ||
                    keyboard.numpadPlusKey.wasPressedThisFrame;
                bool zoomOut = keyboard.qKey.wasPressedThisFrame || keyboard.minusKey.wasPressedThisFrame ||
                    keyboard.numpadMinusKey.wasPressedThisFrame;
                step += Axis(zoomIn, zoomOut);
            }

            MoveFocus(pan);
            if (step > 0) requested ??= preset == SpectatorView.FullMap ? SpectatorView.Tactical : SpectatorView.Near;
            if (step < 0) requested ??= preset == SpectatorView.Near ? SpectatorView.Tactical : SpectatorView.FullMap;
            if (requested.HasValue) SetView(requested.Value);
            else ApplyAndSync();
        }

        private bool OnBattlefield(Vector2 pointer)
        {
            if (!spectatorCamera.pixelRect.Contains(pointer)) return false;
            var panel = HudRoot?.panel;
            if (panel == null) return true;
            pointer.y = Screen.height - pointer.y;
            var hit = panel.Pick(RuntimePanelUtils.ScreenToPanel(panel, pointer));
            return hit == null || hit == HudRoot || !HudRoot.Contains(hit);
        }

        private void FocusMapPoint(Vector2 pointer)
        {
            if (map == null) return;
            // Resolve the overhead ray against the visible surface only. A submerged unit
            // or a tall model under the pointer cannot change where the camera lands.
            var ray = spectatorCamera.ScreenPointToRay(pointer);
            float low = map.WaterY, high = map.Elevations.PlateauY;
            Vector3 point = default;
            for (int i = 0; i < 12; i++)
            {
                float height = (low + high) * .5f;
                point = ray.GetPoint((height - ray.origin.y) / ray.direction.y);
                if (height > SurfaceHeight(new Vector2(point.x, point.z))) high = height;
                else low = height;
            }
            if (battlefield.Contains(point))
                SetView(SpectatorView.Tactical, new Vector2(point.x, point.z));
        }

        private static int Axis(bool positive, bool negative) => (positive ? 1 : 0) - (negative ? 1 : 0);

        private void MoveFocus(Vector2 delta)
        {
            if (delta == Vector2.zero || preset == SpectatorView.FullMap) return;
            if (spectatorCamera.orthographic)
            {
                focus += transform.right * delta.x + transform.up * delta.y;
                location = new Vector2(focus.x, focus.z);
                return;
            }
            // Move on the map plane. Sampling terrain again keeps the target grounded on ramps.
            Vector3 move = transform.right * delta.x + Vector3.Cross(transform.right, Vector3.up) * delta.y;
            location += new Vector2(move.x, move.z);
        }

        private void Publish(StrategicZoomSingleton value)
        {
            var world = injectedWorld ?? World.DefaultGameObjectInjectionWorld;
            if (!ReferenceEquals(publishedWorld, world))
                ReleaseSingleton();
            if (world == null || !world.IsCreated)
                return;

            var manager = world.EntityManager;
            if (zoomEntity == Entity.Null || !manager.Exists(zoomEntity))
            {
                publishedWorld = world;
                using var query = manager.CreateEntityQuery(ComponentType.ReadOnly<StrategicZoomSingleton>());
                ownsZoomEntity = query.IsEmptyIgnoreFilter;
                zoomEntity = ownsZoomEntity ? manager.CreateEntity(typeof(StrategicZoomSingleton)) : query.GetSingletonEntity();
            }
            manager.SetComponentData(zoomEntity, value);
        }

        private void OnDisable() => ReleaseSingleton();

        private void ReleaseSingleton()
        {
            if (ownsZoomEntity && publishedWorld != null && publishedWorld.IsCreated)
            {
                var manager = publishedWorld.EntityManager;
                if (manager.Exists(zoomEntity))
                    manager.DestroyEntity(zoomEntity);
            }
            ownsZoomEntity = false;
            zoomEntity = Entity.Null;
            publishedWorld = null;
        }
    }
}
