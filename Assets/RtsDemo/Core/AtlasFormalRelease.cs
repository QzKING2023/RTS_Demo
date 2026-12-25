using System;

namespace RtsDemo.Core
{
    [Serializable]
    public struct AtlasReleaseStamp
    {
        public string RulesetVersion;
        public string MapVersion;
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

        public const string ContinuousRulesetVersion = "atlas-phase2-rules-v1.0";
        public const string CanisFjordVersion = "canis-fjord-phase2-v1.0";
        public const string IsisCalderaVersion = "isis-caldera-phase2-v1.0";
        public const string SetonsIsthmusVersion = "setons-isthmus-phase2-v1.0";
        public const string CrossfireCanalVersion = "crossfire-canal-phase2-v1.0";
        public const string ContinuousTeacherVersion = "atlas-phase2-baseline-teacher-v1.0";

        // 阶段 1 的 Current 仍供冻结记录使用。新规则尚未冻结，不继承旧冻结日期。
        public static AtlasReleaseStamp ContinuousCanal => Continuous(CrossfireCanalVersion);
        public static AtlasReleaseStamp ContinuousFjord => Continuous(CanisFjordVersion);
        public static AtlasReleaseStamp ContinuousIsis => Continuous(IsisCalderaVersion);
        public static AtlasReleaseStamp ContinuousSetons => Continuous(SetonsIsthmusVersion);

        private static AtlasReleaseStamp Continuous(string mapVersion) => new AtlasReleaseStamp
        {
            RulesetVersion = ContinuousRulesetVersion,
            MapVersion = mapVersion,
            BaselineTeacherVersion = ContinuousTeacherVersion,
            AtlasRosterUnitCount = AtlasRosterUnitCount
        };

        public static AtlasReleaseStamp Current => new AtlasReleaseStamp
        {
            RulesetVersion = RulesetVersion,
            BaselineTeacherVersion = BaselineTeacherVersion,
            FrozenDate = FrozenDate,
            AtlasRosterUnitCount = AtlasRosterUnitCount
        };
    }
}
