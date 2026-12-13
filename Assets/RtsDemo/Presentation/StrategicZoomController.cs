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
        public SpectatorView? CurrentView => zoomPercent switch
        {
            StrategicZoomMath.MaxZoom => SpectatorView.Near,
            StrategicZoomMath.BlendStartZoom => SpectatorView.Tactical,
            StrategicZoomMath.MinZoom => SpectatorView.FullMap,
            _ => null
        };
        public Vector3 FocusPoint => focus;
        public Vector2 FocusLocation => location;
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
            ApplyAndSync();
        }

        // Keep only a static map location. Never retain an entity or its altitude.
        public void SetView(SpectatorView view, Vector2? worldXZ = null)
        {
            if (!configured) return;
            if (worldXZ.HasValue) location = worldXZ.Value;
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
            if (minZoom > zoomPercent) SetZoom(minZoom.Value);
            else ApplyAndSync();
        }

        private float SurfaceHeight(Vector2 xz)
        {
            float2 grid = new float2(xz.x, xz.y) / map.CellSize;
            int2 cell = math.clamp((int2)math.floor(grid), 0, map.Size - 1);
            return Mathf.Max(map.WaterY, MapQuery.SurfaceHeight(map[cell], grid - cell, map.Elevations));
        }

        private float Frame(out float billboardDepth, out float projectionSlope)
        {
            location.x = Mathf.Clamp(location.x, battlefield.min.x, battlefield.max.x);
            location.y = Mathf.Clamp(location.y, battlefield.min.z, battlefield.max.z);
            var local = new Vector3(location.x, map == null ? battlefield.center.y : SurfaceHeight(location) + .6f, location.y);

            var view = spectatorCamera;
            float aspect = view.aspect;
            float markerReach = iconHeightPixels + 1;
            int shortEdge = Mathf.Min(view.pixelWidth, view.pixelHeight);
            float fit = StrategicZoomMath.ComputeFitOrthographicSize(battlefield, overviewRotation * Vector3.right,
                overviewRotation * Vector3.up, aspect, framingMargin);
            fit /= Mathf.Max(.5f, 1 - 2 * markerReach / Mathf.Max(1, shortEdge));

            float tactical = StrategicZoomMath.BlendStartZoom;
            float detail = Mathf.InverseLerp(tactical, StrategicZoomMath.MaxZoom, zoomPercent);
            float overview = Mathf.InverseLerp(tactical, StrategicZoomMath.MinZoom, zoomPercent);
            float blend = Mathf.SmoothStep(0, 1, overview);
            float size = Mathf.Lerp(13f, 7.5f, detail) / Mathf.Min(16f / 9, aspect);
            // Grow the field of view geometrically. Recenter in screen space so even a
            // corner of the map remains in view as the remembered location moves off axis.
            size *= Mathf.Pow(fit / size, overview);
            focus = overview == 1 ? battlefield.center : Vector3.Lerp(local, battlefield.center, blend * size / fit);

            const float fieldOfView = 40;
            float distance = size / Mathf.Tan(fieldOfView * .5f * Mathf.Deg2Rad);
            float pitch = Mathf.Lerp(46f, 17f, detail);
            if (map != null)
            {
                float clearance = map.Elevations.PlateauY + view.nearClipPlane + framingMargin - focus.y;
                pitch = Mathf.Max(pitch, Mathf.Asin(Mathf.Clamp01(clearance / distance)) * Mathf.Rad2Deg);
            }
            transform.rotation = Quaternion.Slerp(Quaternion.Euler(pitch, -8, 0), overviewRotation, blend);
            Vector3 forward = transform.forward;
            float reach = StrategicZoomMath.ComputeIconWorldScale(size, view.pixelHeight, markerReach);
            float drop = reach * Mathf.Sqrt(Mathf.Max(0, 1 - forward.y * forward.y));
            float bias = forward.y < -.01f ? (battlefield.size.y + drop) / -forward.y : 0;
            float depth = StrategicZoomMath.ProjectHalfExtent(battlefield.extents, forward);
            float overhead = Mathf.Max(cameraDistance, depth + bias + view.nearClipPlane + framingMargin);
            distance = Mathf.Lerp(distance, overhead, blend);
            transform.position = focus - forward * distance;
            view.farClipPlane = Mathf.Max(view.farClipPlane, distance + depth + framingMargin);
            // Render symbols in front of the terrain, keeping enough room for the near plane.
            billboardDepth = Mathf.Max(-depth - bias, view.nearClipPlane + framingMargin - distance);
            projectionSlope = (1 - blend) / distance;

            view.ResetProjectionMatrix();
            view.orthographic = zoomPercent == StrategicZoomMath.MinZoom;
            view.orthographicSize = size;
            if (!view.orthographic)
            {
                view.fieldOfView = fieldOfView;
                if (overview > 0)
                    view.projectionMatrix = StrategicZoomMath.Projection(size, aspect, distance,
                        view.nearClipPlane, view.farClipPlane, blend);
            }
            return size;
        }

        public void ApplyAndSync()
        {
            if (!configured) return;
            float size = Frame(out var billboardDepth, out var projectionSlope);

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
                CameraFocus = focus,
                ProjectionSlope = projectionSlope,
                BillboardDepth = billboardDepth,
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
            float wheel = 0;
            SpectatorView? requested = null;

            var mouse = Mouse.current;
            if (mouse != null)
            {
                bool pick = mouse.leftButton.wasPressedThisFrame && CurrentView == SpectatorView.FullMap;
                bool drag = mouse.middleButton.isPressed || mouse.rightButton.isPressed;
                float scroll = mouse.scroll.ReadValue().y;
                Vector2 pointer = mouse.position.ReadValue();
                if ((pick || drag || scroll != 0) && OnBattlefield(pointer))
                {
                    if (pick) FocusMapPoint(pointer);
                    if (drag) pan -= mouse.delta.ReadValue() * (viewHeight / Mathf.Max(1, spectatorCamera.pixelHeight));
                    wheel = Mathf.Clamp(scroll, -3f, 3f) * .025f;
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
                int step = Axis(zoomIn, zoomOut);
                if (step > 0) requested ??= zoomPercent < StrategicZoomMath.BlendStartZoom
                    ? SpectatorView.Tactical : SpectatorView.Near;
                if (step < 0) requested ??= zoomPercent > StrategicZoomMath.BlendStartZoom
                    ? SpectatorView.Tactical : SpectatorView.FullMap;
            }

            MoveFocus(pan);
            if (requested.HasValue) SetView(requested.Value);
            else if (wheel != 0) ZoomBy(wheel);
            else ApplyAndSync();
        }

        public bool OnBattlefield(Vector2 pointer)
        {
            if (!configured || InputBlocked || !spectatorCamera.pixelRect.Contains(pointer)) return false;
            var panel = HudRoot?.panel;
            if (panel == null) return true;
            pointer.y = Screen.height - pointer.y;
            var hit = panel.Pick(RuntimePanelUtils.ScreenToPanel(panel, pointer));
            return hit == null || hit == HudRoot || !HudRoot.Contains(hit);
        }

        // Unity's perspective ray assumes a pinhole at the transform origin.
        // The blended frustum has a virtual eye behind that origin.
        public Ray ScreenPointToRay(Vector2 pointer)
        {
            if (spectatorCamera.orthographic || zoomPercent >= StrategicZoomMath.BlendStartZoom)
                return spectatorCamera.ScreenPointToRay(pointer);
            Vector3 uv = spectatorCamera.ScreenToViewportPoint(pointer);
            Vector3 offset = (transform.right * ((2 * uv.x - 1) * spectatorCamera.aspect)
                + transform.up * (2 * uv.y - 1)) * spectatorCamera.orthographicSize;
            var projection = spectatorCamera.projectionMatrix;
            Vector3 direction = transform.forward - projection.m32 * offset;
            return new Ray(transform.position + projection.m33 * offset + direction * spectatorCamera.nearClipPlane,
                direction);
        }

        private void FocusMapPoint(Vector2 pointer)
        {
            if (map == null) return;
            // Resolve the overhead ray against the visible surface only. A submerged unit
            // or a tall model under the pointer cannot change where the camera lands.
            var ray = ScreenPointToRay(pointer);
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
            if (delta == Vector2.zero || CurrentView == SpectatorView.FullMap) return;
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
