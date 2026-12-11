using System;
using UnityEngine;

namespace RtsDemo.Units
{
    [CreateAssetMenu(menuName = "RTS Demo/Unit Catalog")]
    public sealed class UnitCatalogAsset : ScriptableObject
    {
        public UnitDefinitionAsset[] Definitions = Array.Empty<UnitDefinitionAsset>();
    }
}
