using System;
using UnityEngine;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 一件埋藏在探方里的文物。
    ///
    /// 结构
    ///   本物体是「中心点」，下面自动生成两个子物体：
    ///     Visual      —— 文物本体（不规则块）
    ///     Overburden  —— 覆盖在上面的浮土（稍微放大一圈的另一块）
    ///
    /// 挖掘时会发生什么
    ///   SoilLayer.ScoopArea 每削一格都会问 ArtifactRegistry：
    ///   「这一格最深能到哪」。浮土还在时，最深处被钳在
    ///   文物顶面 + 浮土厚度，所以铲子永远铲不到文物本体，
    ///   只会把浮土露出来 —— 这正是考古现场的样子。
    ///
    /// 浮土清理
    ///   这一步留给刷子。刷子调用 ClearOverburden() 之后，
    ///   浮土隐藏，保护高度降到文物顶面，
    ///   这时才可以继续往下削到文物表面。
    /// </summary>
    [ExecuteAlways]
    public class Artifact : MonoBehaviour
    {
        [Header("身份")]
        [Tooltip("文物名称，会显示在发现提示里")]
        public string displayName = "未命名文物";

        [Header("外形（不规则块）")]
        [Tooltip("随机种子。同种子同形状，改它就换一个轮廓")]
        public int shapeSeed = 20261130;

        [Tooltip("三个半轴长度（米）：宽 / 高 / 深")]
        public Vector3 shapeRadius = new Vector3(0.16f, 0.09f, 0.13f);

        [Tooltip("起伏强度。0 = 光滑椭球，0.6 = 很崎岖")]
        [Range(0f, 1f)] public float lumpiness = 0.42f;

        [Range(6, 48)] public int meridians = 20;
        [Range(4, 36)] public int parallels = 14;

        [Header("浮土")]
        [Tooltip("覆盖在文物上的浮土厚度（米）。铲子最多铲到浮土表面")]
        public float overburdenThickness = 0.03f;

        [Tooltip("浮土比文物外扩多少（米），让它看起来盖得更宽")]
        public float overburdenSpread = 0.015f;

        [Header("外观")]
        public Color artifactColor = new Color(0.45f, 0.68f, 0.52f);   // 青铜锈
        public Color overburdenColor = new Color(0.60f, 0.51f, 0.39f); // 松软浮土（比实土浅）

        // ---------- 状态 ----------
        /// <summary>浮土是否已经被刷掉。</summary>
        public bool OverburdenCleared { get; private set; }

        /// <summary>文物是否已被提取。</summary>
        public bool Extracted { get; private set; }

        public event Action<Artifact> OnOverburdenCleared;
        public event Action<Artifact> OnExtracted;

        // ---------- 缓存的几何 ----------
        Transform _visual;
        Transform _overburden;
        Renderer _visualRenderer;
        Renderer _overburdenRenderer;

        float _topY;            // 文物顶面世界高度
        float _protectY;        // 当前允许削到的最低高度
        float _halfX, _halfZ;   // XZ 覆盖半径（世界）
        float _halfY;           // 竖直半轴（世界），用于逐点算保护高度
        bool _geometryReady;
        string _signature;

        // ---------- 对外只读 ----------
        /// <summary>文物顶面世界高度。</summary>
        public float TopY => _topY;

        /// <summary>这一格目前允许削到的最低世界高度。</summary>
        public float ProtectFloorY => _protectY;

        /// <summary>是否已经挖到浮土（供提示用）。</summary>
        public bool IsExposed => _topY + 0.001f < ProtectFloorY + 0.0001f;

        void OnEnable()
        {
            ArtifactRegistry.Register(this);
            EnsureGeometry();
            RecomputeBounds();
        }

        void OnDisable()
        {
            ArtifactRegistry.Unregister(this);
        }

        void OnDestroy()
        {
            ArtifactRegistry.Unregister(this);
        }

        void OnValidate()
        {
            if (!isActiveAndEnabled) return;
            EnsureGeometry();
            RecomputeBounds();
        }

        void LateUpdate()
        {
            // 走动了位置/旋转就重算保护范围（编辑器里拖动物件时也能跟上）
            if (!_geometryReady) { EnsureGeometry(); RecomputeBounds(); }
            else RecomputeBounds();
        }

        // ---------- 几何 ----------
        void EnsureGeometry()
        {
            string sig = $"{shapeSeed}|{shapeRadius}|{lumpiness}|{meridians}|{parallels}|" +
                         $"{overburdenThickness}|{overburdenSpread}";
            if (_geometryReady && _signature == sig) return;

            _signature = sig;

            _visual = GetOrCreateChild("Visual", out _visualRenderer);
            _overburden = GetOrCreateChild("Overburden", out _overburdenRenderer);

            // 文物本体
            BuildMesh(_visual, shapeRadius, shapeSeed, lumpiness, artifactColor,
                      shapeSeed, meridians, parallels);

            // 浮土：外扩一圈、稍扁，噪声换个相位，看起来像盖着一层松土
            Vector3 obRadius = shapeRadius + new Vector3(overburdenSpread,
                                                         overburdenThickness * 0.6f,
                                                         overburdenSpread);
            BuildMesh(_overburden, obRadius, shapeSeed + 977, lumpiness * 0.8f,
                      overburdenColor, shapeSeed + 31, meridians, parallels);

            _overburden.localPosition = new Vector3(0f, overburdenThickness * 0.5f, 0f);
            _overburden.gameObject.SetActive(!OverburdenCleared);

            _geometryReady = true;
        }

        Transform GetOrCreateChild(string childName, out Renderer rend)
        {
            var t = transform.Find(childName);
            if (t == null)
            {
                var go = new GameObject(childName);
                t = go.transform;
                t.SetParent(transform, false);
            }

            if (t.GetComponent<MeshFilter>() == null) t.gameObject.AddComponent<MeshFilter>();
            var mr = t.GetComponent<MeshRenderer>();
            if (mr == null) mr = t.gameObject.AddComponent<MeshRenderer>();
            rend = mr;
            return t;
        }

        void BuildMesh(Transform target, Vector3 radius, int seed, float lump,
                       Color color, int colorSeed, int mer, int par)
        {
            var mf = target.GetComponent<MeshFilter>();
            var mesh = ArtifactShape.BuildBlob(radius, seed, lump, mer, par);
            mesh.hideFlags = HideFlags.DontSave;
            mf.sharedMesh = mesh;

            var mr = target.GetComponent<MeshRenderer>();
            mr.sharedMaterial = MakeMat(color);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            mr.receiveShadows = true;
        }

        static Material MakeMat(Color c)
        {
            Shader shader = null;
            var srp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
            if (srp == null) shader = Shader.Find("Standard");
            else
            {
                string t = srp.GetType().FullName;
                if (t != null && t.Contains("Universal")) shader = Shader.Find("Universal Render Pipeline/Lit");
                else if (t != null && t.Contains("HDRenderPipeline")) shader = Shader.Find("HDRP/Lit");
            }
            if (shader == null) shader = Shader.Find("Standard");
            if (shader == null) shader = Shader.Find("Sprites/Default");

            var m = new Material(shader) { color = c, hideFlags = HideFlags.DontSave };
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.12f);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0.05f);
            return m;
        }

        // ---------- 范围与保护高度 ----------
        void RecomputeBounds()
        {
            if (_visualRenderer != null)
            {
                Bounds b = _visualRenderer.bounds;
                _topY = b.max.y;
                _halfX = Mathf.Max(0.01f, b.extents.x);
                _halfZ = Mathf.Max(0.01f, b.extents.z);
                _halfY = Mathf.Max(0.005f, b.extents.y);
            }
            else
            {
                _topY = transform.position.y + shapeRadius.y;
                _halfX = Mathf.Max(0.01f, shapeRadius.x);
                _halfZ = Mathf.Max(0.01f, shapeRadius.z);
                _halfY = Mathf.Max(0.005f, shapeRadius.y);
            }

            _protectY = OverburdenCleared ? _topY : _topY + overburdenThickness;
        }

        /// <summary>该世界点是否落在本件的 XZ 覆盖范围内（椭圆近似）。</summary>
        public bool CoversXZ(Vector3 worldPoint)
        {
            if (Extracted) return false;

            Vector3 local = transform.InverseTransformPoint(worldPoint);
            float ax = _halfX * 1.05f;
            float az = _halfZ * 1.05f;
            if (ax <= 0f || az <= 0f) return false;

            float nx = local.x / ax;
            float nz = local.z / az;
            return nx * nx + nz * nz <= 1f;
        }

        /// <summary>
        /// 该世界点上方「允许削到的最低高度」，跟着文物曲面走。
        ///
        /// 为什么不能用单一平面高度
        ///   文物是个凸起的块，如果保护高度只取「最高点」这一个值，
        ///   那么整个文物覆盖范围内土层都会被削成同一个平面，
        ///   结果就是文物顶面刚好和土面齐平 —— 看起来土把文物埋住了，
        ///   而且铲子再也挖不动（已经到保护高度）。
        ///
        ///   改成逐点计算椭球上表面高度后，土会被削成贴合文物的穹顶形，
        ///   文物自然从土里「鼓」出来，边缘的土也能继续往下挖。
        /// </summary>
        public float ProtectFloorYAt(Vector3 worldPoint)
        {
            if (Extracted) return float.NegativeInfinity;

            Vector3 local = transform.InverseTransformPoint(worldPoint);

            float ax = _halfX * 1.05f;
            float az = _halfZ * 1.05f;
            if (ax <= 0f || az <= 0f) return float.NegativeInfinity;

            float nx = local.x / ax;
            float nz = local.z / az;
            float d = nx * nx + nz * nz;
            if (d > 1f) return float.NegativeInfinity;

            // 椭球上表面：中心高度 + 竖直半轴 * sqrt(1 - 归一化水平距离²)
            // 用实际渲染包围盒的高度，才能和看到的模型对上
            float vy = transform.position.y;
            float ry = _halfY > 0.001f ? _halfY : shapeRadius.y;
            float dome = Mathf.Sqrt(Mathf.Max(0f, 1f - d)) * ry;

            float top = vy + dome;

            // 浮土还在的话，整体再抬高一层
            return OverburdenCleared ? top : top + overburdenThickness;
        }

        // ---------- 交互 ----------
        /// <summary>刷子清掉浮土。清完保护高度降到文物顶面。</summary>
        public void ClearOverburden()
        {
            if (OverburdenCleared) return;

            OverburdenCleared = true;
            if (_overburden != null) _overburden.gameObject.SetActive(false);
            if (_overburdenRenderer != null) _overburdenRenderer.enabled = false;

            RecomputeBounds();
            OnOverburdenCleared?.Invoke(this);
            Debug.Log($"[Artifact] {displayName} 浮土已清除，可以继续清理文物表面");
        }

        /// <summary>文物被提取（拿起/收走）。</summary>
        public void Extract()
        {
            if (Extracted) return;
            Extracted = true;
            gameObject.SetActive(false);
            OnExtracted?.Invoke(this);
            Debug.Log($"[Artifact] {displayName} 已提取");
        }
    }
}
