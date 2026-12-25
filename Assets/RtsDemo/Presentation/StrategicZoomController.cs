using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UIElements;

namespace RtsDemo.Presentation
{
    public enum SpectatorView { Near, Tactical, FullMap }

    [ExecuteAlways]
    [DefaultExecutionOrder(-10)]
    [RequireComponent(typeof(Camera))]
    public sealed partial class StrategicZoomController : MonoBehaviour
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
        private bool leftHeld, dragging, panning;
        private Vector2 down, previous;
        private float yaw;
        private float? manualPitch;
        private float? wheelTarget;
        private (Vector2 pointer, Vector3 point)? wheelAnchor;
        private float wheelStart;
        private double wheelStartTime;
        private uint selectionContinuity;
        private double clickDeadline;
        private double memberRetryDeadline;
        private Vector2 memberClick;
        private readonly System.Collections.Generic.Dictionary<Entity, float> structures = new();
        private BlobAssetReference<MapBlueprintBlob> terrainBlob;
        private Vector3? orbitCenter;
        private bool canOrbitBelow;
        private float orbitRadius;

        internal void RegisterStructure(Entity unit, float radius) => structures[unit] = radius;

        public float ZoomPercent => zoomPercent;
        public Entity SelectedUnit { get; private set; }
        public Entity FollowedUnit { get; private set; }
        public string SelectionDetails
        {
            get
            {
                if (!TryGetSelection(out _)) return string.Empty;
                var manager = publishedWorld.EntityManager;
                var identity = manager.GetComponentData<UnitIdentity>(SelectedUnit);
                using var catalogs = manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
                var catalog = catalogs.GetSingleton<UnitCatalogSingleton>().Catalog;
                var band = catalog.Value.GetByIndex(identity.CatalogIndex).Space.Band;
                float height = manager.GetComponentData<UnitPose>(SelectedUnit).Elevation;
                return $"{identity.Domain}  {band}  ·  Sim Y {height:F2}";
            }
        }

        public bool IsChasing { get; private set; }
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
            expanded = null;
            orbitCenter = null;
            StopFollowing();
            CancelWheel();
            focus = battlefield.center;
            location = new Vector2(focus.x, focus.z);
            ApplyAndSync();
        }
        public bool InputBlocked { get; set; }
        internal VisualElement HudRoot { get; set; }
        internal int OutputWidth => spectatorCamera.targetTexture != null ? spectatorCamera.targetTexture.width : Screen.width;
        private int OutputHeight => spectatorCamera.targetTexture != null ? spectatorCamera.targetTexture.height : Screen.height;

        public void ConfigureBounds(float width, float depth, float maxElevation, World world = null) =>
            ConfigureBounds(new Bounds(new Vector3(width, maxElevation, depth) * .5f,
                new Vector3(width, maxElevation, depth)), world);

        public void ConfigureBounds(Bounds bounds, World world = null, MapBlueprint terrain = null)
        {
            CancelWheel();
            spectatorCamera = GetComponent<Camera>();
            map = terrain;
            battlefield = bounds;
            focus = bounds.center;
            location = new Vector2(focus.x, focus.z);
            overviewRotation = transform.rotation;
            yaw = 0;
            manualPitch = null;
            cameraDistance = Vector3.Dot(focus - transform.position, transform.forward);
            injectedWorld = world;
            if (world != null && world.IsCreated)
            {
                using var maps = world.EntityManager.CreateEntityQuery(typeof(MapBlueprintSingleton));
                if (!maps.IsEmptyIgnoreFilter) terrainBlob = maps.GetSingleton<MapBlueprintSingleton>().Blueprint;
            }
            configured = true;
            ApplyAndSync();
        }

        public void SetZoom(float zoom)
        {
            CancelWheel();
            zoomPercent = Mathf.Clamp(zoom, StrategicZoomMath.MinZoom, StrategicZoomMath.MaxZoom);
            ApplyAndSync();
        }

        public void SetView(SpectatorView view, Vector2? worldXZ = null)
        {
            if (!configured) return;
            CancelWheel();
            if (worldXZ.HasValue)
            {
                orbitCenter = null;
                StopFollowing();
                location = worldXZ.Value;
            }
            expanded = null;
            zoomPercent = view switch
            {
                SpectatorView.Near => StrategicZoomMath.MaxZoom,
                SpectatorView.Tactical => StrategicZoomMath.BlendStartZoom,
                _ => StrategicZoomMath.MinZoom
            };
            ApplyAndSync();
        }

        public void ZoomBy(float delta) => SetZoom(StepZoom(zoomPercent, delta));

        private static float StepZoom(float current, float delta)
        {
            // A full wheel traversal is 34 increments. Absorb only endpoint roundoff.
            const float tolerance = 1e-6f;
            float next = current + delta;
            if (next < StrategicZoomMath.MinZoom + tolerance) next = StrategicZoomMath.MinZoom;
            if (next > StrategicZoomMath.MaxZoom - tolerance) next = StrategicZoomMath.MaxZoom;
            return next;
        }

        private void CancelWheel()
        {
            rolls.Clear();
            wheelTarget = null;
            wheelAnchor = null;
        }

        private void ApplyRoll(Vector2 pointer, float steps)
        {
            if (!OnBattlefield(pointer)) return;
            bool onMap = TryGetSurfacePoint(pointer, out var point);
            if (CurrentView == SpectatorView.FullMap)
            {
                if (!onMap) return;
                if (steps > 0)
                {
                    StopFollowing();
                    orbitCenter = null;
                    yaw = 0;
                    manualPitch = null;
                }
            }
            // Release freezes the last legal framing until a new gesture. Only
            // an intentional orbit should keep its local pivot after follow ends.
            if (FollowedUnit == Entity.Null && !manualPitch.HasValue)
                orbitCenter = null;
            wheelAnchor = onMap && !orbitCenter.HasValue ? (pointer, point) : null;
            float delta = Mathf.Clamp(steps, -3f, 3f) * .025f;
            // Accumulate detents in one direction. Reverse from the visible frame,
            // discarding any untravelled distance from the previous gesture.
            float basis = wheelTarget ?? zoomPercent;
            if ((basis - zoomPercent) * delta < 0) basis = zoomPercent;
            float next = StepZoom(basis, delta);
            if (basis != next || wheelTarget.HasValue && next == zoomPercent)
            {
                wheelTarget = next;
                wheelStart = zoomPercent;
                wheelStartTime = Time.unscaledTimeAsDouble - Mathf.Min(Time.unscaledDeltaTime, 1f / 60);
            }
        }

        private void AdvanceWheel()
        {
            if (!wheelTarget.HasValue) { wheelAnchor = null; return; }
            const float duration = .12f;
            float remaining = 1 - Mathf.Clamp01((float)(Time.unscaledTimeAsDouble - wheelStartTime) / duration);
            float target = wheelTarget.Value;
            zoomPercent = Mathf.Lerp(target, wheelStart, remaining * remaining);

        }

        // Pan is expressed in world units on the camera's right/up plane.
        public void Pan(Vector2 delta)
        {
            MoveFocus(delta);
            ApplyAndSync();
        }

        public void FocusWorldPosition(Vector2 worldXZ, float? minZoom = null)
        {
            if (!configured) return;
            expanded = null;
            orbitCenter = null;
            StopFollowing();
            CancelWheel();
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

        // Keep the focus above ground without stepping up a sheer bank in one frame.
        // Sample the nearest point of neighbouring cells and approach higher surfaces
        // along a 1:1 slope. Picking and unit guides still use the exact terrain.
        private float FocusHeight(Vector2 xz)
        {
            float2 grid = new float2(xz.x, xz.y) / map.CellSize;
            int2 center = (int2)math.floor(grid);
            float height = map.WaterY;
            for (int z = math.max(0, center.y - 1); z <= math.min(map.Size.y - 1, center.y + 1); ++z)
            for (int x = math.max(0, center.x - 1); x <= math.min(map.Size.x - 1, center.x + 1); ++x)
            {
                var cell = new int2(x, z);
                var offset = grid - cell;
                var nearest = math.saturate(offset);
                float surface = MapQuery.SurfaceHeight(map[cell], nearest, map.Elevations);
                height = math.max(height, surface - math.distance(offset, nearest) * map.CellSize);
            }
            return height;
        }


        private float Frame(out float billboardDepth, out float projectionSlope, out float localWeight)
        {
            location.x = Mathf.Clamp(location.x, battlefield.min.x, battlefield.max.x);
            location.y = Mathf.Clamp(location.y, battlefield.min.z, battlefield.max.z);
            var local = orbitCenter ?? new Vector3(location.x, map == null ? battlefield.center.y : FocusHeight(location) + .6f, location.y);

            var view = spectatorCamera;
            float aspect = view.aspect;
            float markerReach = iconHeightPixels + 1;
            int shortEdge = Mathf.Min(view.pixelWidth, view.pixelHeight);
            float fit = StrategicZoomMath.ComputeFitOrthographicSize(battlefield, overviewRotation * Vector3.right,
                overviewRotation * Vector3.up, aspect, framingMargin);
            fit /= Mathf.Max(.5f, 1 - 2 * markerReach / Mathf.Max(1, shortEdge));

            float tactical = StrategicZoomMath.BlendStartZoom;
            float overview = Mathf.InverseLerp(tactical, StrategicZoomMath.MinZoom, zoomPercent);
            float blend = Mathf.SmoothStep(0, 1, overview);
            float closeSize = orbitCenter.HasValue ? Mathf.Max(2, orbitRadius * 3.5f) : 7.5f;
            float size = Mathf.Lerp(13f, closeSize, Detail) / Mathf.Min(16f / 9, aspect);
            // Grow the field of view geometrically. Recenter in screen space so even a
            // corner of the map remains in view as the remembered location moves off axis.
            size *= Mathf.Pow(fit / size, overview);
            localWeight = 1 - blend * size / fit;
            focus = overview == 1 ? battlefield.center : Vector3.Lerp(local, battlefield.center, blend * size / fit);

            const float fieldOfView = 40;
            float distance = size / Mathf.Tan(fieldOfView * .5f * Mathf.Deg2Rad);
            float pitch = Mathf.Clamp(manualPitch ?? DefaultPitch, MinimumPitch, 85f);
            var rotation = BlendOverview(pitch, blend);
            Vector3 forward = rotation * Vector3.forward;
            float reach = StrategicZoomMath.ComputeIconWorldScale(size, view.pixelHeight, markerReach);
            float FrontDepth(Vector3 axis)
            {
                float drop = reach * Mathf.Sqrt(Mathf.Max(0, 1 - axis.y * axis.y));
                float bias = axis.y < -.01f ? (battlefield.size.y + drop) / -axis.y : 0;
                return StrategicZoomMath.ProjectHalfExtent(battlefield.extents, axis) + bias;
            }
            float overhead = Mathf.Max(cameraDistance, FrontDepth(forward) + view.nearClipPlane + framingMargin);
            distance = Mathf.Lerp(distance, overhead, blend);
            if (blend < 1) rotation = ClearOrbit(rotation, distance, local);
            forward = rotation * Vector3.forward;
            float depth = StrategicZoomMath.ProjectHalfExtent(battlefield.extents, forward);
            transform.SetPositionAndRotation(focus - forward * distance, rotation);
            view.farClipPlane = Mathf.Max(view.farClipPlane, distance + depth + framingMargin);
            // Render symbols in front of the terrain, keeping enough room for the near plane.
            billboardDepth = Mathf.Max(-FrontDepth(forward), view.nearClipPlane + framingMargin - distance);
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

        private Quaternion BlendOverview(float pitch, float blend)
        {
            // Keep the same arc throughout a zoom. Re-selecting the shortest arc when
            // the target crosses due south flips the intermediate view by up to 180°.
            var overview = overviewRotation.eulerAngles;
            if (blend == 0 || blend == 1)
                yaw = overview.y + Mathf.DeltaAngle(overview.y, yaw - 8) + 8;
            if (blend == 1) return overviewRotation;
            return Quaternion.Euler(Mathf.LerpAngle(pitch, overview.x, blend),
                Mathf.Lerp(yaw - 8, overview.y, blend), Mathf.LerpAngle(0, overview.z, blend));
        }

        public void ApplyAndSync() => ApplyAndSync(false);

        private void ApplyAndSync(bool updateChase)
        {
            if (!configured) return;
            if (FollowedUnit != Entity.Null && TryGetSelection(out var pose))
            {
                CenterOnSelection(pose);
                if (updateChase) Chase(pose);
            }
            float size = Frame(out var billboardDepth, out var projectionSlope, out float localWeight);
            if (wheelAnchor is { } anchor && !orbitCenter.HasValue && localWeight > .0001f &&
                CompensateWheel(anchor.pointer, anchor.point, localWeight))
                size = Frame(out billboardDepth, out projectionSlope, out _);

            if (zoomPercent == wheelTarget) CancelWheel();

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
                WaterImmersion = map == null ? 0 : Mathf.SmoothStep(0, 1, .5f + 2 * (map.WaterY - transform.position.y)),
                SelectedUnit = SelectedUnit,
                SelectionContinuity = selectionContinuity,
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

        private static int wheelListeners;
        private static bool previousMergingDisabled;
        private bool listening;
        private readonly System.Collections.Generic.List<(Vector2 pointer, float steps)> rolls = new();

        private void OnEnable()
        {
            ApplyAndSync();
            if (!Application.IsPlaying(gameObject)) return;
            // FastMouse otherwise merges scroll into a later motion before onEvent.
            if (wheelListeners++ == 0)
            {
                previousMergingDisabled = InputSystem.settings.disableRedundantEventsMerging;
                InputSystem.settings.disableRedundantEventsMerging = true;
            }
            InputSystem.onEvent += CaptureWheel;
            listening = true;
        }

        private void CaptureWheel(InputEventPtr input, InputDevice device)
        {
            if (!configured || InputBlocked || input.handled || device is not Mouse mouse ||
                !(input.IsA<StateEvent>() || input.IsA<DeltaStateEvent>())) return;
            if (!mouse.scroll.y.ReadValueFromEvent(input, out float steps) || steps == 0) return;
            if (!mouse.position.ReadValueFromEvent(input, out Vector2 pointer))
                pointer = mouse.position.ReadValue();
            rolls.Add((pointer, steps));
        }

        // ECS simulation runs after MonoBehaviour.Update. Publish the final camera before
        // HUD LateUpdate and the ECS presentation group draw this same interpolated pose.
        private void LateUpdate()
        {
            if (FollowedUnit != Entity.Null) ApplyAndSync(IsChasing && !(leftHeld && dragging));
            ProjectUnits();
            LayoutSymbols();
        }

        private void Chase(UnitPose pose)
        {
            // Movement commits its last travel heading even at rest. Use that interpolated
            // heading, independent of any mesh animation. Integrate once per display frame.
            float dt = Mathf.Min(Time.unscaledDeltaTime, .04f);
            float response = 1 - Mathf.Exp(-6 * dt);
            float turn = Mathf.DeltaAngle(yaw - 8, pose.HeadingRadians * Mathf.Rad2Deg);
            yaw += Mathf.Clamp(turn * response, -210 * dt, 210 * dt);
            if (manualPitch is float pitch)
            {
                float next = Mathf.Lerp(pitch, DefaultPitch, response);
                manualPitch = Mathf.Abs(next - DefaultPitch) < .01f ? null : next;
            }
        }

        private void Update()
        {
            if (!configured || !Application.IsPlaying(gameObject)) return;
            TryGetSelection(out _);
            if (InputBlocked)
            {
                rolls.Clear();
                if (wheelTarget.HasValue)
                {
                    AdvanceWheel();
                    if (FollowedUnit == Entity.Null) ApplyAndSync();
                }
                leftHeld = panning = false;
                clickDeadline = 0;
                return;
            }

            float dt = Time.unscaledDeltaTime;
            float viewHeight = 2f * spectatorCamera.orthographicSize;
            Vector2 pan = Vector2.zero;
            SpectatorView? requested = null;

            var mouse = Mouse.current;
            if (mouse != null)
            {
                Vector2 pointer = mouse.position.ReadValue();
                if (mouse.rightButton.wasPressedThisFrame || mouse.middleButton.wasPressedThisFrame)
                {
                    panning = OnBattlefield(pointer);
                    clickDeadline = 0;
                    leftHeld = false;
                    previous = pointer;
                }
                if (panning)
                {
                    if (OnBattlefield(pointer))
                        pan -= (pointer - previous) * (viewHeight / Mathf.Max(1, spectatorCamera.pixelHeight));
                    panning = mouse.middleButton.isPressed || mouse.rightButton.isPressed;
                }
                else
                {
                    if (mouse.leftButton.wasPressedThisFrame)
                    {
                        leftHeld = OnBattlefield(pointer);
                        if (!leftHeld) clickDeadline = 0;
                        dragging = false;
                        down = previous = pointer;
                    }
                    if (leftHeld && !OnBattlefield(pointer)) leftHeld = false;
                    if (leftHeld)
                    {
                        if (dragging || (pointer - down).sqrMagnitude >= 25)
                        {
                            clickDeadline = 0;
                            if (!dragging && CurrentView != SpectatorView.FullMap && FollowedUnit == Entity.Null && TryGetSelection(out var pose))
                                CenterOnSelection(pose);
                            dragging = true;
                            Orbit(pointer - previous);
                        }
                        if (mouse.leftButton.wasReleasedThisFrame)
                        {
                            leftHeld = false;
                            if (!dragging) Click(pointer);
                        }
                    }
                }
                previous = pointer;
            }
            foreach (var roll in rolls) ApplyRoll(roll.pointer, roll.steps);
            rolls.Clear();

            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.escapeKey.wasPressedThisFrame) StopFollowing();
                if (keyboard.fKey.wasPressedThisFrame && FollowedUnit != Entity.Null)
                    IsChasing = !IsChasing;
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
            else
            {
                AdvanceWheel();
                if (FollowedUnit == Entity.Null) ApplyAndSync();
            }
        }

        public bool OnBattlefield(Vector2 pointer)
        {
            if (!configured || InputBlocked || !spectatorCamera.pixelRect.Contains(pointer)) return false;
            var panel = HudRoot?.panel;
            if (panel == null) return true;
            pointer.y = OutputHeight - pointer.y;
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

        private void CenterOnSelection(UnitPose pose)
        {
            location = pose.Position;
            orbitCenter = pose.Center;
            canOrbitBelow = publishedWorld.EntityManager.GetComponentData<UnitIdentity>(SelectedUnit).Domain != Core.CombatDomain.Land;
            orbitRadius = SelectionRadius();
        }

        private float SelectionRadius()
        {
            var manager = publishedWorld.EntityManager;
            if (manager.HasComponent<MotherMassState>(SelectedUnit))
                return MotherMassRules.Radius(manager.GetComponentData<MotherMassState>(SelectedUnit).CurrentMass);
            var chassis = manager.GetComponentData<UnitLayerLinks>(SelectedUnit).ChassisEntity;
            return manager.GetComponentData<Unity.Transforms.LocalTransform>(chassis).Scale;
        }

        private float Detail => Mathf.InverseLerp(StrategicZoomMath.BlendStartZoom, StrategicZoomMath.MaxZoom, zoomPercent);
        private float DefaultPitch => orbitCenter.HasValue ? Mathf.Lerp(46f, 17f, Detail) : Mathf.Lerp(65f, 55f, Detail);
        private float MinimumPitch => orbitCenter.HasValue && canOrbitBelow ? Mathf.Lerp(5f, -40f, Detail) : 5f;

        private void Orbit(Vector2 delta)
        {
            if (CurrentView == SpectatorView.FullMap) return;
            CancelWheel();
            yaw += delta.x * .3f;
            manualPitch = Mathf.Clamp((manualPitch ?? DefaultPitch) - delta.y * .25f, MinimumPitch, 85f);
        }

        private Quaternion ClearOrbit(Quaternion rotation, float distance, Vector3 local)
        {
            if (!terrainBlob.IsCreated || publishedWorld == null || !publishedWorld.IsCreated) return rotation;
            float margin = spectatorCamera.nearClipPlane + .12f;
            float pitch = Mathf.Asin(-(rotation * Vector3.forward).y) * Mathf.Rad2Deg;
            Quaternion At(float angle) => rotation * Quaternion.Euler(angle - pitch, 0, 0);

            bool Blocked(float angle)
            {
                var offset = At(angle) * Vector3.back * distance;
                // Recentring can carry the mathematical focus inside a cliff. The
                // terrain sightline starts at the actual subject and ends at the eye.
                if (MapQuery.IsBallisticPathBlocked(ref terrainBlob.Value,
                    local - Vector3.up * Mathf.Min(.2f, margin), focus + offset - local, 0, 1)) return true;
                var segment = new Ray(focus, offset);
                foreach (var pair in structures)
                {
                    if (!SpectatorMotion.TryGetPose(publishedWorld.EntityManager, pair.Key, out var pose, out _)) continue;
                    var bounds = new Bounds(pose.Center, Vector3.one * (pair.Value * 2.5f + 2 * margin));
                    if (!bounds.Contains(focus) && bounds.IntersectRay(segment, out float hit) && hit <= distance)
                        return true;
                }
                return false;
            }

            float rise = terrainBlob.Value.Elevations.SeabedY + margin - focus.y;
            float clear = Mathf.Max(pitch, Mathf.Asin(Mathf.Clamp(rise / distance, -1, 1)) * Mathf.Rad2Deg);
            if (Blocked(clear))
            {
                float low = clear;
                clear = 89;
                for (int i = 0; i < 13; ++i)
                {
                    float mid = (low + clear) * .5f;
                    if (Blocked(mid)) low = mid;
                    else clear = mid;
                }
            }
            // Once only symbols remain, ease the correction out towards north-up.
            float weight = Mathf.InverseLerp(StrategicZoomMath.MinZoom, StrategicZoomMath.BlendEndZoom, zoomPercent);
            return At(Mathf.SmoothStep(pitch, clear, weight));
        }

        private void Click(Vector2 pointer)
        {
            if (publishedWorld != null && publishedWorld.IsCreated)
            {
                // A revoked identity clears selection immediately. Still consume its
                // second click if another member has since inherited this slot.
                bool retry = Time.unscaledTimeAsDouble < memberRetryDeadline &&
                    (pointer - memberClick).sqrMagnitude < 25;
                memberRetryDeadline = 0;
                if (!retry && ClickBadge(pointer)) return;
                var unit = SpectatorPicking.Pick(publishedWorld.EntityManager, spectatorCamera,
                    pointer, ScreenPointToRay(pointer), projections);
                if (retry && (unit == Entity.Null || unit != SelectedUnit)) return;
                if (unit != Entity.Null)
                {
                    bool twice = unit == SelectedUnit && Time.unscaledTimeAsDouble < clickDeadline;
                    if (!twice && expanded != null)
                    {
                        memberClick = pointer;
                        memberRetryDeadline = Time.unscaledTimeAsDouble + .4;
                    }
                    Select(unit, twice);
                    return;
                }
            }
            clickDeadline = 0;
            if (expanded != null)
            {
                expanded = null;
                return;
            }
            if (CurrentView == SpectatorView.FullMap) FocusMapPoint(pointer);
        }

        private void Select(Entity unit, bool doubleClick)
        {
            if (!SpectatorMotion.TryGetPose(publishedWorld.EntityManager, unit, out _, out var continuity))
            {
                ClearSelection();
                return;
            }
            if (SelectedUnit != unit) StopFollowing();
            SelectedUnit = unit;
            selectionContinuity = continuity;
            clickDeadline = doubleClick ? 0 : Time.unscaledTimeAsDouble + .4;
            if (!doubleClick) return;
            FollowedUnit = unit;
            IsChasing = publishedWorld.EntityManager.GetComponentData<UnitIdentity>(unit).Domain == Core.CombatDomain.Air;
            SetView(SpectatorView.Near);
        }

        internal void RevalidateSelection() => TryGetSelection(out _);

        private bool TryGetSelection(out UnitPose pose)
        {
            pose = default;
            if (SelectedUnit == Entity.Null) return false;
            if (publishedWorld != null && publishedWorld.IsCreated &&
                SpectatorMotion.TryGetPose(publishedWorld.EntityManager, SelectedUnit, out pose, out uint current) &&
                current == selectionContinuity) return true;
            // Freeze the last legal framing as a point in space. No further target samples.
            ClearSelection();
            return false;
        }

        private void StopFollowing()
        {
            clickDeadline = 0;
            if (FollowedUnit == Entity.Null) return;
            SelectedUnit = FollowedUnit = Entity.Null;
            selectionContinuity = 0;
            IsChasing = false;
            // A map-wide view has no local focus to preserve on release.
            if (CurrentView != SpectatorView.FullMap) return;
            orbitCenter = null;
            location = new Vector2(battlefield.center.x, battlefield.center.z);
        }

        private void ClearSelection()
        {
            StopFollowing();
            SelectedUnit = Entity.Null;
            selectionContinuity = 0;
        }

        internal bool TryGetMarker(out Vector2 point, out float radius)
        {
            point = default;
            radius = 0;
            if (!TryGetSelection(out var pose)) return false;
            var center = spectatorCamera.WorldToScreenPoint(pose.Center);
            if (center.z <= spectatorCamera.nearClipPlane || !spectatorCamera.pixelRect.Contains(center)) return false;
            if (projections.TryGetValue(SelectedUnit, out var item) && item.SymbolBounds.width > 0)
            {
                point = new Vector2(item.DisplayCenter.x, OutputHeight - item.DisplayCenter.y);
                radius = iconHeightPixels * .65f;
                return true;
            }
            point = new Vector2(center.x, OutputHeight - center.y);
            float scale = SelectionRadius();
            var edge = spectatorCamera.WorldToScreenPoint((Vector3)pose.Center + transform.right * scale);
            radius = Mathf.Max(iconHeightPixels * .65f, (edge.x - center.x) * 1.35f + 3);
            return true;
        }

        private void FocusMapPoint(Vector2 pointer)
        {
            if (TryGetSurfacePoint(pointer, out var point))
                SetView(SpectatorView.Tactical, new Vector2(point.x, point.z));
        }

        private bool TryGetSurfacePoint(Vector2 pointer, out Vector3 point)
        {
            point = default;
            if (map == null || !terrainBlob.IsCreated) return false;
            var ray = ScreenPointToRay(pointer);
            if (ray.direction.y >= 0 || !battlefield.IntersectRay(ray, out float entry)) return false;
            // Start inside the grid, then take the first ramp, cliff or land hit before water.
            var start = ray.GetPoint(Mathf.Max(0, entry) + .0001f);
            float travel = (map.WaterY - start.y) / ray.direction.y;
            if (travel < 0) return false;
            if (MapQuery.TryGetBallisticTerrainHit(ref terrainBlob.Value, start, ray.direction, 0, travel, out float hit))
                travel = hit;
            point = start + ray.direction * travel;
            return battlefield.Contains(point);
        }

        private bool CompensateWheel(Vector2 pointer, Vector3 point, float localWeight)
        {
            var ray = ScreenPointToRay(pointer);
            if (ray.direction.y >= -.001f) return false;
            // Translating the camera translates its entire ray. Undo overview recentering
            // to express that translation in local map units, accounting for sloped ground.
            var offset = (point - ray.GetPoint((point.y - ray.origin.y) / ray.direction.y)) / localWeight;
            var flat = location + new Vector2(offset.x, offset.z);
            var slope = new Vector2(ray.direction.x, ray.direction.z) / ray.direction.y;
            float initial = FocusHeight(location);
            float low = map.WaterY, high = map.Elevations.PlateauY;
            Vector2 next = flat;
            if (FocusHeight(flat) == initial)
            {
                location = flat;
                return true;
            }
            for (int i = 0; i < 16; ++i)
            {
                float height = (low + high) * .5f;
                next = flat + slope * (height - initial);
                if (height > FocusHeight(next)) high = height;
                else low = height;
            }
            location = next;
            return true;
        }

        private static int Axis(bool positive, bool negative) => (positive ? 1 : 0) - (negative ? 1 : 0);

        private void MoveFocus(Vector2 delta)
        {
            if (delta == Vector2.zero) return;
            CancelWheel();
            StopFollowing();
            if (CurrentView == SpectatorView.FullMap) return;
            orbitCenter = null;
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

        private void OnDisable()
        {
            if (listening)
            {
                InputSystem.onEvent -= CaptureWheel;
                listening = false;
                if (--wheelListeners == 0)
                    InputSystem.settings.disableRedundantEventsMerging = previousMergingDisabled;
            }
            CancelWheel();
            structures.Clear();
            projections.Clear();
            previousSymbols.Clear();
            groups.Clear();
            memberRetryDeadline = 0;
            expanded = null;
            terrainBlob = default;
            orbitCenter = null;
            leftHeld = panning = false;
            ClearSelection();
            ReleaseSingleton();
        }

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
