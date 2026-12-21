using System;
using System.Collections.Generic;
using System.Globalization;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    internal sealed partial class AlliedReplay
    {
        // 两条路径使用同一个字段模板。只复用相同值和格式的文本，不留存单位、命令或事件。
        string Csv(FormattableString row) =>
            format == null ? FormattableString.Invariant(row) : row.ToString(format);

        sealed class ReplayFormat : IFormatProvider, ICustomFormatter
        {
            const int Slots = 4096;
            const uint Mask = Slots - 1;
            static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
            readonly Dictionary<Enum, string> labels = new();
            readonly (uint Key, string Text)[] integers = new (uint, string)[Slots];
            readonly (uint Bits, string Text)[] floats = new (uint, string)[Slots];

            public object GetFormat(Type type) =>
                type == typeof(ICustomFormatter) ? this : Invariant.GetFormat(type);

            public string Label(Enum value)
            {
                if (!labels.TryGetValue(value, out var text)) labels.Add(value, text = value.ToString());
                return text;
            }

            public string Format(string specifier, object value, IFormatProvider provider)
            {
                if (specifier == "R" && value is float number)
                {
                    // 坐标、速度等在多张表里重复出现。按原始位区分正负零，冲突时覆盖旧值。
                    uint bits = math.asuint(number);
                    ref var slot = ref floats[(int)((bits ^ bits >> 12 ^ bits >> 21) & Mask)];
                    if (slot.Text == null || slot.Bits != bits) slot = (bits, number.ToString("R", Invariant));
                    return slot.Text;
                }
                // 返回 null 时由标准格式化器按原格式处理，包括所有双精度账目和其他精度要求。
                if (!string.IsNullOrEmpty(specifier)) return null;
                if (value is Enum label) return Label(label);
                uint key = value switch
                {
                    byte b => b,
                    ushort u => u,
                    uint id => id,
                    int i when i >= 0 => (uint)i,
                    _ => uint.MaxValue
                };
                if (key == uint.MaxValue) return null;
                ref var entry = ref integers[(int)(key & Mask)];
                if (entry.Text == null || entry.Key != key) entry = (key, key.ToString(Invariant));
                return entry.Text;
            }
        }
    }
}
