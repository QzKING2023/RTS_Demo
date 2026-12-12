using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RtsDemo.Presentation
{
    [ExecuteAlways]
    [RequireComponent(typeof(Camera))]
    public sealed class StrategicZoomController : MonoBehaviour
    {
        [SerializeField, Range(StrategicZoomMath.MinZoom, StrategicZoomMath.MaxZoom)]
        private float zoomPercent = StrategicZoomMath.MaxZoom;
        [SerializeField, Min(.01f)] private float framingMargin = StrategicZoomMath.DefaultFramingMargin;
        [SerializeField, Min(1f)] private float iconHeightPixels = 28f;
        [SerializeField, Min(0f)] private float keyboardPanViewHeightsPerSecond = .7f;
        [SerializeField, Min(0f)] private float keyboardZoomPerSecond = .5f;
        [SerializeField, Min(0f)] private float scrollZoomPerNotch = .05f;

        private Camera spectatorCamera;
        private Bounds battlefield;
        private Vector3 focus;
        private float cameraDistance;
        private bool configured;
        private World injectedWorld;
        private World publishedWorld;
        private Entity zoomEntity;
        private bool ownsZoomEntity;

        public float ZoomPercent => zoomPercent;
        public Vector3 FocusPoint => focus;
        public void Recenter()
        {
            if (!configured) return;
            focus = battlefield.center;
            ApplyAndSync();
        }
        public bool InputBlocked { get; set; }

        public void ConfigureBounds(float width, float depth, float maxElevation, World world = null) =>
            ConfigureBounds(new Bounds(new Vector3(width, maxElevation, depth) * .5f,
                new Vector3(width, maxElevation, depth)), world);

        public void ConfigureBounds(Bounds bounds, World world = null)
        {
            spectatorCamera = GetComponent<Camera>();
            battlefield = bounds;
            focus = bounds.center;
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
            focus = new Vector3(worldXZ.x, battlefield.center.y, worldXZ.y);
            if (minZoom.HasValue)
                zoomPercent = Mathf.Clamp(Mathf.Max(zoomPercent, minZoom.Value), StrategicZoomMath.MinZoom, StrategicZoomMath.MaxZoom);
            ApplyAndSync();
        }

        public void ApplyAndSync()
        {
            if (!configured)
                return;

            Vector3 right = transform.right;
            Vector3 up = transform.up;
            Vector3 forward = transform.forward;
            float aspect = spectatorCamera.aspect;
            float fit = StrategicZoomMath.ComputeFitOrthographicSize(battlefield, right, up, aspect, framingMargin);
            float size = StrategicZoomMath.ComputeOrthographicSize(zoomPercent, fit);
            focus = StrategicZoomMath.ClampFocusPoint(focus, zoomPercent, battlefield, right, up, aspect, size);
            float depth = StrategicZoomMath.ProjectHalfExtent(battlefield.extents, forward);
            float distance = Mathf.Max(cameraDistance, depth + spectatorCamera.nearClipPlane + framingMargin);
            transform.position = focus - forward * distance;
            spectatorCamera.orthographic = true;
            spectatorCamera.orthographicSize = size;
            spectatorCamera.farClipPlane = Mathf.Max(spectatorCamera.farClipPlane, distance + depth + framingMargin);

            if (!isActiveAndEnabled)
                return;

            var weights = StrategicZoomMath.ComputeWeights(zoomPercent);
            Publish(new StrategicZoomSingleton
            {
                ZoomPercent = zoomPercent,
                World25DAlpha = weights.World25DAlpha,
                TacticalIconAlpha = weights.TacticalIconAlpha,
                DiegeticBadgesVisible = weights.DiegeticBadgesVisible ? (byte)1 : (byte)0,
                IconWorldScale = StrategicZoomMath.ComputeIconWorldScale(size, spectatorCamera.pixelHeight,
                    iconHeightPixels / TacticalIconMeshLibrary.NominalHeight),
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
            float zoomDelta = 0f;

            var mouse = Mouse.current;
            if (mouse != null)
            {
                zoomDelta += mouse.scroll.ReadValue().y * scrollZoomPerNotch;
                if (mouse.middleButton.isPressed || mouse.rightButton.isPressed)
                    pan -= mouse.delta.ReadValue() * (viewHeight / Mathf.Max(1, spectatorCamera.pixelHeight));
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

                bool zoomIn = keyboard.eKey.isPressed || keyboard.equalsKey.isPressed || keyboard.numpadPlusKey.isPressed;
                bool zoomOut = keyboard.qKey.isPressed || keyboard.minusKey.isPressed || keyboard.numpadMinusKey.isPressed;
                zoomDelta += Axis(zoomIn, zoomOut) * keyboardZoomPerSecond * dt;
            }

            MoveFocus(pan);
            zoomPercent = Mathf.Clamp(zoomPercent + zoomDelta, StrategicZoomMath.MinZoom, StrategicZoomMath.MaxZoom);
            ApplyAndSync();
        }

        private static int Axis(bool positive, bool negative) => (positive ? 1 : 0) - (negative ? 1 : 0);

        private void MoveFocus(Vector2 delta) => focus += transform.right * delta.x + transform.up * delta.y;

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
