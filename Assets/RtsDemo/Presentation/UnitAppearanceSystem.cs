using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Transforms;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RtsDemo.Presentation
{
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateAfter(typeof(UnitVisualSystem))]
    public partial class UnitAppearanceSystem : SystemBase
    {
        private sealed class Binding
        {
            public Entity Chassis;
            public UnitAppearance Prefab, Instance;

            public void Release()
            {
                if (Instance == null) return;
                // Destroy is deferred. Suppress the whole hierarchy, including shadows, now.
                Instance.gameObject.SetActive(false);
                Object.Destroy(Instance.gameObject);
                Instance = null;
            }
        }

        private readonly Dictionary<ushort, UnitAppearance> definitions = new();
        private readonly List<Binding> bindings = new();

        internal void Bind(IEnumerable<UnitAppearance> appearances)
        {
            Clear();
            foreach (var prefab in appearances)
                if (prefab != null && !definitions.TryAdd(prefab.UnitId, prefab))
                    throw new ArgumentException($"Duplicate appearance for Unit ID {prefab.UnitId}.");
        }

        internal UnitAppearance Find(ushort id) => definitions.GetValueOrDefault(id);

        internal void Track(Entity chassis, UnitAppearance prefab) =>
            bindings.Add(new Binding { Chassis = chassis, Prefab = prefab });

        protected override void OnUpdate()
        {
            // Consume only the pose, visibility and palette already authorized for this view.
            for (int i = bindings.Count - 1; i >= 0; i--)
            {
                var binding = bindings[i];
                var chassis = binding.Chassis;
                if (!EntityManager.Exists(chassis))
                {
                    binding.Release();
                    bindings[i] = bindings[^1];
                    bindings.RemoveAt(bindings.Count - 1);
                    continue;
                }
                var visual = EntityManager.GetComponentData<UnitVisualParams>(chassis).Value;
                if (visual.x <= .001f)
                {
                    binding.Release();
                    continue;
                }
                var pose = EntityManager.GetComponentData<LocalTransform>(chassis);
                var color = EntityManager.GetComponentData<UnitSeatColor>(chassis).Value;
                if (binding.Instance == null)
                    binding.Instance = Object.Instantiate(binding.Prefab);
                var model = binding.Instance;
                model.transform.SetPositionAndRotation(pose.Position, pose.Rotation);
                model.transform.localScale = Vector3.one * pose.Scale;
                model.SetColors(color, visual);
            }
        }

        internal void Clear()
        {
            foreach (var binding in bindings)
                binding.Release();
            bindings.Clear();
            definitions.Clear();
        }

        protected override void OnDestroy() => Clear();
    }
}
