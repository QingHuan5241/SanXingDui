using UnityEngine;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 刷子工具：把「瞄准点」周围的浮土刷掉。
    ///
    /// 作用点是射线落点，不是刷头模型的位置
    ///   之前用刷头模型的位置做判定，但刷头在控制器下方 1.2m、前方 0.32m，
    ///   玩家瞄着 A 点，实际削的是 A 点前方 0.32m 处 ——
    ///   于是「瞄准了刷不掉、没瞄准反而刷掉了」。
    ///   现在改成：从手柄沿朝前方向打射线，打到土面哪一点就刷哪一点，
    ///   打不到土面（没瞄准土）就什么都不做。
    ///
    /// 和铲子的关系
    ///   铲子靠「铲刃插进土里」判定接触，适合推土这种长距离动作。
    ///   刷子是精细操作，用瞄准点更符合直觉。
    ///   切削本身仍然和铲子一样：圆形区域内整片削平，一次到位。
    ///
    /// 视觉
    ///   瞄准时会在落点画一个圆环，明确显示「会刷到这一块」。
    /// </summary>
    public class BrushTool : MonoBehaviour
    {
        [Header("瞄准")]
        [Tooltip("射线最远距离（米）")]
        public float aimRange = 4f;

        [Tooltip("刷子作用半径（米）")]
        public float brushRadius = 0.10f;

        [Header("削土")]
        [Tooltip("单帧最多往下削多深（米）")]
        public float maxDepthPerFrame = 0.05f;

        [Tooltip("不许刷到探方外")]
        public bool blockOutsideTrench = true;

        [Header("视觉反馈")]
        [Tooltip("瞄准时在落点显示圆环")]
        public bool showAimRing = true;

        public Color aimRingColor = new Color(0.35f, 0.95f, 1f, 0.9f);

        [Header("调试")]
        public bool drawDebug = false;

        // ---------- 对外 ----------
        public bool LastFrameBrushed { get; private set; }
        public float LastFrameVolume { get; private set; }
        public Artifact LastArtifact { get; private set; }
        public bool HasAimPoint { get; private set; }
        public Vector3 AimPoint { get; private set; }

        public System.Action<Vector3, float> OnBrushed;
        public System.Action<Artifact> OnArtifactCleared;

        // ---------- 运行时 ----------
        SoilLayer _soil;
        LineRenderer _ring;
        static Material _ringMat;

        void Awake() { BuildRing(); }

        void OnDisable()
        {
            if (_ring != null) _ring.enabled = false;
        }

        void Update()
        {
            LastFrameBrushed = false;
            LastFrameVolume = 0f;
            LastArtifact = null;
            HasAimPoint = false;

            var soil = FindSoil();
            if (soil == null) { Ring(false); return; }

            // ① 瞄准：从手柄沿朝前方向找与土面的交点
            if (!TryAim(soil, out Vector3 hit)) { Ring(false); return; }

            HasAimPoint = true;
            AimPoint = hit;

            Vector3 c = new Vector3(hit.x, 0f, hit.z);

            if (blockOutsideTrench && TrenchSpace.Configured &&
                !TrenchSpace.IsInsideDigArea(c))
            {
                Ring(false);
                return;
            }

            Ring(true);

            var size = new Vector2(brushRadius * 2f, brushRadius * 2f);
            float surfaceY = soil.GetMaxHeightInArea(c, size, 0f);

            // ② 削到哪
            //    有文物 -> 削到器物真实表面
            //    没文物 -> 只削单帧限深
            float floorY = Mathf.Max(surfaceY - maxDepthPerFrame, soil.BottomWorldY);

            var art = ArtifactRegistry.FindAt(c);
            if (art != null)
            {
                float artY = art.ProtectFloorYAt(c);

                // ProtectFloorYAt 在「浮土还没清完」时会额外加上 overburdenThickness，
                // 那是给铲子用的保护高度（不让人挖穿浮土层）。
                // 刷子的任务恰恰就是削掉这层浮土，所以要把这个偏移减回去，
                // 否则每次都会在器物表面上方留 3.5cm 的土，怎么刷都刷不掉。
                if (!art.OverburdenCleared)
                    artY -= art.overburdenThickness;

                // 覆盖范围外会返回 -∞，写进高度场会让包围盒非法
                if (!float.IsNaN(artY) && !float.IsInfinity(artY))
                    floorY = Mathf.Max(artY, soil.BottomWorldY);
            }

            if (floorY >= surfaceY) return;

            // ③ 圆形区域整片削平（只作用于浮土格）
            float removed = soil.BrushLooseSoil(c, size, 0f, floorY, maxDepthPerFrame);
            if (removed <= 0f) return;

            LastFrameBrushed = true;
            LastFrameVolume = removed;
            LastArtifact = art;

            OnBrushed?.Invoke(c, removed);

            // ④ 这一片浮土刷光了就收尾
            if (LastArtifact != null && !LastArtifact.OverburdenCleared)
            {
                if (soil.LooseCountInArea(c, size * 1.6f) <= 0)
                {
                    LastArtifact.ClearOverburden();
                    OnArtifactCleared?.Invoke(LastArtifact);
                }
            }
        }

        /// <summary>
        /// 沿手柄朝向找与土面的交点。
        /// 用高度场步进而不是 Physics.Raycast：
        /// 探方有竖直侧壁，射线会先撞墙，拿到的是墙面不是玩家看着的地面。
        /// </summary>
        bool TryAim(SoilLayer soil, out Vector3 hit)
        {
            hit = default;
            Vector3 o = transform.position;
            Vector3 d = transform.forward;
            if (d.sqrMagnitude < 1e-6f) return false;

            const int Steps = 32;
            for (int i = 1; i <= Steps; i++)
            {
                float t = aimRange * i / Steps;
                Vector3 p = o + d * t;
                float h = soil.GetHeightAt(new Vector3(p.x, 0f, p.z));
                if (p.y <= h)
                {
                    hit = new Vector3(p.x, h, p.z);
                    return true;
                }
            }
            return false;
        }

        // ---------------- 瞄准圆环 ----------------

        void BuildRing()
        {
            if (!showAimRing) return;

            var go = new GameObject("~BrushAimRing");
            go.transform.SetParent(null, false);

            _ring = go.AddComponent<LineRenderer>();
            _ring.useWorldSpace = true;
            _ring.loop = true;
            _ring.positionCount = 32;
            _ring.widthMultiplier = 0.006f;
            _ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _ring.receiveShadows = false;
            _ring.startColor = aimRingColor;
            _ring.endColor = aimRingColor;

            if (_ringMat == null)
            {
                var sh = Shader.Find("Sprites/Default");
                if (sh == null) sh = Shader.Find("Unlit/Color");
                if (sh != null) _ringMat = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
            }
            if (_ringMat != null) _ring.sharedMaterial = _ringMat;

            _ring.enabled = false;
        }

        void Ring(bool on)
        {
            if (_ring == null) return;
            if (_ring.enabled != on) _ring.enabled = on;
            if (!on) return;

            var soil = FindSoil();
            if (soil == null) { _ring.enabled = false; return; }

            const int Seg = 32;
            for (int i = 0; i < Seg; i++)
            {
                float a = i * Mathf.PI * 2f / Seg;
                float x = AimPoint.x + Mathf.Cos(a) * brushRadius;
                float z = AimPoint.z + Mathf.Sin(a) * brushRadius;
                float y = soil.GetHeightAt(new Vector3(x, 0f, z)) + 0.006f;
                _ring.SetPosition(i, new Vector3(x, y, z));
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
            if (!HasAimPoint) return;
            Gizmos.color = aimRingColor;
            Gizmos.DrawWireSphere(AimPoint, brushRadius);
            Debug.DrawRay(transform.position, transform.forward * aimRange, Color.yellow);
        }
    }
}
