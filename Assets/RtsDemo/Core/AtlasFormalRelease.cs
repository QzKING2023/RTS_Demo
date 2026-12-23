using System;

namespace RtsDemo.Core
{
    [Serializable]
    public struct AtlasReleaseStamp
    {
        public string RulesetVersion;
        public string BaselineTeacherVersion;
        public string FrozenDate;
        public int AtlasRosterUnitCount;
    }

    public static class AtlasFormalRelease
    {
        public const string RulesetVersion = "atlas-phase1-rules-v1.0";
        public const string BaselineTeacherVersion = "atlas-phase1-baseline-teacher-v1.0";
        public const string FrozenDate = "2026-12-23";
        public const int AtlasRosterUnitCount = 71;

        public static AtlasReleaseStamp Current => new AtlasReleaseStamp
        {
            RulesetVersion = RulesetVersion,
            BaselineTeacherVersion = BaselineTeacherVersion,
            FrozenDate = FrozenDate,
            AtlasRosterUnitCount = AtlasRosterUnitCount
        };
    }
}
