using System.Collections.Generic;
using UnityEngine;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 文物登记表。
    ///
    /// 为什么要有全局表
    ///   土层切削是逐格进行的（SoilLayer.ScoopArea），它需要知道
    ///   「这一格下面有没有文物、最深只能削到多高」。
    ///   把查询做成静态表，土层就不必持有文物引用，两边解耦。
    /// </summary>
    public static class ArtifactRegistry
    {
        static readonly List<Artifact> _all = new List<Artifact>();

        public static int Count => _all.Count;

        public static IReadOnlyList<Artifact> All => _all;

        public static void Register(Artifact a)
        {
            if (a == null || _all.Contains(a)) return;
            _all.Add(a);
        }

        public static void Unregister(Artifact a)
        {
            if (a == null) return;
            _all.Remove(a);
        }

        public static void Clear() { _all.Clear(); }

        /// <summary>
        /// 查询某个世界坐标点下方是否有文物。
        ///
        /// 返回的 protectY 是「这一格允许削到的最低高度」：
        ///   浮土还在  -> 文物顶面 + 浮土厚度（铲子只能铲到浮土表面，不能碰文物）
        ///   浮土已清  -> 文物顶面（刷子清完才允许继续往下）
        /// </summary>
        public static bool TryGetProtectFloor(Vector3 worldPoint, out float protectY, out Artifact artifact)
        {
            protectY = float.NegativeInfinity;
            artifact = null;

            if (_all.Count == 0) return false;

            bool found = false;
            for (int k = 0; k < _all.Count; k++)
            {
                var a = _all[k];
                if (a == null || !a.isActiveAndEnabled) continue;
                if (!a.CoversXZ(worldPoint)) continue;

                // 用「该点对应的曲面高度」而不是整件的单一平面高度，
                // 否则文物四周的土会被削成一整块平板，把凸起的文物盖住。
                float y = a.ProtectFloorYAt(worldPoint);
                if (!found || y > protectY)
                {
                    protectY = y;
                    artifact = a;
                    found = true;
                }
            }
            return found;
        }

        /// <summary>找出覆盖该点的所有文物里最浅的一个（用于提示「你挖到东西了」）。</summary>
        public static Artifact FindAt(Vector3 worldPoint)
        {
            TryGetProtectFloor(worldPoint, out _, out var a);
            return a;
        }
    }
}
