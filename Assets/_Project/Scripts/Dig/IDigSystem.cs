using System;
using UnityEngine;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 挖掘系统的抽象接口。
    /// 关卡逻辑（B）与交互（C）只依赖这个接口，不依赖具体实现——
    /// 这样优化期把「高度场」换成「体素」时，关卡代码一行都不用改。
    ///
    /// 关于「铲斗」的设计
    ///   真实挖掘不是「射线指哪压哪」（那是吸尘器），
    ///   而是「一个固定形状的铲斗空间扫过土，铲斗容积范围内的土被装走」。
    ///   所以接口提供 Scoop()：给一个铲斗的胶囊空间，把落在里面的土削平到铲斗下沿。
    ///   Dig() 保留给「小工具局部压坑」用（手铲、竹签）。
    /// </summary>
    public interface IDigSystem
    {
        /// <summary>当前层是否已全部挖穿到层底。</summary>
        bool IsCleared { get; }

        /// <summary>已清除面积占比 0~1（用于进度显示与判分）。</summary>
        float ClearedRatio { get; }

        /// <summary>已刮平面积占比 0~1（刮面覆盖率判分）。</summary>
        float ScrapedRatio { get; }

        /// <summary>土面顶部世界高度（本层未挖时的顶面）。</summary>
        float TopWorldY { get; }

        /// <summary>土面底部世界高度（挖到这里就算挖穿）。</summary>
        float BottomWorldY { get; }

        /// <summary>本层覆盖的世界范围（XZ 平面）。</summary>
        Rect WorldRectXZ { get; }

        /// <summary>
        /// 铲面取土：把「铲面在 XZ 平面上覆盖的矩形」内的土，统一削到 cutFloorY。
        ///
        /// 实现要点
        ///   - 范围由「铲面中心 + 尺寸 + 朝向角」决定，是一个可以任意旋转的矩形，
        ///     不是一个轴对齐的盒子——铲子怎么拿，坑就是什么形状。
        ///   - 范围内的土「整齐削平到 cutFloorY」，留下平底坑，
        ///     不是中间深四周浅的漏斗。
        ///   - 没有容积上限：铲面扫过多少就削多少。
        /// </summary>
        /// <param name="worldCenterXZ">铲面中心在世界 XZ 上的投影</param>
        /// <param name="size">铲面尺寸（宽, 深），米</param>
        /// <param name="yawDegrees">铲面朝向（绕世界 Y 的角度，0 = 朝 +Z）</param>
        /// <param name="cutFloorY">把土削到这个高度（世界 Y）</param>
        /// <returns>实际削掉的体积（立方米）</returns>
        float ScoopArea(Vector3 worldCenterXZ, Vector2 size, float yawDegrees, float cutFloorY);

        /// <summary>
        /// 小范围下压挖坑（手铲 / 竹签用，不需要容积限制）。
        /// </summary>
        float Dig(Vector3 worldPoint, float radius, float depth);

        /// <summary>
        /// 刮面：把指定范围内的土面削平（向邻域最低点收敛）。
        /// </summary>
        int Scrape(Vector3 worldPoint, float radius);

        /// <summary>查询某点的当前土面高度（世界 Y）。</summary>
        float GetHeightAt(Vector3 worldPoint);

        /// <summary>把一个格子内已埋藏的文物显露出来（供 ArtifactSpawner 使用）。</summary>
        void RevealArtifacts();
    }
}
