using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace RtsDemo.Units
{
    public sealed class UnitCatalogAuthoring : MonoBehaviour
    {
        public UnitCatalogAsset Catalog;
    }

    public sealed class UnitCatalogBaker : Baker<UnitCatalogAuthoring>
    {
        public override void Bake(UnitCatalogAuthoring authoring)
        {
            var catalog = authoring.Catalog;
            DependsOn(catalog);
            if (catalog != null && catalog.Definitions != null)
            {
                foreach (var definition in catalog.Definitions)
                    DependsOn(definition);
            }

            var blob = UnitCatalogBlob.Create(catalog, Allocator.Persistent);
            AddBlobAsset(ref blob, out _);
            AddComponent(GetEntity(TransformUsageFlags.None), new UnitCatalogSingleton { Catalog = blob });
        }
    }
}
