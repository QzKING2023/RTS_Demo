using System.Collections.Generic;
using RtsDemo.Simulation;
using UnityEngine;

namespace RtsDemo.Presentation
{
    // 限制闲置副本，不截断仍在视野内的单位。活动模型的部件同时提供炮口和施工挂点。
    internal sealed class ArmyModelPool
    {
        internal const int Limit = 48, PerType = 6;
        internal const double IdleSeconds = 12;
        readonly List<(UnitAppearance Prefab, UnitAppearance Model, AtlasBuildingStudy Study, double Since)> idle = new();
        double now;
        internal int Count => idle.Count;

        public void Expire(double time)
        {
            now = time;
            while (idle.Count > 0 && now - idle[0].Since >= IdleSeconds)
            {
                Destroy(idle[0].Model);
                idle.RemoveAt(0);
            }
        }

        public UnitAppearance Rent(UnitAppearance prefab)
        {
            for (int i = idle.Count - 1; i >= 0; --i)
            {
                if (idle[i].Prefab != prefab || idle[i].Study != null) continue;
                var model = idle[i].Model;
                idle.RemoveAt(i);
                if (!model) continue;
                model.gameObject.SetActive(true);
                return model;
            }
            return Object.Instantiate(prefab);
        }

        internal AtlasBuildingStudy RentStructure(AtlasStructureAppearance prefab, int tier,
            AtlasBuildingStudy.CoreForm form, AtlasBuildingStudy.Site site)
        {
            for (int i = idle.Count - 1; i >= 0; --i)
            {
                var item = idle[i];
                if (item.Prefab != prefab || item.Study == null || item.Study.Tier != tier ||
                    item.Study.Location != site || item.Study.Form != form) continue;
                idle.RemoveAt(i);
                if (!item.Model) continue;
                item.Model.gameObject.SetActive(true);
                return item.Study;
            }
            return new AtlasBuildingStudy(prefab.UnitId, tier, FactoryModuleKind.Land, form, site, prefab);
        }

        public void Return(UnitAppearance prefab, UnitAppearance model, AtlasBuildingStudy study = null)
        {
            model.gameObject.SetActive(false);
            int count = 0;
            foreach (var item in idle)
                if (item.Prefab == prefab) ++count;
            if (idle.Count >= Limit || count >= (model is AtlasColossusStudyAppearance ? 1 : PerType) ||
                !Reusable(study?.Prefab ?? prefab, model, study))
            {
                Destroy(model);
                return;
            }
            model.ResetArmyModel();
            // 甲板预览将动作幅度设为零。飞行和甲板共用副本，归还时恢复预制体的幅度。
            if (model is AtlasAircraftStudyAppearance) model.MotionAmplitude = prefab.MotionAmplitude;
            study?.Aim(default, false);
            idle.Add((prefab, model, study, now));
        }

        static bool Reusable(UnitAppearance prefab, UnitAppearance model, AtlasBuildingStudy study)
        {
            if (model.Motion.Death > 0 || model.Details.Length != (study?.PartCount ?? prefab.Details.Length) ||
                model is AtlasColossusStudyAppearance giant && giant.HasDynamicMeshes) return false;
            // 切回原始细节前检查，防止切换掩盖已被替换的网格。
            for (int i = 0; i < model.Details.Length; i++)
            {
                var part = model.Details[i];
                // 装配库追加的浮台、矿井和核心挂件仅存在于本次装配中。
                bool fitting = i >= prefab.Details.Length;
                var source = fitting ? part : prefab.Details[i];
                var original = fitting ? part.Original : source.Filter.sharedMesh;
                var expected = model.Detail switch
                {
                    UnitDetail.Lod1 => source.Simplified,
                    UnitDetail.Lod2 => source.OmitSilhouette ? source.Simplified : source.Silhouette,
                    _ => original
                };
                if (!part.Filter || part.Filter.sharedMesh != expected ||
                    part.Original && part.Original != original) return false;
            }
            return true;
        }

        public void Clear()
        {
            foreach (var item in idle) Destroy(item.Model);
            idle.Clear();
            now = 0;
        }

        internal static void Destroy(UnitAppearance model)
        {
            if (!model) return;
            if (Application.isPlaying) Object.Destroy(model.gameObject);
            else Object.DestroyImmediate(model.gameObject);
        }
    }
}
