using Unity.Mathematics;

namespace RtsDemo.Map
{
    public enum MapSymmetry : byte { MirrorX, MirrorZ, Rotational180 }

    public static class MapSymmetryTransform
    {
        public static int2 Apply(MapSymmetry symmetry, int2 size, int2 p) => new(
            symmetry == MapSymmetry.MirrorZ ? p.x : size.x - 1 - p.x,
            symmetry == MapSymmetry.MirrorX ? p.y : size.y - 1 - p.y);

        public static RampDirection Apply(MapSymmetry symmetry, RampDirection ramp) => ramp switch
        {
            RampDirection.PositiveX when symmetry != MapSymmetry.MirrorZ => RampDirection.NegativeX,
            RampDirection.NegativeX when symmetry != MapSymmetry.MirrorZ => RampDirection.PositiveX,
            RampDirection.PositiveZ when symmetry != MapSymmetry.MirrorX => RampDirection.NegativeZ,
            RampDirection.NegativeZ when symmetry != MapSymmetry.MirrorX => RampDirection.PositiveZ,
            _ => ramp
        };

        internal static int2 Offset(RampDirection ramp) => ramp switch
        {
            RampDirection.PositiveX => new int2(1, 0),
            RampDirection.NegativeX => new int2(-1, 0),
            RampDirection.PositiveZ => new int2(0, 1),
            RampDirection.NegativeZ => new int2(0, -1),
            _ => default
        };
    }
}
