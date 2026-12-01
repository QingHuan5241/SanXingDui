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
        // 文物真实表面的高度图。噪声变形的模型没有解析式，
        // 所以在构建时把网格顶点烘焙成一张小高度图，运行时查表。
        const int SurfaceRes = 24;
        float[] _surfaceMap;
        float _sMinX, _sMaxX, _sMinZ, _sMaxZ;
        SoilLayer _soil;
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
            RecomputeBounds();       // 必须先算出 _halfX/_halfZ
            EnsureProtectTop();      // 保护土标记依赖上面的范围，必须放在后面
            MarkSoilAsLoose();       // 再标记浮土，否则范围是 0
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

            // 保护土标记的大小和高度都跟着范围走，这里每帧同步一次（只改 Transform，开销很小）
            EnsureProtectTop();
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

            // 网格建好后立刻烘焙表面高度图
            BakeSurfaceMap();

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
            // 用 MeshFilter 的本地包围盒，而不是 Renderer.bounds。
            // Renderer.bounds 要等第一帧渲染后才有值，
            // 在 OnEnable 里读会是全 0，导致 _halfX/_halfZ 退化成最小值，
            // 浮土一格都标不上（第一件文物就踩了这个坑）。
            var mf = _visual != null ? _visual.GetComponent<MeshFilter>() : null;
            var mesh = mf != null ? mf.sharedMesh : null;

            if (mesh != null)
            {
                Bounds lb = mesh.bounds;                       // 本地坐标
                Vector3 sc = _visual.lossyScale;
                Vector3 worldCenter = _visual.TransformPoint(lb.center);

                _topY = worldCenter.y + Mathf.Abs(lb.extents.y * sc.y);
                _halfX = Mathf.Max(0.01f, Mathf.Abs(lb.extents.x * sc.x));
                _halfZ = Mathf.Max(0.01f, Mathf.Abs(lb.extents.z * sc.z));
                _halfY = Mathf.Max(0.005f, Mathf.Abs(lb.extents.y * sc.y));
            }
            else if (_visualRenderer != null)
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
        /// 该世界点上方「允许削到的最低高度」，跟着文物真实表面走。
        ///
        /// 为什么不能用理想椭球公式
        ///   文物网格是「椭球 + 三维噪声变形」生成的，表面并不光滑。
        ///   如果保护高度按理想椭球算，实际顶点高于椭球的位置会戳出地面，
        ///   而低于椭球的位置就会残留一层土 —— 玩家会觉得「这块土怎么也清不掉」。
        ///
        ///   正确做法：直接查网格在这一点上的真实高度。
        /// </summary>
        public float ProtectFloorYAt(Vector3 worldPoint)
        {
            if (Extracted) return float.NegativeInfinity;

            float surfaceY = SampleSurfaceY(worldPoint);
            if (float.IsNegativeInfinity(surfaceY)) return float.NegativeInfinity;

            return OverburdenCleared ? surfaceY : surfaceY + overburdenThickness;
        }

        /// <summary>
        /// 把文物网格烘焙成一张「上表面高度图」。
        ///
        /// 为什么不用理想椭球、也不用 MeshCollider
        ///   模型是「椭球 + 三维噪声变形」的，表面不规则：
        ///     理想椭球公式  -> 高出椭球处土残留、低于椭球处模型戳破土面
        ///     convex 碰撞体  -> 凸包把噪声凹陷填平，同样对不上
        ///     非凸碰撞体     -> 准确，但每帧对几十个格子做射线不划算
        ///   构建时把顶点投影成高度图，一次烘焙、运行时查表 O(1)。
        /// </summary>
        void BakeSurfaceMap()
        {
            _surfaceMap = null;

            var mf = _visual != null ? _visual.GetComponent<MeshFilter>() : null;
            var mesh = mf != null ? mf.sharedMesh : null;
            if (mesh == null) return;

            var verts = mesh.vertices;
            if (verts == null || verts.Length == 0) return;

            // 用模型局部坐标的范围作为烘焙边界
            float minX = float.MaxValue, maxX = float.MinValue;
            float minZ = float.MaxValue, maxZ = float.MinValue;
            for (int i = 0; i < verts.Length; i++)
            {
                var v = verts[i];
                if (v.x < minX) minX = v.x;
                if (v.x > maxX) maxX = v.x;
                if (v.z < minZ) minZ = v.z;
                if (v.z > maxZ) maxZ = v.z;
            }

            float padX = Mathf.Max(0.001f, (maxX - minX) * 0.02f);
            float padZ = Mathf.Max(0.001f, (maxZ - minZ) * 0.02f);
            minX -= padX; maxX += padX;
            minZ -= padZ; maxZ += padZ;

            _sMinX = minX; _sMaxX = maxX;
            _sMinZ = minZ; _sMaxZ = maxZ;

            int n = SurfaceRes;
            _surfaceMap = new float[n * n];
            for (int k = 0; k < _surfaceMap.Length; k++) _surfaceMap[k] = float.NegativeInfinity;

            float sx = (maxX - minX) / (n - 1);
            float sz = (maxZ - minZ) / (n - 1);
            if (sx <= 0f || sz <= 0f) { _surfaceMap = null; return; }

            // 顶点投影：每个 (x,z) 格子记录最高的 y
            for (int i = 0; i < verts.Length; i++)
            {
                var v = verts[i];
                int ix = Mathf.Clamp(Mathf.RoundToInt((v.x - minX) / sx), 0, n - 1);
                int iz = Mathf.Clamp(Mathf.RoundToInt((v.z - minZ) / sz), 0, n - 1);
                int idx = iz * n + ix;
                if (v.y > _surfaceMap[idx]) _surfaceMap[idx] = v.y;
            }

            // 顶点稀疏处会留空，向邻居扩散两轮补上
            for (int pass = 0; pass < 2; pass++)
            {
                var src = (float[])_surfaceMap.Clone();
                for (int iz = 0; iz < n; iz++)
                for (int ix = 0; ix < n; ix++)
                {
                    int idx = iz * n + ix;
                    if (!float.IsNegativeInfinity(src[idx])) continue;

                    float best = float.NegativeInfinity;
                    for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int jz = iz + dz, jx = ix + dx;
                        if (jz < 0 || jz >= n || jx < 0 || jx >= n) continue;
                        float v2 = src[jz * n + jx];
                        if (v2 > best) best = v2;
                    }
                    if (!float.IsNegativeInfinity(best)) _surfaceMap[idx] = best;
                }
            }
        }

        /// <summary>
        /// 采样文物本体在某个世界 XZ 位置上的真实上表面高度。
        /// 落在模型范围外返回 -∞。
        /// </summary>
        float SampleSurfaceY(Vector3 worldPoint)
        {
            // 椭圆粗筛
            Vector3 local = transform.InverseTransformPoint(worldPoint);
            float ax = _halfX * 1.08f;
            float az = _halfZ * 1.08f;
            if (ax <= 0f || az <= 0f) return float.NegativeInfinity;

            float nx = local.x / ax;
            float nz = local.z / az;
            if (nx * nx + nz * nz > 1f) return float.NegativeInfinity;

            // 解析椭球兜底
            float ry = _halfY > 0.001f ? _halfY : shapeRadius.y;
            float dome = Mathf.Sqrt(Mathf.Max(0f, 1f - nx * nx - nz * nz)) * ry;
            float fallback = transform.position.y + dome;

            if (_surfaceMap == null) return fallback;

            // 查烘焙好的高度图
            float u = (local.x - _sMinX) / Mathf.Max(1e-5f, _sMaxX - _sMinX);
            float v = (local.z - _sMinZ) / Mathf.Max(1e-5f, _sMaxZ - _sMinZ);
            if (u < 0f || u > 1f || v < 0f || v > 1f) return fallback;

            int n = SurfaceRes;
            int ix = Mathf.Clamp(Mathf.RoundToInt(u * (n - 1)), 0, n - 1);
            int iz = Mathf.Clamp(Mathf.RoundToInt(v * (n - 1)), 0, n - 1);
            float y = _surfaceMap[iz * n + ix];

            if (float.IsNegativeInfinity(y)) return fallback;
            return transform.TransformPoint(new Vector3(local.x, y, local.z)).y;
        }

        // ---------- 交互 ----------
        /// <summary>
        /// <summary>
        /// 浮土清理完成。
        ///
        /// 现在的方案里，浮土本身就是被标记的土层，
        /// 刷子碰到就直接清掉，不需要在这里做切削。
        /// 所以只需要：隐藏装饰用的浮土模型 + 清掉残留标记。
        /// </summary>
        public void ClearOverburden()
        {
            if (OverburdenCleared) return;

            OverburdenCleared = true;
            if (_overburden != null) _overburden.gameObject.SetActive(false);
            if (_overburdenRenderer != null) _overburdenRenderer.enabled = false;

            // 保护土的地面标记（由编辑器工具生成），清完一起收掉
            var protectTop = transform.Find("ProtectTop");
            if (protectTop != null) protectTop.gameObject.SetActive(false);

            RecomputeBounds();

            // 清掉这一片的浮土标记（防止边缘还剩几个格子）
            var soil = FindSoil();
            if (soil != null)
            {
                Vector2 size = new Vector2(_halfX * 2.4f, _halfZ * 2.4f);
                soil.ClearLooseMark(transform.position, size);
            }

            OnOverburdenCleared?.Invoke(this);

            // 直接在这里弹提示，不依赖外部订阅。
            // 控制器在 VR 里可能因为设备未连接而被禁用，
            // 订阅者收不到事件，玩家就一直等不到「已清理」的反馈。
            ArtifactFeedback.ShowClearedTip(this);

            Debug.Log($"[Artifact] {displayName} 浮土已清除");
        }

        /// <summary>本件覆盖范围（含浮土余量），供刷子判断「这片是否已清完」。</summary>
        public Vector2 FootprintSize => new Vector2(_halfX * 2.4f, _halfZ * 2.4f);

        /// <summary>
        /// 建一块贴在土层顶面的深色薄片，表示「这里是保护土，铲不动」。
        ///
        /// 用普通材质而不是顶点色 —— 土层的材质拿不到顶点色，改颜色不会生效。
        /// 刷完浮土后由 ClearOverburden 隐藏。
        /// </summary>
        void EnsureProtectTop()
        {
            var t = transform.Find("ProtectTop");
            if (t == null)
            {
                // 用内置圆柱体，而不是运行时 new 一个 Mesh。
                // 运行时生成的 Mesh 没有资源实体，场景一存盘引用就丢了，
                // 保存后变成看不见的空物体。内置图元是资源，能正常序列化。
                var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                go.name = "ProtectTop";
                go.transform.SetParent(transform, false);

                var col = go.GetComponent<Collider>();
                if (col != null)
                {
                    if (Application.isPlaying) Destroy(col);
                    else DestroyImmediate(col);
                }

                var mr = go.GetComponent<MeshRenderer>();
                if (mr != null)
                {
                    mr.sharedMaterial = GetProtectMaterial();
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                }

                t = go.transform;
            }

            // 内置圆柱直径 1、高 2（以米计）。压成 2mm 厚的薄片。
            Vector2 fp = FootprintSize;
            t.localRotation = Quaternion.identity;
            t.localScale = new Vector3(fp.x, 0.001f, fp.y);
            t.localPosition = new Vector3(0f, 0.003f - transform.position.y, 0f);
            t.gameObject.SetActive(!OverburdenCleared);
        }

        static Material _protectMat;

        static Material GetProtectMaterial()
        {
            if (_protectMat != null) return _protectMat;

            var sh = Shader.Find("Standard");
            if (sh == null) sh = Shader.Find("Diffuse");

            // 深褐近黑，和生土（0.42,0.34,0.24）拉出明显差距
            _protectMat = new Material(sh) { name = "ProtectTop_Mat" };
            _protectMat.color = new Color(0.16f, 0.10f, 0.07f);
            if (_protectMat.HasProperty("_Glossiness")) _protectMat.SetFloat("_Glossiness", 0.04f);
            if (_protectMat.HasProperty("_Metallic")) _protectMat.SetFloat("_Metallic", 0f);
            return _protectMat;
        }

        /// <summary>
        /// 把覆盖范围内的土标记成「浮土」。
        ///
        /// 这样玩家看到的浅色区域就是浮土，要用刷子刷掉。
        /// 浮土本质还是土层，刷子像铲子一样把它削掉，
        /// 削到文物表面自然就停了，不存在「保护高度算不准」的问题。
        /// </summary>
        /// <summary>供 SoilLayer 在重建后回调，重新标记浮土。</summary>
        public void MarkSoilAsLoosePublic() { MarkSoilAsLoose(); }

        void MarkSoilAsLoose()
        {
            var soil = FindSoil();
            if (soil == null) return;

            Vector2 size = new Vector2(_halfX * 2.4f, _halfZ * 2.4f);
            float topY = transform.position.y + _halfY + overburdenThickness + 0.02f;
            int n = soil.MarkLooseSoil(transform.position, size, topY);
            if (n > 0)
                Debug.Log($"[Artifact] {displayName} 标记浮土 {n} 格");
        }

        SoilLayer FindSoil()
        {
            if (_soil == null) _soil = GetComponentInParent<SoilLayer>();
            if (_soil == null) _soil = UnityEngine.Object.FindObjectOfType<SoilLayer>();
            return _soil;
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
