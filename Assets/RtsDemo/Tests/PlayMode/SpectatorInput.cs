#if UNITY_EDITOR
using System;
using System.Collections;
using NUnit.Framework;
using RtsDemo.Presentation;
using Unity.Entities;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace RtsDemo.Tests.PlayMode
{
    // The batch editor has no focused Game view. Queue normal Input System events there.
    internal sealed class SpectatorInput : IDisposable
    {
        private readonly InputSettings settings = InputSystem.settings;
        private readonly InputSettings.EditorInputBehaviorInPlayMode editor;
        private readonly InputSettings.BackgroundBehavior background;
        public readonly Keyboard Keyboard;
        public readonly Mouse Mouse;

        public SpectatorInput()
        {
            editor = settings.editorInputBehaviorInPlayMode;
            background = settings.backgroundBehavior;
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            Keyboard = InputSystem.AddDevice<Keyboard>();
            Mouse = InputSystem.AddDevice<Mouse>();
        }

        public void Roll(Vector2 position, float steps) => InputSystem.QueueStateEvent(Mouse,
            new MouseState { position = position, scroll = Vector2.up * steps });

        public IEnumerator Click(Vector2 position)
        {
            var state = new MouseState { position = position };
            InputSystem.QueueStateEvent(Mouse, state.WithButton(MouseButton.Left));
            yield return null;
            InputSystem.QueueStateEvent(Mouse, state.WithButton(MouseButton.Left, false));
            yield return null;
        }

        public IEnumerator BeginPullback(Camera view)
        {
            var zoom = view.GetComponent<StrategicZoomController>();
            InputSystem.QueueStateEvent(Mouse, new MouseState { position = view.pixelRect.center, scroll = Vector2.down * 3 });
            yield return null;
            Assert.That(zoom.ZoomPercent, Is.GreaterThan(.925f).And.LessThan(1f));
        }

        public IEnumerator WheelRoundTrip(Vector2 point, StrategicZoomController zoom, Entity followed)
        {
            for (int i = 0; i < 24; ++i)
            {
                var wheel = Vector2.up * (i < 12 ? -3 : 3);
                InputSystem.QueueStateEvent(Mouse, new MouseState { position = point, scroll = wheel });
                yield return null;
                // Reverse on the first frame targeting full map, before it is displayed.
                if (i == 10 || i == 23) yield return new WaitForSecondsRealtime(.21f);
                if (i == 11) Assert.That(zoom.ZoomPercent, Is.GreaterThan(.15f).And.LessThan(.17501f));
                Assert.That(zoom.FollowedUnit, Is.EqualTo(followed));
            }
            Assert.That(zoom.CurrentView, Is.EqualTo(SpectatorView.Near));
        }

        public void Dispose()
        {
            InputSystem.RemoveDevice(Mouse);
            InputSystem.RemoveDevice(Keyboard);
            settings.editorInputBehaviorInPlayMode = editor;
            settings.backgroundBehavior = background;
        }
    }
}
#endif
