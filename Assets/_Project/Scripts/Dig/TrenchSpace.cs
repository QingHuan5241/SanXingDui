using UnityEngine;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 探方坐标系。以探方西南角为相对原点 (0,0,0)。
    /// 规范：X 向东，Z 向北，Y 向上（Unity 左手系）。
    ///
    /// 尺寸（单位为米）：
    ///   探方总尺寸 5×5
    ///   净发掘区 4×4，位于西南角
    ///   北侧、东侧各留 1 米隔梁
    ///   隔梁交汇处（东北角）为关键柱
    /// </summary>
    public static class TrenchSpace
    {
        /// <summary>探方西南角的世界坐标。</summary>
        public static Vector3 Origin { get; private set; } = Vector3.zero;

        /// <summary>探方总边长。</summary>
        public static float TrenchSize { get; private set; } = 5f;

        /// <summary>净发掘区边长。</summary>
        public static float DigSize { get; private set; } = 4f;

        /// <summary>隔梁宽度。</summary>
        public static float RidgeWidth { get; private set; } = 1f;

        /// <summary>是否已配置过。</summary>
        public static bool Configured { get; private set; }

        /// <summary>配置坐标系。由 TrenchGenerator 在生成时调用一次。</summary>
        public static void Configure(Vector3 worldOrigin,
                                     float digSize = 4f,
                                     float ridgeWidth = 1f)
        {
            Origin = worldOrigin;
            DigSize = digSize;
            RidgeWidth = ridgeWidth;
            TrenchSize = digSize + ridgeWidth;
            Configured = true;
        }

        /// <summary>世界坐标 → 探方局部坐标（相对西南角，Y 保持世界高度）。</summary>
        public static Vector3 ToLocal(Vector3 world)
        {
            return new Vector3(world.x - Origin.x, world.y - Origin.y, world.z - Origin.z);
        }

        /// <summary>探方局部坐标 → 世界坐标。</summary>
        public static Vector3 ToWorld(Vector3 local)
        {
            return new Vector3(local.x + Origin.x, local.y + Origin.y, local.z + Origin.z);
        }

        /// <summary>是否落在净发掘区内（用于判定「挖到隔梁外」）。</summary>
        public static bool IsInsideDigArea(Vector3 world)
        {
            Vector3 l = ToLocal(world);
            return l.x >= 0f && l.x <= DigSize &&
                   l.z >= 0f && l.z <= DigSize;
        }

        /// <summary>是否落在任意隔梁上（含关键柱）。</summary>
        public static bool IsOnRidge(Vector3 world)
        {
            Vector3 l = ToLocal(world);
            bool insideTrench = l.x >= 0f && l.x <= TrenchSize &&
                                l.z >= 0f && l.z <= TrenchSize;
            return insideTrench && !IsInsideDigArea(world);
        }

        /// <summary>是否落在关键柱上（东北角 1×1）。</summary>
        public static bool IsOnKeyColumn(Vector3 world)
        {
            Vector3 l = ToLocal(world);
            return l.x >= DigSize && l.x <= TrenchSize &&
                   l.z >= DigSize && l.z <= TrenchSize;
        }

        /// <summary>把世界坐标夹到净发掘区边界内（防止越界挖掘）。</summary>
        public static Vector3 ClampToDigArea(Vector3 world)
        {
            Vector3 l = ToLocal(world);
            l.x = Mathf.Clamp(l.x, 0f, DigSize);
            l.z = Mathf.Clamp(l.z, 0f, DigSize);
            return ToWorld(l);
        }
    }
}
