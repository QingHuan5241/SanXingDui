using UnityEngine;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 刷子工具：碰到浮土就直接清除。
    ///
    /// 设计（刻意做简单）
    ///   刷头范围内只要有浮土标记，立刻把它们清掉：
    ///     土面落到该位置的器物表面  -> 浮土消失、器物正好露出来
    ///     该位置没有器物            -> 往下落一小段，像把松土扫走
    ///   不做逐帧切削、不判方向、不判接触高度、不累积进度。
    ///
    /// 和铲子的关系
    ///   浮土是「另一种土」：
    ///     铲子 ScoopArea 只动普通土（遇到浮土格跳过）
    ///     刷子           只动浮土
    ///   所以铲到器物上方会被浮土挡住，只能换刷子。
    ///
    /// 刷头
    ///   位置取 brushAnchor（BrushVisual/Bristle），
    ///   半径取它的水平尺寸；没指定锚点就用 brushOffset + brushRadius。
    /// </summary>
    public class BrushTool : MonoBehaviour
    {
        [Header("刷头锚点")]
        [Tooltip("刷头模型。作用范围的位置和大小都跟随它")]
        public Transform brushAnchor;

        [Header("兜底（未指定锚点时生效）")]
        public Vector3 brushOffset = new Vector3(0f, -1.206f, 0.323f);

        [Tooltip("刷头作用半径（米）")]
        public float brushRadius = 0.13f;

        [Header("调试")]
        public bool drawDebug = false;

        // ---------- 对外 ----------
        /// <summary>本帧是否清掉了浮土。</summary>
        public bool LastFrameBrushed { get; private set; }

        /// <summary>本帧清掉的浮土格数。</summary>
        public int LastFrameCleared { get; private set; }

        /// <summary>本帧清完后收尾的文物。</summary>
        public Artifact LastArtifact { get; private set; }

        public System.Action<Vector3, int> OnBrushed;
        public System.Action<Artifact> OnArtifactCleared;

        // ---------- 运行时 ----------
        SoilLayer _soil;

        /// <summary>刷头中心的世界坐标。</summary>
        public Vector3 BrushWorldCenter =>
            brushAnchor != null ? brushAnchor.position : transform.TransformPoint(brushOffset);

        /// <summary>刷头作用半径（跟随锚点缩放）。</summary>
        public float EffectiveRadius
        {
            get
            {
                if (brushAnchor == null) return Mathf.Max(0.01f, brushRadius);
                Vector3 s = brushAnchor.lossyScale;
                return Mathf.Max(0.01f, Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.z)) * 0.5f);
            }
        }

        void Update()
        {
            LastFrameBrushed = false;
            LastFrameCleared = 0;
            LastArtifact = null;

            var soil = FindSoil();
            if (soil == null) return;

            Vector3 head = BrushWorldCenter;
            Vector3 c = new Vector3(head.x, 0f, head.z);
            float r = EffectiveRadius;

            // 判定一：刷头范围内还有保护土残留？有就直接清掉
            int cleared = soil.ClearLooseAt(c, r);
            if (cleared > 0)
            {
                LastFrameBrushed = true;
                LastFrameCleared = cleared;
                OnBrushed?.Invoke(c, cleared);
                if (drawDebug) Debug.DrawRay(c, Vector3.up * 0.3f, Color.cyan);
            }

            // 判定二：刷头下面是器物，而且它的保护土已经铲完了 -> 把浮土刷掉。
            //
            // 这一步不能放在 cleared > 0 的分支里：
            // 手铲把保护土铲干净之后，地上已经没有「浮土格」了，
            // 再要求 cleared > 0 就永远走不到这里，器物上的浮土也就永远刷不掉。
            var art = ArtifactRegistry.FindAt(c);
            if (art != null && !art.OverburdenCleared &&
                soil.LooseCountInArea(art.transform.position, art.FootprintSize) <= 0)
            {
                LastArtifact = art;
                art.ClearOverburden();
                OnArtifactCleared?.Invoke(art);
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
