using UnityEngine;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 刷子工具：把刷头区域内的浮土整片削掉。
    ///
    /// 和铲子的区别（按需求简化）
    ///   铲子有正面/角度判定，因为「推土」有方向性。
    ///   刷子不需要：只要刷头碰到浮土就刷，不判方向、不判角度、不累积进度。
    ///   判定的全部内容就是「这块是不是浮土」，是就削。
    ///
    /// 作用范围
    ///   由 brushAnchor 决定（位置、大小、朝向都跟随）。
    ///   留空时用 brushOffset + brushRadius。
    /// </summary>
    public class BrushTool : MonoBehaviour
    {
        [Header("刷头锚点（推荐）")]
        [Tooltip("把刷头模型拖进来。指定后作用范围跟随它的位置和大小")]
        public Transform brushAnchor;

        [Header("刷头（未指定锚点时生效）")]
        public Vector3 brushOffset = new Vector3(0f, -0.155f, 0.135f);
        public float brushRadius = 0.08f;

        [Header("削土")]
        [Tooltip("刷头每帧最多削掉多深（米）")]
        public float maxDepthPerFrame = 0.015f;

        [Header("调试")]
        public bool drawDebug = false;

        // ---------- 对外 ----------
        public bool LastFrameBrushed { get; private set; }
        public Artifact LastArtifact { get; private set; }
        public float LastFrameVolume { get; private set; }

        public System.Action<Vector3, float> OnBrushed;
        public System.Action<Artifact> OnArtifactCleared;

        // ---------- 运行时 ----------
        SoilLayer _soil;

        public Vector3 BrushWorldCenter =>
            brushAnchor != null ? brushAnchor.position : transform.TransformPoint(brushOffset);

        public float EffectiveRadius
        {
            get
            {
                if (brushAnchor == null) return brushRadius;
                Vector3 s = brushAnchor.lossyScale;
                return Mathf.Max(0.01f, Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.z)) * 0.5f);
            }
        }

        void Update()
        {
            LastFrameBrushed = false;
            LastArtifact = null;
            LastFrameVolume = 0f;

            var soil = FindSoil();
            if (soil == null) return;

            Vector3 tip = BrushWorldCenter;
            Vector3 c = new Vector3(tip.x, 0f, tip.z);

            // 不判高度，只判 XZ 是否压在浮土上。
            //
            // 之前加过「刷头不能比土面高太多」的门槛，但那会一直挡住：
            // 刷子挂在控制器下方 1.02m，玩家正常握持时刷头离地还有 0.34m，
            // 而门槛只有 0.2m —— 于是怎么刷都没反应。
            // 刷子本来就不该有铲子那种「必须插进土里」的约束，
            // 浮土标记本身就是唯一需要的判定。
            float surface = soil.GetHeightAt(c);

            float radius = EffectiveRadius;
            Vector2 size = new Vector2(radius * 2f, radius * 2f);

            // 判定：这块是浮土吗？不是就不管
            if (soil.LooseCountInArea(c, size) <= 0) return;

            // 削到哪：文物表面；没文物就削到当前土面下 maxDepthPerFrame
            float floorY = surface - maxDepthPerFrame;
            var art = ArtifactRegistry.FindAt(c);
            if (art != null)
            {
                float artY = art.ProtectFloorYAt(c);
                // ProtectFloorYAt 在覆盖范围外会返回 -∞。
                // 这个值绝不能写进高度场：-∞ 会让包围盒变成 Invalid AABB，
                // 日志每秒刷几 MB，编辑器卡到无法编译。只在有限值时采用。
                if (!float.IsNaN(artY) && !float.IsInfinity(artY))
                    floorY = artY;
            }

            floorY = Mathf.Max(floorY, soil.BottomWorldY);

            // 兜底：floorY 必须是有限值，否则写进高度场会污染网格
            // （Infinity/NaN 会让 AABB 变成 Invalid AABB，日志狂刷并卡死编译器）
            if (float.IsNaN(floorY) || float.IsInfinity(floorY)) return;

            float removed = soil.BrushLooseSoil(c, size, 0f, floorY, maxDepthPerFrame);
            if (removed <= 0f) return;

            LastFrameBrushed = true;
            LastFrameVolume = removed;
            LastArtifact = ArtifactRegistry.FindAt(c);

            OnBrushed?.Invoke(c, removed);

            // 这一片刷干净了就收尾
            if (LastArtifact != null && !LastArtifact.OverburdenCleared)
            {
                if (soil.LooseCountInArea(c, size * 1.6f) <= 0)
                {
                    LastArtifact.ClearOverburden();
                    OnArtifactCleared?.Invoke(LastArtifact);
                }
            }

            if (drawDebug)
            {
                Debug.DrawRay(tip, Vector3.up * 0.06f, Color.cyan);
                Debug.DrawRay(c, new Vector3(radius, 0f, 0f), Color.cyan);
                Debug.DrawRay(c, new Vector3(0f, 0f, radius), Color.cyan);
            }
        }

        SoilLayer FindSoil()
        {
            if (_soil == null) _soil = GetComponentInParent<SoilLayer>();
            if (_soil == null) _soil = FindObjectOfType<SoilLayer>();
            return _soil;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.4f, 0.9f, 1f, 0.85f);
            Gizmos.DrawWireSphere(BrushWorldCenter, EffectiveRadius);
        }
    }
}
