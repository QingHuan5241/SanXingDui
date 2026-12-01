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

        [Header("吸附（差一点就自动对准最近的浮土）")]
        [Tooltip("刷头附近这个距离内有浮土，就自动吸过去刷（米）")]
        public float looseSnapRadius = 0.8f;

        [Header("瞄准（够不到时自动按朝向找浮土）")]
        [Tooltip("从手柄沿朝向前方打射线的最大距离（米）")]
        public float aimRange = 3.5f;

        [Header("削土")]
        [Tooltip("刷头每帧最多削掉多深（米）")]
        public float maxDepthPerFrame = 0.015f;

        [Header("调试")]
        public bool drawDebug = false;

        [Tooltip("把刷子每帧的判断结果写到工程根目录 brush-debug.txt，用于排查「刷不动」")]
        public bool fileDebug = false;

        float _dbgTimer;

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

            float radius = EffectiveRadius;
            Vector2 size = new Vector2(radius * 2f, radius * 2f);

            // 作用点：先用刷头正下方；那里没浮土就沿手柄朝向找。
            //
            // 为什么要加这个
            //   文物在地面下 3~4m 远的地方，刷头只垂在手前 0.35m。
            //   玩家得整个人走到文物正上方才刷得到，实际上根本走不到，
            //   于是「有浮土、有刷子、但怎么刷都没反应」。
            //   改成：刷头底下没浮土时，从手柄沿朝前方向打一条射线，
            //   命中土层就刷命中点 —— 看着浮土刷就行。
            int looseHere = soil.LooseCountInArea(c, size);

            // ① 刷头附近有浮土就自动吸过去（容错，避免「差一点就刷不到」）
            if (looseHere <= 0 && soil.FindNearestLoose(c, looseSnapRadius, out Vector3 snapped))
            {
                int ns = soil.LooseCountInArea(snapped, size);
                if (ns > 0) { c = snapped; looseHere = ns; }
            }

            // ② 还没找到：手柄朝向 -> 相机朝向
            if (looseHere <= 0 && TryAimFrom(transform.position, transform.forward, soil, out Vector3 aim1))
            {
                int n1 = soil.LooseCountInArea(new Vector3(aim1.x, 0f, aim1.z), size);
                if (n1 > 0) { c = new Vector3(aim1.x, 0f, aim1.z); looseHere = n1; }
            }

            if (looseHere <= 0)
            {
                var cam = Camera.main;
                if (cam != null && TryAimFrom(cam.transform.position, cam.transform.forward, soil, out Vector3 aim2))
                {
                    int n2 = soil.LooseCountInArea(new Vector3(aim2.x, 0f, aim2.z), size);
                    if (n2 > 0) { c = new Vector3(aim2.x, 0f, aim2.z); looseHere = n2; }
                }
            }

            float surface = soil.GetHeightAt(c);

            // 判定：这块是浮土吗？不是就不管
            if (fileDebug)
            {
                _dbgTimer += Time.deltaTime;
                if (_dbgTimer >= 0.25f)
                {
                    _dbgTimer = 0f;
                    Dbg($"tip={tip} c={c} surface={surface:F3} " +
                        $"radius={radius:F3} looseHere={looseHere} looseTotal={soil.LooseCount} " +
                        $"soil={soil.name} anchor={(brushAnchor != null ? brushAnchor.name : "null")}");
                }
            }

            if (looseHere <= 0) return;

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

        /// <summary>
        /// 沿朝向射线找到与土面的交点（用高度场步进求交）。
        ///
        /// 为什么不用 Physics.Raycast
        ///   探方四周有竖直侧壁，水平射线会先撞墙（实测在 3.3m 处命中侧壁），
        ///   拿到的点是墙面上的一点，不是玩家看着的土面。
        ///   直接跟高度场比较 y，可以稳定拿到「视线落在土地上的位置」。
        /// </summary>
        bool TryAimFrom(Vector3 origin, Vector3 dir, SoilLayer soil, out Vector3 point)
        {
            point = default;
            if (dir.sqrMagnitude < 1e-6f) return false;

            const int Steps = 24;
            for (int i = 1; i <= Steps; i++)
            {
                float t = aimRange * i / Steps;
                Vector3 p = origin + dir * t;
                float h = soil.GetHeightAt(new Vector3(p.x, 0f, p.z));
                if (p.y <= h)
                {
                    point = new Vector3(p.x, h, p.z);
                    return true;
                }
            }
            return false;
        }

        static string _dbgPath;
        static void Dbg(string msg)
        {
            try
            {
                if (string.IsNullOrEmpty(_dbgPath))
                    _dbgPath = System.IO.Path.Combine(
                        System.IO.Directory.GetParent(Application.dataPath).FullName, "brush-debug.txt");
                System.IO.File.AppendAllText(_dbgPath,
                    $"{System.DateTime.Now:HH:mm:ss.fff} {msg}\n");
            }
            catch { }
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
