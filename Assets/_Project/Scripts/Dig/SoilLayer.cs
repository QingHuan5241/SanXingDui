using System;
using System.Collections.Generic;
using UnityEngine;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 单层土壤：一张可升降的高度场网格 + 侧裙边。
    ///
    /// 核心思路
    ///   h[i,j]          顶点世界高度 —— 挖就是把它往下压
    ///   cleared[i,j]    该格是否已挖穿到层底（挖穿后不生成三角形 → 露出下一层）
    ///   scraped[i,j]    该格是否已刮平（算覆盖率用）
    ///
    /// 坐标约定（重要）
    ///   _h 里存的是 **世界 Y**，方便 GetHeightAt 直接返回。
    ///   网格顶点写的是 **局部坐标**（已减去 transform.position），
    ///   否则父物体一偏移，顶点会再叠加一次平移，土面就会悬空。
    ///
    /// 尺寸：4m × 4m，默认 81×81 顶点（5cm 一格），6561 个顶点。
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    [ExecuteAlways]
    public class SoilLayer : MonoBehaviour, IDigSystem
    {
        [Header("网格")]
        [Tooltip("顶点分辨率。81 → 4m/80 格 = 5cm")]
        [Range(9, 257)] public int resolution = 81;

        [Tooltip("覆盖的世界宽度（米）")]
        public float worldSize = 4f;

        [Header("层高（世界 Y）")]
        [Tooltip("本层顶面初始高度")]
        public float topY = 1.5f;

        [Tooltip("本层底面高度，挖到这里就算挖穿")]
        public float bottomY = 1.2f;

        [Header("外观")]
        public Material layerMaterial;

        /// <summary>土层自动材质的着色器名。这个着色器会把顶点色当反照率。</summary>
        public const string VertexColorShaderName = "SanXingDui/VertexColorLit";
        public Color layerColor = new Color(0.42f, 0.34f, 0.24f);

        [Tooltip("保护土颜色。文物周围那圈只能用洛阳铲铲的土，比生土深很多")]
        public Color protectSoilColor = new Color(0.16f, 0.10f, 0.07f);

        [Tooltip("侧壁（隔梁剖面）颜色，比顶面深，做出硬色带")]
        public Color sideWallColor = new Color(0.30f, 0.24f, 0.17f);

        [Tooltip("要不要生成四周侧裙边（剖面用）")]
        public bool generateSkirt = true;

        [Tooltip("UV 平铺：1 个贴图单位 = 多少米")]
        public float uvTiling = 1f;

        [Header("挖掘手感")]
        [Tooltip("每次 Dig 的最小下压量，防止轻碰没反应")]
        public float minDigStep = 0.002f;

        [Header("碰撞")]
        [Tooltip("生成 MeshCollider 供射线命中。关掉则挖不到")]
        public bool generateCollider = true;

        [Tooltip("碰撞体重建的最小间隔（秒）。太频繁会卡")]
        public float colliderRebuildInterval = 0.08f;

        // ---------- 事件（供 B / C 订阅，不要互相调方法） ----------

        /// <summary>本层某处第一次被挖穿（露出下一层）。</summary>
        public event Action<SoilLayer, Vector3> OnLayerBrokenThrough;

        /// <summary>刮面覆盖率变化超过 1% 时触发。</summary>
        public event Action<SoilLayer, float> OnScrapeProgress;

        // ---------- 数据 ----------
        float[,] _h;
        bool[,] _cleared;
        bool[,] _scraped;

        // 浮土标记：这一格是「覆盖在文物上的松散浮土」，颜色更浅。
        // 刷子把它削掉之前一直是这个状态，用来和普通生土区分。
        bool[,] _loose;
        int _looseCount;

        Vector3[] _verts;
        Vector3[] _normals;
        Color[] _colors;
        Vector2[] _uvs;
        readonly List<int> _tris = new List<int>();

        // 保护土的三角面单独放一份，走第二个子网格 + 第二个材质。
        // 这样三种土用材质颜色区分，不依赖顶点色
        // （这套土层的材质始终读不到顶点色，换过三种着色器都没用）。
        readonly List<int> _trisProtect = new List<int>();

        // 裙边顶点（与顶面顶点分开，才能有朝外的法线）
        Vector3[] _skirtVerts;
        Vector3[] _skirtNormals;
        Color[] _skirtColors;

        // 合并后的缓冲。预先分配、反复复用，避免每帧 new 出几百 KB 垃圾。
        // 挖土时每帧都会调 ApplyVertices，如果每次都重新分配，
        // 90fps 下会产生约 28MB/s 的垃圾，必然频繁触发 GC 卡顿（VR 里就是掉帧眩晕）。
        Vector3[] _allVerts;
        Vector3[] _allNormals;
        Color[] _allColors;
        Vector2[] _allUVs;
        int _allCount;

        Mesh _mesh;
        MeshFilter _mf;
        MeshRenderer _mr;
        MeshCollider _mc;

        Vector3 _origin;        // 网格西南角的世界坐标（= transform.position，XZ 用）
        float _baseY;           // transform.position.y，用来把世界 Y 转成局部 Y
        float _cell;            // 格子边长

        bool _ignoreArtifactProtection;   // 临时绕过文物保护（清土用）
        bool _dirtyVerts;

        /// <summary>
        /// 土面版本号。每次高度场被改动就 +1。
        /// 外部（比如标尺网格）可以只比较这个数，没变就不用重建，避免每帧白算。
        /// </summary>
        public int Version { get; private set; }
        bool _dirtyTris;
        bool _colliderDirty;
        float _lastColliderRebuild;

        int _clearedCount;
        int _scrapedCount;
        float _lastReportedScrape = -1f;
        bool _brokenReported;

        // ---------- IDigSystem ----------
        int VertexCount => resolution * resolution;
        int CellCount => (resolution - 1) * (resolution - 1);

        // 注意：_clearedCount 统计的是「顶点」，分母必须也是顶点数，
        // 用格子数会让 IsCleared 提前变 true（量纲不一致）
        public bool IsCleared => _clearedCount >= VertexCount;
        public float ClearedRatio => VertexCount == 0 ? 0f : (float)_clearedCount / VertexCount;
        public float ScrapedRatio => VertexCount == 0 ? 0f : (float)_scrapedCount / VertexCount;

        /// <summary>土面顶部世界高度。加了这个之后 DigTool 不用猜 topY 的语义。</summary>
        public float TopWorldY => topY;

        /// <summary>土面底部世界高度。</summary>
        public float BottomWorldY => bottomY;

        /// <summary>本层覆盖的世界范围（XZ 平面，min 在西南角）。</summary>
        public Rect WorldRectXZ
        {
            get
            {
                EnsureBuilt();
                return new Rect(_origin.x, _origin.z, worldSize, worldSize);
            }
        }

        // ---------- 生命周期 ----------
        void Awake()
        {
            CacheRefs();
            Build();
        }

#if UNITY_EDITOR
        void OnEnable()
        {
            if (Application.isPlaying) return;
            UnityEditor.EditorApplication.delayCall += () =>
            {
                if (this == null || Application.isPlaying) return;
                CacheRefs();
                // 编辑器下打开就重建一次，保证看到的和参数一致
                if (_mesh == null || _h == null) Build();
            };
        }
#endif

        void CacheRefs()
        {
            if (_mf == null) _mf = GetComponent<MeshFilter>();
            if (_mr == null) _mr = GetComponent<MeshRenderer>();
        }

        /// <summary>
        /// 惰性初始化。Awake 在某些情况下（编辑器下刚挂组件、脚本域重载后）
        /// 可能没跑到或跑得不完整，导致 _h 为 null，Dig 静默返回 0。
        /// 所有公开 API 入口都先调它，保证数据一定就绪。
        /// </summary>
        /// <summary>
        /// 重新应用所有文物的浮土标记。
        ///
        /// 为什么需要它
        ///   Build() 会重建 _loose 数组，之前标的浮土会全部丢失。
        ///   而 Artifact.OnEnable 和 SoilLayer.Build 的先后顺序不保证，
        ///   让土层在建成后主动问一遍注册表，就不依赖顺序了。
        /// </summary>
        public void ReapplyLooseMarks()
        {
            if (_loose == null) return;

            var all = ArtifactRegistry.All;
            for (int i = 0; i < all.Count; i++)
            {
                var a = all[i];
                if (a == null || !a.isActiveAndEnabled) continue;
                if (a.OverburdenCleared) continue;
                a.MarkSoilAsLoosePublic();
            }
        }

        void EnsureBuilt()
        {
            if (_h != null && _mesh != null) return;
            CacheRefs();
            Build();
        }

        void OnDestroy()
        {
            if (_mesh == null) return;
            if (Application.isPlaying) Destroy(_mesh);
            else DestroyImmediate(_mesh);
        }

        void LateUpdate()
        {
            // 顶点和三角面要一起更新：只更新顶点会用到旧的索引，
            // 只更新索引会用到旧的顶点位置。两者同为 _dirty 时合并成一次。
            if (_dirtyVerts)
            {
                ApplyVertices();
                _dirtyVerts = false;
            }

            if (_dirtyTris)
            {
                ApplyTriangles();
                _dirtyTris = false;
            }

            // 碰撞体重建节流：连续挖掘时每帧 cook 会拖慢帧率
            if (_colliderDirty && generateCollider &&
                Time.realtimeSinceStartup - _lastColliderRebuild >= colliderRebuildInterval)
            {
                RebuildCollider();
            }
        }

        // ---------- 构建 ----------
        [ContextMenu("重建网格")]
        public void Build()
        {
            CacheRefs();

            _origin = transform.position;
            _baseY = transform.position.y;
            _cell = worldSize / Mathf.Max(1, resolution - 1);

            int n = resolution;
            int vcount = n * n;

            _h = new float[n, n];
            _cleared = new bool[n, n];
            _scraped = new bool[n, n];
            _loose = new bool[n, n];
            _looseCount = 0;
            _verts = new Vector3[vcount];
            _normals = new Vector3[vcount];
            _colors = new Color[vcount];
            _uvs = new Vector2[vcount];

            _clearedCount = 0;
            _scrapedCount = 0;
            _brokenReported = false;

            for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
                _h[i, j] = topY;

            if (_mesh == null)
            {
                _mesh = new Mesh { name = $"SoilLayer_{name}" };
                _mesh.indexFormat = vcount > 65000
                    ? UnityEngine.Rendering.IndexFormat.UInt32
                    : UnityEngine.Rendering.IndexFormat.UInt16;
                _mesh.MarkDynamic();
            }

            BuildSkirtBuffers();
            ApplyVertices();
            ApplyTriangles();

            // Build 会重建 _loose，把之前标的浮土冲掉，这里补回来
            ReapplyLooseMarks();

            if (_mf != null) _mf.sharedMesh = _mesh;

            if (_mr != null)
            {
                // 没指定材质就自动兜底，避免品红
                if (layerMaterial != null)
                    _mr.sharedMaterial = layerMaterial;
                else
                {
                    // 自动材质在早先版本里用 Standard 生成过，并随场景一起存了盘。
                    // 那种材质不读顶点色，保护土和普通土看起来一模一样。
                    // 所以只要发现当前着色器不是顶点色版，就重新生成一次。
                    var cur = _mr.sharedMaterial;
                    bool needNew = cur == null || cur.shader == null ||
                                   cur.shader.name != VertexColorShaderName;
                    if (needNew)
                    {
                        // 旧材质是运行时生成的，换掉时顺手销毁，避免泄漏
                        if (cur != null && cur.name == "SoilLayer_AutoMat")
                        {
                            if (Application.isPlaying) Destroy(cur);
                            else DestroyImmediate(cur);
                        }
                        _mr.sharedMaterial = MakeFallbackMaterial(layerColor);
                    }
                }

                _mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                _mr.receiveShadows = true;

                // 第二个子网格 = 保护土，用深色材质。
                // 三种土就靠材质区分：生土（棕）/ 保护土（深褐）/ 浮土（浅，由 Artifact 的 Overburden 表现）。
                var mats = _mr.sharedMaterials;
                Material matNormal = _mr.sharedMaterial;
                bool needProtect = mats == null || mats.Length < 2 || mats[1] == null;
                if (!needProtect && mats[1].name != ProtectMatName) needProtect = true;

                if (needProtect)
                {
                    if (mats != null && mats.Length >= 2 && mats[1] != null)
                    {
                        if (Application.isPlaying) Destroy(mats[1]);
                        else DestroyImmediate(mats[1]);
                    }
                    _mr.sharedMaterials = new Material[] { matNormal, GetProtectMaterial() };
                }
            }

            EnsureCollider();
            RebuildCollider();
        }

        void BuildSkirtBuffers()
        {
            if (!generateSkirt)
            {
                _skirtVerts = Array.Empty<Vector3>();
                _skirtNormals = Array.Empty<Vector3>();
                _skirtColors = Array.Empty<Color>();
                return;
            }

            // 每段 4 个顶点（上起、上终、下起、下终），法线朝外，不与顶面共享
            int segs = resolution - 1;
            int count = segs * 4 * 4;   // 4 条边
            _skirtVerts = new Vector3[count];
            _skirtNormals = new Vector3[count];
            _skirtColors = new Color[count];
        }

        /// <summary>
        /// 兜底材质：按当前工程「实际启用」的渲染管线挑 shader。
        ///
        /// 不能按「装了哪个包」挑：本工程装了 HDRP 包但没指定管线资产，
        /// HDRP/Lit 能找到却编译不出可用变体，结果是整块土变品红。
        /// 判据必须是 GraphicsSettings.currentRenderPipeline 是否为空。
        /// </summary>
        Material _matProtect;
        const string ProtectMatName = "SoilLayer_ProtectMat";

        /// <summary>保护土用的材质（第二个子网格）。</summary>
        Material GetProtectMaterial()
        {
            if (_matProtect != null &&
                _matProtect.color == protectSoilColor) return _matProtect;

            var sh = Shader.Find("Standard");
            if (sh == null) sh = Shader.Find("Diffuse");
            if (sh == null) sh = Shader.Find("Sprites/Default");

            _matProtect = new Material(sh) { name = ProtectMatName };
            _matProtect.color = protectSoilColor;
            if (_matProtect.HasProperty("_Glossiness")) _matProtect.SetFloat("_Glossiness", 0.05f);
            if (_matProtect.HasProperty("_Metallic")) _matProtect.SetFloat("_Metallic", 0f);
            return _matProtect;
        }

        static Material MakeFallbackMaterial(Color c)
        {
            Shader shader = null;

            // 优先用自定义的顶点色着色器。
            // Standard 不读顶点色，SoilLayer 逐格算出来的生土/保护土颜色
            // 会整个丢掉，两种土看起来一模一样。
            shader = Shader.Find(VertexColorShaderName);

            if (shader == null)
            {
                var srp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;

                if (srp == null)
                {
                    shader = Shader.Find("Standard");       // 内置管线
                }
                else
                {
                    string t = srp.GetType().FullName;
                    if (t.Contains("Universal")) shader = Shader.Find("Universal Render Pipeline/Lit");
                    else if (t.Contains("HDRenderPipeline") || t.Contains("HighDefinition")) shader = Shader.Find("HDRP/Lit");
                }
            }

            if (shader == null) shader = Shader.Find("Standard");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Hidden/InternalErrorShader");

            var mat = new Material(shader) { name = "SoilLayer_AutoMat" };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", c);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.15f);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.15f);
            return mat;
        }

        // ---------- 顶点与法线 ----------
        void ApplyVertices()
        {
            int n = resolution;

            for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                int k = j * n + i;

                // 局部坐标：XZ 从 0 起铺，Y 用 (世界高度 - 物体世界 Y)
                _verts[k] = new Vector3(i * _cell, _h[i, j] - _baseY, j * _cell);

                // 解析法线：高度场梯度。比 RecalculateNormals 快一个数量级
                float hl = _h[Mathf.Max(0, i - 1), j];
                float hr = _h[Mathf.Min(n - 1, i + 1), j];
                float hd = _h[i, Mathf.Max(0, j - 1)];
                float hu = _h[i, Mathf.Min(n - 1, j + 1)];
                _normals[k] = new Vector3(hl - hr, 2f * _cell, hd - hu).normalized;

                // 顶点色：RGB 层色 + 噪声，A 存顶点 AO
                float noise = Mathf.PerlinNoise(i * 0.12f, j * 0.12f);
                Color c = Color.Lerp(layerColor, sideWallColor, _scraped[i, j] ? 0.25f : 0f);

                // 浮土：明显比生土浅、偏黄，一眼能看出「这里还需要刷」
                if (_loose[i, j]) c = Color.Lerp(c, protectSoilColor, 0.88f);

                c *= Mathf.Lerp(0.88f, 1.12f, noise);

                float neighborAvg = (hl + hr + hd + hu) * 0.25f;
                float ao = Mathf.Clamp(0.72f + (_h[i, j] - neighborAvg) * 3.2f, 0.55f, 1f);
                c.a = ao;
                _colors[k] = c;

                float tiling = Mathf.Max(0.01f, uvTiling);
                _uvs[k] = new Vector2(i * _cell / tiling, j * _cell / tiling);
            }

            ApplySkirtVertices();

            CombineVerts();
        }

        void ApplySkirtVertices()
        {
            if (!generateSkirt || _skirtVerts == null || _skirtVerts.Length == 0) return;

            int n = resolution;
            int segs = n - 1;
            int w = 0;

            float bottomLocalY = bottomY - _baseY;

            // 四个边，法线朝外
            for (int e = 0; e < 4; e++)
            for (int s = 0; s < segs; s++)
            {
                Vector3 p0, p1, normal;

                switch (e)
                {
                    case 0: // 南边 j = 0，法线 -Z
                        p0 = new Vector3(s * _cell, 0, 0);
                        p1 = new Vector3((s + 1) * _cell, 0, 0);
                        normal = Vector3.back;
                        break;
                    case 1: // 北边 j = n-1，法线 +Z
                        p0 = new Vector3(s * _cell, 0, (n - 1) * _cell);
                        p1 = new Vector3((s + 1) * _cell, 0, (n - 1) * _cell);
                        normal = Vector3.forward;
                        break;
                    case 2: // 西边 i = 0，法线 -X
                        p0 = new Vector3(0, 0, s * _cell);
                        p1 = new Vector3(0, 0, (s + 1) * _cell);
                        normal = Vector3.left;
                        break;
                    default: // 东边 i = n-1，法线 +X
                        p0 = new Vector3((n - 1) * _cell, 0, s * _cell);
                        p1 = new Vector3((n - 1) * _cell, 0, (s + 1) * _cell);
                        normal = Vector3.right;
                        break;
                }

                float y0 = HeightAtLocal(p0), y1 = HeightAtLocal(p1);

                // 上起、上终、下起、下终
                _skirtVerts[w + 0] = new Vector3(p0.x, y0, p0.z);
                _skirtVerts[w + 1] = new Vector3(p1.x, y1, p1.z);
                _skirtVerts[w + 2] = new Vector3(p0.x, bottomLocalY, p0.z);
                _skirtVerts[w + 3] = new Vector3(p1.x, bottomLocalY, p1.z);

                // 侧壁比顶面略暗，做出硬色带
                Color sc = sideWallColor * 0.92f;
                sc.a = 0.9f;

                for (int v = 0; v < 4; v++)
                {
                    _skirtNormals[w + v] = normal;
                    _skirtColors[w + v] = sc;
                }

                w += 4;
            }
        }

        /// <summary>按局部 XZ 查该处的世界高度。</summary>
        float HeightAtLocal(Vector3 localPos)
        {
            int i = Mathf.Clamp(Mathf.RoundToInt(localPos.x / _cell), 0, resolution - 1);
            int j = Mathf.Clamp(Mathf.RoundToInt(localPos.z / _cell), 0, resolution - 1);
            return _h[i, j] - _baseY;
        }

        void CombineVerts()
        {
            int surfaceCount = _verts.Length;
            int skirtCount = (_skirtVerts != null) ? _skirtVerts.Length : 0;
            int total = surfaceCount + skirtCount;

            // 缓冲区大小是固定的（顶点数在 Build 时确定），
            // 第一次分配后一直复用，不再产生垃圾
            if (_allVerts == null || _allVerts.Length != total)
            {
                _allVerts = new Vector3[total];
                _allNormals = new Vector3[total];
                _allColors = new Color[total];
                _allUVs = new Vector2[total];
            }

            Array.Copy(_verts, 0, _allVerts, 0, surfaceCount);
            Array.Copy(_normals, 0, _allNormals, 0, surfaceCount);
            Array.Copy(_colors, 0, _allColors, 0, surfaceCount);
            Array.Copy(_uvs, 0, _allUVs, 0, surfaceCount);

            if (skirtCount > 0)
            {
                Array.Copy(_skirtVerts, 0, _allVerts, surfaceCount, skirtCount);
                Array.Copy(_skirtNormals, 0, _allNormals, surfaceCount, skirtCount);
                Array.Copy(_skirtColors, 0, _allColors, surfaceCount, skirtCount);

                // 裙边 UV 用平面投影，避免拉成一条糊
                float t = Mathf.Max(0.01f, uvTiling);
                for (int k = 0; k < skirtCount; k++)
                {
                    Vector3 p = _skirtVerts[k];
                    _allUVs[surfaceCount + k] = new Vector2((p.x + p.z) / t, (p.y + 1f) / t);
                }
            }

            // 缓冲区长度正好等于 total，可以直接传数组（Unity 支持数组重载）
            _mesh.SetVertices(_allVerts);
            _mesh.SetNormals(_allNormals);
            _mesh.SetColors(_allColors);
            _mesh.SetUVs(0, _allUVs);

            _allCount = total;
        }

        // ---------- 三角形 ----------
        void ApplyTriangles()
        {
            int n = resolution;
            _tris.Clear();
            _trisProtect.Clear();

            // 顶面
            for (int j = 0; j < n - 1; j++)
            for (int i = 0; i < n - 1; i++)
            {
                // 四角都清空 → 不生成这个四边形，露出下一层
                if (_cleared[i, j] && _cleared[i + 1, j] &&
                    _cleared[i, j + 1] && _cleared[i + 1, j + 1])
                    continue;

                int v00 = j * n + i;
                int v10 = j * n + i + 1;
                int v01 = (j + 1) * n + i;
                int v11 = (j + 1) * n + i + 1;

                // 四角里只要有一格是保护土，这个四边形就归到保护土材质。
                // 边界会有一点锯齿，但 5cm 网格本来就粗糙，视觉上可以接受。
                bool isProtect = _loose != null &&
                    (_loose[i, j] || _loose[i + 1, j] || _loose[i, j + 1] || _loose[i + 1, j + 1]);

                var dst = isProtect ? _trisProtect : _tris;

                // 绕序保证法线朝 +Y
                dst.Add(v00); dst.Add(v01); dst.Add(v11);
                dst.Add(v00); dst.Add(v11); dst.Add(v10);
            }

            // 裙边（索引写在顶面之后）
            int skirtCount = (_skirtVerts != null) ? _skirtVerts.Length : 0;
            if (skirtCount > 0)
            {
                int baseIdx = n * n;
                int segs = n - 1;
                int quadCount = segs * 4;

                for (int q = 0; q < quadCount; q++)
                {
                    int o = baseIdx + q * 4;
                    // 上起(0) 上终(1) 下起(2) 下终(3)
                    _tris.Add(o + 0); _tris.Add(o + 2); _tris.Add(o + 3);
                    _tris.Add(o + 0); _tris.Add(o + 3); _tris.Add(o + 1);
                }
            }

            _mesh.subMeshCount = 2;
            _mesh.SetTriangles(_tris, 0);
            _mesh.SetTriangles(_trisProtect, 1);

            // Bounds 只在几何范围真的变化时才重算。
            // 顶面高度变化不影响 XZ 范围，竖向范围用 topY/bottomY 直接算，
            // 比 RecalculateBounds（遍历全部顶点）快得多。
            _mesh.bounds = new Bounds(
                new Vector3(worldSize * 0.5f, (topY + bottomY) * 0.5f - _baseY, worldSize * 0.5f),
                new Vector3(worldSize, Mathf.Max(0.1f, topY - bottomY), worldSize));

            _colliderDirty = true;
        }

        // ---------- 碰撞 ----------
        void EnsureCollider()
        {
            if (!generateCollider) return;

            _mc = GetComponent<MeshCollider>();
            if (_mc == null)
            {
                _mc = gameObject.AddComponent<MeshCollider>();
                _mc.convex = false;          // 静态网格，允许凹面
                _mc.cookingOptions = MeshColliderCookingOptions.None;
            }
        }

        void RebuildCollider()
        {
            if (!generateCollider || _mesh == null) return;
            if (_mc == null) EnsureCollider();
            if (_mc == null) return;

            // 必须先清空再赋值，否则 Unity 不会重新 cook
            _mc.sharedMesh = null;
            _mc.sharedMesh = _mesh;

            _colliderDirty = false;
            _lastColliderRebuild = Time.realtimeSinceStartup;
        }

        // ---------- 文物接触（供铲子做反馈） ----------
        /// <summary>最近一次 ScoopArea 是否因为碰到文物而削不下去。</summary>
        public bool LastScoopBlockedByArtifact { get; private set; }

        /// <summary>最近一次被挡住的文物。</summary>
        public Artifact LastScoopArtifact { get; private set; }

        // ---------- 铲面取土 ----------
        /// <summary>
        /// 铲面取土：把「铲面在 XZ 上覆盖的旋转矩形」内的土，统一削到 cutFloorY。
        ///
        /// 与 Dig() 的区别
        ///   Dig() 是「以点为心往四周衰减」，形状是漏斗。
        ///   ScoopArea() 是「一整片矩形扫过去」，整片齐平下削，
        ///   留下平底、边界清晰的坑——这才是铲面的切削形态。
        ///
        /// 为什么要旋转矩形而不是轴对齐盒子
        ///   铲子怎么拿、朝哪边，坑就该是什么形状。
        ///   轴对齐盒子会让「斜着铲」和「正着铲」挖出同一个朝向的坑，很假。
        /// </summary>
        public float ScoopArea(Vector3 worldCenterXZ, Vector2 size, float yawDegrees, float cutFloorY)
        {
            EnsureBuilt();
            if (_h == null || size.x <= 0f || size.y <= 0f) return 0f;

            int n = resolution;

            // 矩形的半对角长度 = 能覆盖到的最远距离。
            // 用它先框出一个粗略的索引范围，再在循环里做精确的旋转判定。
            float halfW = size.x * 0.5f;
            float halfD = size.y * 0.5f;
            float radius = Mathf.Sqrt(halfW * halfW + halfD * halfD);

            int i0 = Mathf.Clamp(Mathf.FloorToInt((worldCenterXZ.x - radius - _origin.x) / _cell), 0, n - 1);
            int i1 = Mathf.Clamp(Mathf.CeilToInt((worldCenterXZ.x + radius - _origin.x) / _cell), 0, n - 1);
            int j0 = Mathf.Clamp(Mathf.FloorToInt((worldCenterXZ.z - radius - _origin.z) / _cell), 0, n - 1);
            int j1 = Mathf.Clamp(Mathf.CeilToInt((worldCenterXZ.z + radius - _origin.z) / _cell), 0, n - 1);

            if (i0 > i1 || j0 > j1) return 0f;

            float floorY = Mathf.Max(cutFloorY, bottomY);

            // 同 BrushLooseSoil：高度场里不能出现非有限值
            if (float.IsNaN(floorY) || float.IsInfinity(floorY)) return 0f;

            // 把世界向量转到铲面局部（反向旋转 yaw），再用轴对齐判定
            float rad = -yawDegrees * Mathf.Deg2Rad;
            float cos = Mathf.Cos(rad);
            float sin = Mathf.Sin(rad);

            float removed = 0f;
            bool anyCleared = false;

            LastScoopBlockedByArtifact = false;
            LastScoopArtifact = null;

            for (int j = j0; j <= j1; j++)
            for (int i = i0; i <= i1; i++)
            {
                // 浮土是「另一种土」，只归刷子处理。
                //
                // 这样两种土就彻底分开了：
                //   铲子 -> ScoopArea      只动普通土
                //   刷子 -> BrushLooseSoil 只动浮土
                // 两边切削机制完全一样（区域、限深、边界），
                // 区别只在「各自认哪种土」。
                // 副作用正好是想要的：铲到文物上方会被浮土挡住，
                // 玩家只能换刷子 —— 这就是「保护」的实现方式。
                if (_loose != null && _loose[i, j])
                {
                    // 被浮土挡住 = 这下面有文物。
                    // 上报给铲子，让它弹「发现文物，请改用小工具」的提示，
                    // 否则玩家只会觉得「铲不动了」却不知道为什么。
                    if (!LastScoopBlockedByArtifact)
                    {
                        var hit = ArtifactRegistry.FindAt(
                            new Vector3(_origin.x + i * _cell, 0f, _origin.z + j * _cell));
                        if (hit != null)
                        {
                            LastScoopBlockedByArtifact = true;
                            LastScoopArtifact = hit;
                        }
                    }
                    continue;
                }

                // 该顶点相对铲面中心的偏移
                float dx = (_origin.x + i * _cell) - worldCenterXZ.x;
                float dz = (_origin.z + j * _cell) - worldCenterXZ.z;

                // 反旋转到铲面局部坐标
                float lx = dx * cos - dz * sin;
                float lz = dx * sin + dz * cos;

                if (Mathf.Abs(lx) > halfW || Mathf.Abs(lz) > halfD) continue;

                float cellFloor = floorY;

                if (_h[i, j] <= cellFloor) continue;

                float before = _h[i, j];
                _h[i, j] = cellFloor;
                removed += (before - cellFloor) * _cell * _cell;

                if (_scraped[i, j]) { _scraped[i, j] = false; _scrapedCount--; }

                if (_h[i, j] <= bottomY + 0.0005f && !_cleared[i, j])
                {
                    _cleared[i, j] = true;
                    _clearedCount++;
                    anyCleared = true;
                }
            }

            if (removed <= 0f) return 0f;

            _dirtyVerts = true;
            Version++;
            if (anyCleared) _dirtyTris = true;
            else _colliderDirty = true;

            if (!_brokenReported && anyCleared)
            {
                _brokenReported = true;
                OnLayerBrokenThrough?.Invoke(this, worldCenterXZ);
            }

            return removed;
        }

        /// <summary>
        /// 与 ScoopArea 相同，但忽略文物保护。
        ///
        /// 用途：文物刷完浮土后，需要把它周围清空到器物底部以下。
        /// 这时候文物自己就是被清理对象，不能再用它自己的保护高度挡着。
        /// </summary>
        public float ScoopAreaIgnoringArtifacts(Vector3 worldCenterXZ, Vector2 size,
                                               float yawDegrees, float cutFloorY)
        {
            bool prev = _ignoreArtifactProtection;
            _ignoreArtifactProtection = true;
            try { return ScoopArea(worldCenterXZ, size, yawDegrees, cutFloorY); }
            finally { _ignoreArtifactProtection = prev; }
        }

        /// <summary>
        /// 把文物覆盖范围内的土标记成「浮土」。
        /// 由 Artifact 在初始化时调用一次。
        ///
        /// 设计意图
        ///   浮土本质还是土层，只是颜色更浅、需要刷子才能去掉。
        ///   这样「保护」不再靠一个额外的高度限制，而是：
        ///   浮土本身就是土，刷子像铲子一样把它削掉，削到文物表面为止。
        ///   比之前「保护高度 + 进度」的方案简单得多，也不会残留。
        /// </summary>
        public int MarkLooseSoil(Vector3 worldCenterXZ, Vector2 size, float topY)
        {
            EnsureBuilt();
            if (_h == null || _loose == null) return 0;

            int n = resolution;
            float halfW = size.x * 0.5f;
            float halfD = size.y * 0.5f;
            float radius = Mathf.Sqrt(halfW * halfW + halfD * halfD);

            int i0 = Mathf.Clamp(Mathf.FloorToInt((worldCenterXZ.x - radius - _origin.x) / _cell), 0, n - 1);
            int i1 = Mathf.Clamp(Mathf.CeilToInt((worldCenterXZ.x + radius - _origin.x) / _cell), 0, n - 1);
            int j0 = Mathf.Clamp(Mathf.FloorToInt((worldCenterXZ.z - radius - _origin.z) / _cell), 0, n - 1);
            int j1 = Mathf.Clamp(Mathf.CeilToInt((worldCenterXZ.z + radius - _origin.z) / _cell), 0, n - 1);

            int marked = 0;
            for (int j = j0; j <= j1; j++)
            for (int i = i0; i <= i1; i++)
            {
                float wx = _origin.x + i * _cell;
                float wz = _origin.z + j * _cell;

                float dx = wx - worldCenterXZ.x;
                float dz = wz - worldCenterXZ.z;
                if (Mathf.Abs(dx) > halfW || Mathf.Abs(dz) > halfD) continue;

                if (_loose[i, j]) continue;

                _loose[i, j] = true;
                _looseCount++;
                marked++;
            }

            if (marked > 0) { _dirtyVerts = true; _dirtyTris = true; Version++; }
            return marked;
        }

        /// <summary>
        /// 刷子削浮土：只作用于标记为浮土、且高于 floorY 的格子。
        /// 和 ScoopArea 的区别是：普通生土不受影响，只有浮土会被削掉。
        /// </summary>
        public float BrushLooseSoil(Vector3 worldCenterXZ, Vector2 size, float yawDegrees,
                                    float floorY, float maxDepth)
        {
            EnsureBuilt();
            if (_h == null || _loose == null || size.x <= 0f || size.y <= 0f) return 0f;

            // 高度场里的每一个值都必须是有限的。
            // 一旦写进 ±∞ 或 NaN，网格包围盒会变成 Invalid AABB，
            // 编辑器会以每秒数 MB 的速度刷日志，直接把编译器卡死。
            if (float.IsNaN(floorY) || float.IsInfinity(floorY)) return 0f;

            int n = resolution;
            float halfW = size.x * 0.5f;
            float halfD = size.y * 0.5f;
            float radius = Mathf.Sqrt(halfW * halfW + halfD * halfD);

            int i0 = Mathf.Clamp(Mathf.FloorToInt((worldCenterXZ.x - radius - _origin.x) / _cell), 0, n - 1);
            int i1 = Mathf.Clamp(Mathf.CeilToInt((worldCenterXZ.x + radius - _origin.x) / _cell), 0, n - 1);
            int j0 = Mathf.Clamp(Mathf.FloorToInt((worldCenterXZ.z - radius - _origin.z) / _cell), 0, n - 1);
            int j1 = Mathf.Clamp(Mathf.CeilToInt((worldCenterXZ.z + radius - _origin.z) / _cell), 0, n - 1);

            float rad = -yawDegrees * Mathf.Deg2Rad;
            float cos = Mathf.Cos(rad);
            float sin = Mathf.Sin(rad);

            float removed = 0f;

            for (int j = j0; j <= j1; j++)
            for (int i = i0; i <= i1; i++)
            {
                if (!_loose[i, j]) continue;        // 只削浮土

                float dx = (_origin.x + i * _cell) - worldCenterXZ.x;
                float dz = (_origin.z + j * _cell) - worldCenterXZ.z;

                float lx = dx * cos - dz * sin;
                float lz = dx * sin + dz * cos;
                if (Mathf.Abs(lx) > halfW || Mathf.Abs(lz) > halfD) continue;

                // 每一格削到「该位置文物自己的表面」，而不是整片统一到一个高度。
                //
                // 为什么必须逐格算
                //   文物是曲面（椭球 + 噪声变形），一次刷的范围约 0.2m，
                //   跨过曲面的高低差可能有几厘米。
                //   如果整片用一个高度，曲面下弯的地方就会在器物上方留一层土 ——
                //   那层土已经"削过了"，浮土标记也被清掉，于是怎么刷都刷不掉。
                //   逐格取各自的表面高度，削完刚好贴着器物，不留残余。
                Vector3 cellWorld = new Vector3(_origin.x + i * _cell, 0f, _origin.z + j * _cell);
                float cellFloor = floorY;

                var cellArt = ArtifactRegistry.FindAt(cellWorld);
                if (cellArt != null)
                {
                    float sy = cellArt.ProtectFloorYAt(cellWorld);

                    // ProtectFloorYAt 在浮土没清完时会加上 overburdenThickness，
                    // 那是给铲子的保护高度；刷子就是要削掉这层，所以减回去。
                    if (!cellArt.OverburdenCleared) sy -= cellArt.overburdenThickness;

                    if (!float.IsNaN(sy) && !float.IsInfinity(sy)) cellFloor = sy;
                }

                cellFloor = Mathf.Max(cellFloor, BottomWorldY);

                // 一次性削到位：刷子扫到哪，那里的浮土就直接贴到器物表面。
                // 不按 maxDepth 一层层削的原因：
                //   土层是 5cm 一格，每帧只削 2cm 的话同一格要刷 2~3 帧才算完，
                //   实测 150 帧才掉 5 格，手感极差。
                float target = Mathf.Min(cellFloor, _h[i, j]);
                if (target >= _h[i, j]) continue;

                removed += (_h[i, j] - target) * _cell * _cell;
                _h[i, j] = target;

                // 已经贴到器物表面就取消浮土标记
                if (_h[i, j] <= cellFloor + 0.0005f)
                {
                    _loose[i, j] = false;
                    _looseCount--;
                }
            }

            if (removed <= 0f) return 0f;

            _dirtyVerts = true;
            Version++;
            _colliderDirty = true;
            return removed;
        }

        /// <summary>某点是否是浮土。</summary>
        public bool IsLooseAt(Vector3 worldPoint)
        {
            EnsureBuilt();
            if (_loose == null) return false;
            int n = resolution;
            int i = Mathf.Clamp(Mathf.RoundToInt((worldPoint.x - _origin.x) / _cell), 0, n - 1);
            int j = Mathf.Clamp(Mathf.RoundToInt((worldPoint.z - _origin.z) / _cell), 0, n - 1);
            return _loose[i, j];
        }

        /// <summary>还剩多少浮土格（0 表示清干净了）。</summary>
        public int LooseCount => _looseCount;

        /// <summary>
        /// 找离给定点最近的浮土格。searchRadius 内没有就返回 false。
        ///
        /// 用途：刷头差一点点就能碰上浮土时，不必让玩家精确对准 ——
        /// 在附近找一块最近的浮土直接刷，手感会宽容很多。
        /// </summary>
        public bool FindNearestLoose(Vector3 worldPoint, float searchRadius, out Vector3 result)
        {
            result = worldPoint;
            EnsureBuilt();
            if (_loose == null || _looseCount == 0) return false;

            int n = resolution;
            int gr = Mathf.Max(1, Mathf.CeilToInt(searchRadius / _cell));

            int ci = Mathf.RoundToInt((worldPoint.x - _origin.x) / _cell);
            int cj = Mathf.RoundToInt((worldPoint.z - _origin.z) / _cell);

            float best = float.MaxValue;
            bool found = false;

            int i0 = Mathf.Max(0, ci - gr), i1 = Mathf.Min(n - 1, ci + gr);
            int j0 = Mathf.Max(0, cj - gr), j1 = Mathf.Min(n - 1, cj + gr);

            for (int j = j0; j <= j1; j++)
            for (int i = i0; i <= i1; i++)
            {
                if (!_loose[i, j]) continue;

                float wx = _origin.x + i * _cell;
                float wz = _origin.z + j * _cell;
                float dx = wx - worldPoint.x;
                float dz = wz - worldPoint.z;
                float d2 = dx * dx + dz * dz;
                if (d2 > searchRadius * searchRadius) continue;
                if (d2 >= best) continue;

                best = d2;
                result = new Vector3(wx, 0f, wz);
                found = true;
            }
            return found;
        }

        /// <summary>
        /// 和 ScoopArea 完全一样，但只处理浮土（保护土），普通土一律跳过。
        ///
        /// 给洛阳铲用：洛阳铲能铲掉文物周围的保护土层，普通土留给铲子。
        /// 保护土被削掉以后就不再是浮土了（取消标记），
        /// 之后用普通铲子也能继续往下挖。
        ///
        /// 下限停在器物表面：器物是硬物，铲子到那儿自然铲不下去，
        /// 也避免把土挖到器物以下让器物悬空。
        /// </summary>
        public float ScoopLooseArea(Vector3 worldCenterXZ, Vector2 size, float yawDegrees, float cutFloorY)
        {
            EnsureBuilt();
            if (_h == null || _loose == null || size.x <= 0f || size.y <= 0f) return 0f;

            int n = resolution;

            float halfW = size.x * 0.5f;
            float halfD = size.y * 0.5f;
            float radius = Mathf.Sqrt(halfW * halfW + halfD * halfD);

            int i0 = Mathf.Clamp(Mathf.FloorToInt((worldCenterXZ.x - radius - _origin.x) / _cell), 0, n - 1);
            int i1 = Mathf.Clamp(Mathf.CeilToInt((worldCenterXZ.x + radius - _origin.x) / _cell), 0, n - 1);
            int j0 = Mathf.Clamp(Mathf.FloorToInt((worldCenterXZ.z - radius - _origin.z) / _cell), 0, n - 1);
            int j1 = Mathf.Clamp(Mathf.CeilToInt((worldCenterXZ.z + radius - _origin.z) / _cell), 0, n - 1);

            if (i0 > i1 || j0 > j1) return 0f;

            float floorY = Mathf.Max(cutFloorY, bottomY);
            if (float.IsNaN(floorY) || float.IsInfinity(floorY)) return 0f;

            float rad = -yawDegrees * Mathf.Deg2Rad;
            float cos = Mathf.Cos(rad);
            float sin = Mathf.Sin(rad);

            float removed = 0f;
            bool anyCleared = false;

            LastScoopBlockedByArtifact = false;
            LastScoopArtifact = null;

            for (int j = j0; j <= j1; j++)
            for (int i = i0; i <= i1; i++)
            {
                if (!_loose[i, j]) continue;        // 只处理保护土

                float dx = (_origin.x + i * _cell) - worldCenterXZ.x;
                float dz = (_origin.z + j * _cell) - worldCenterXZ.z;

                float lx = dx * cos - dz * sin;
                float lz = dx * sin + dz * cos;
                if (Mathf.Abs(lx) > halfW || Mathf.Abs(lz) > halfD) continue;

                Vector3 cellWorld = new Vector3(_origin.x + i * _cell, 0f, _origin.z + j * _cell);

                // 下限停到器物表面
                float cellFloor = floorY;
                float artSurface = float.NaN;
                var art = ArtifactRegistry.FindAt(cellWorld);
                if (art != null)
                {
                    float sy = art.ProtectFloorYAt(cellWorld);
                    if (!art.OverburdenCleared) sy -= art.overburdenThickness;
                    if (!float.IsNaN(sy) && !float.IsInfinity(sy))
                    {
                        artSurface = sy;
                        cellFloor = Mathf.Max(cellFloor, sy);
                    }
                }
                cellFloor = Mathf.Max(cellFloor, bottomY);

                if (_h[i, j] <= cellFloor) continue;

                float before = _h[i, j];
                _h[i, j] = cellFloor;
                removed += (before - cellFloor) * _cell * _cell;

                if (_scraped[i, j]) { _scraped[i, j] = false; _scrapedCount--; }

                // 只有真正削到器物表面，才算这格的保护土铲干净了。
                //
                // 之前是无条件取消标记，于是铲刃还悬在器物上方时，
                // 只削掉薄薄一层就把标记清了，剩下的土变成「普通土」——
                // 手铲再也铲不动它，刷子也不认它，就成了夹在保护土和器物之间
                // 那层谁也处理不了的多余土。
                bool reachedArtifact = float.IsNaN(artSurface) ||
                                       _h[i, j] <= artSurface + 0.0005f;

                if (reachedArtifact)
                {
                    _loose[i, j] = false;
                    _looseCount--;
                }

                if (_h[i, j] <= bottomY + 0.0005f && !_cleared[i, j])
                {
                    _cleared[i, j] = true;
                    _clearedCount++;
                    anyCleared = true;
                }
            }

            if (removed <= 0f) return 0f;

            _dirtyVerts = true;
            _dirtyTris = true;              // 保护土被铲掉了 -> 子网格要重分
            Version++;
            if (!anyCleared) _colliderDirty = true;

            return removed;
        }

        /// <summary>
        /// 直接把范围内的浮土清掉（不做逐帧切削，碰到就清）。
        ///
        /// 高度落到该位置的器物表面：浮土没了，器物正好露出来。
        /// 该位置没有器物时，往下落一个固定厚度，看起来就是把松土扫走了。
        /// </summary>
        public int ClearLooseAt(Vector3 worldCenterXZ, float radius)
        {
            EnsureBuilt();
            if (_loose == null || _looseCount == 0 || radius <= 0f) return 0;

            int n = resolution;
            int gr = Mathf.Max(1, Mathf.CeilToInt(radius / _cell));

            int ci = Mathf.RoundToInt((worldCenterXZ.x - _origin.x) / _cell);
            int cj = Mathf.RoundToInt((worldCenterXZ.z - _origin.z) / _cell);

            int i0 = Mathf.Max(0, ci - gr), i1 = Mathf.Min(n - 1, ci + gr);
            int j0 = Mathf.Max(0, cj - gr), j1 = Mathf.Min(n - 1, cj + gr);

            float r2 = radius * radius;
            int cleared = 0;

            for (int j = j0; j <= j1; j++)
            for (int i = i0; i <= i1; i++)
            {
                if (!_loose[i, j]) continue;

                float wx = _origin.x + i * _cell;
                float wz = _origin.z + j * _cell;
                float dx = wx - worldCenterXZ.x;
                float dz = wz - worldCenterXZ.z;
                if (dx * dx + dz * dz > r2) continue;

                Vector3 wp = new Vector3(wx, 0f, wz);

                // 默认往下落 6cm（松土被扫走的感觉）
                float target = _h[i, j] - 0.06f;

                var art = ArtifactRegistry.FindAt(wp);
                if (art != null)
                {
                    float sy = art.ProtectFloorYAt(wp);
                    // 浮土还没清完时 ProtectFloorYAt 会加上浮土层厚度，
                    // 那是给铲子的保护高度；这里要的是器物真实表面。
                    if (!art.OverburdenCleared) sy -= art.overburdenThickness;
                    if (!float.IsNaN(sy) && !float.IsInfinity(sy)) target = sy;
                }

                target = Mathf.Max(target, bottomY);
                if (target < _h[i, j]) _h[i, j] = target;

                _loose[i, j] = false;
                _looseCount--;
                cleared++;
            }

            if (cleared > 0)
            {
                _dirtyVerts = true;
                _dirtyTris = true;          // 保护土标记变了 -> 子网格要重分
                _colliderDirty = true;
                Version++;
            }
            return cleared;
        }

        /// <summary>统计指定范围内还剩多少浮土格。</summary>
        public int LooseCountInArea(Vector3 worldCenterXZ, Vector2 size)
        {
            EnsureBuilt();
            if (_loose == null || _looseCount == 0) return 0;

            int n = resolution;
            float halfW = size.x * 0.5f;
            float halfD = size.y * 0.5f;

            int i0 = Mathf.Clamp(Mathf.FloorToInt((worldCenterXZ.x - halfW - _origin.x) / _cell), 0, n - 1);
            int i1 = Mathf.Clamp(Mathf.CeilToInt((worldCenterXZ.x + halfW - _origin.x) / _cell), 0, n - 1);
            int j0 = Mathf.Clamp(Mathf.FloorToInt((worldCenterXZ.z - halfD - _origin.z) / _cell), 0, n - 1);
            int j1 = Mathf.Clamp(Mathf.CeilToInt((worldCenterXZ.z + halfD - _origin.z) / _cell), 0, n - 1);

            int cnt = 0;
            for (int j = j0; j <= j1; j++)
            for (int i = i0; i <= i1; i++)
            {
                if (!_loose[i, j]) continue;
                float wx = _origin.x + i * _cell;
                float wz = _origin.z + j * _cell;
                if (Mathf.Abs(wx - worldCenterXZ.x) > halfW) continue;
                if (Mathf.Abs(wz - worldCenterXZ.z) > halfD) continue;
                cnt++;
            }
            return cnt;
        }

        /// <summary>清掉指定范围内的所有浮土标记（不论高度）。</summary>
        public int ClearLooseMark(Vector3 worldCenterXZ, Vector2 size)
        {
            EnsureBuilt();
            if (_loose == null || _looseCount == 0) return 0;

            int n = resolution;
            float halfW = size.x * 0.5f;
            float halfD = size.y * 0.5f;

            int i0 = Mathf.Clamp(Mathf.FloorToInt((worldCenterXZ.x - halfW - _origin.x) / _cell), 0, n - 1);
            int i1 = Mathf.Clamp(Mathf.CeilToInt((worldCenterXZ.x + halfW - _origin.x) / _cell), 0, n - 1);
            int j0 = Mathf.Clamp(Mathf.FloorToInt((worldCenterXZ.z - halfD - _origin.z) / _cell), 0, n - 1);
            int j1 = Mathf.Clamp(Mathf.CeilToInt((worldCenterXZ.z + halfD - _origin.z) / _cell), 0, n - 1);

            int cleared = 0;
            for (int j = j0; j <= j1; j++)
            for (int i = i0; i <= i1; i++)
            {
                if (!_loose[i, j]) continue;
                float wx = _origin.x + i * _cell;
                float wz = _origin.z + j * _cell;
                if (Mathf.Abs(wx - worldCenterXZ.x) > halfW) continue;
                if (Mathf.Abs(wz - worldCenterXZ.z) > halfD) continue;

                _loose[i, j] = false;
                _looseCount--;
                cleared++;
            }

            if (cleared > 0) { _dirtyVerts = true; Version++; }
            return cleared;
        }

        // ---------- 挖掘 ----------
        public float Dig(Vector3 worldPoint, float radius, float depth)
        {
            EnsureBuilt();
            if (_h == null || radius <= 0f) return 0f;

            int n = resolution;
            float gx = (worldPoint.x - _origin.x) / _cell;
            float gz = (worldPoint.z - _origin.z) / _cell;

            // 用真实距离归一化，避免 radius/_cell 取整导致手感被放大
            float invR = 1f / radius;
            int gr = Mathf.Max(1, Mathf.CeilToInt(radius / _cell));

            int i0 = Mathf.Max(0, Mathf.FloorToInt(gx) - gr);
            int i1 = Mathf.Min(n - 1, Mathf.CeilToInt(gx) + gr);
            int j0 = Mathf.Max(0, Mathf.FloorToInt(gz) - gr);
            int j1 = Mathf.Min(n - 1, Mathf.CeilToInt(gz) + gr);

            float removed = 0f;
            float step = Mathf.Max(depth, minDigStep);
            bool anyCleared = false;

            for (int j = j0; j <= j1; j++)
            for (int i = i0; i <= i1; i++)
            {
                float dx = (i - gx) * _cell;
                float dz = (j - gz) * _cell;
                float d = Mathf.Sqrt(dx * dx + dz * dz) * invR;
                if (d >= 1f) continue;

                // 二次衰减：中心深、边缘自然过渡 → 碗形坑而不是圆柱坑
                float fall = 1f - d * d;
                float before = _h[i, j];
                float target = Mathf.Max(bottomY, _h[i, j] - step * fall);
                if (target >= before) continue;

                _h[i, j] = target;
                removed += (before - target) * _cell * _cell;

                // 挖过的地方不再算「已刮平」
                if (_scraped[i, j]) { _scraped[i, j] = false; _scrapedCount--; }

                if (_h[i, j] <= bottomY + 0.0005f && !_cleared[i, j])
                {
                    _cleared[i, j] = true;
                    _clearedCount++;
                    anyCleared = true;
                }
            }

            _dirtyVerts = true;
            Version++;
            if (anyCleared) _dirtyTris = true;
            else _colliderDirty = true;

            if (!_brokenReported && anyCleared)
            {
                _brokenReported = true;
                OnLayerBrokenThrough?.Invoke(this, worldPoint);
            }

            return removed;
        }

        // ---------- 刮面 ----------
        public int Scrape(Vector3 worldPoint, float radius)
        {
            EnsureBuilt();
            if (_h == null || radius <= 0f) return 0;

            int n = resolution;
            float gx = (worldPoint.x - _origin.x) / _cell;
            float gz = (worldPoint.z - _origin.z) / _cell;
            float invR = 1f / radius;
            int gr = Mathf.Max(1, Mathf.CeilToInt(radius / _cell));

            int i0 = Mathf.Max(0, Mathf.FloorToInt(gx) - gr);
            int i1 = Mathf.Min(n - 1, Mathf.CeilToInt(gx) + gr);
            int j0 = Mathf.Max(0, Mathf.FloorToInt(gz) - gr);
            int j1 = Mathf.Min(n - 1, Mathf.CeilToInt(gz) + gr);

            // 先找邻域最低点 —— 刮平的物理直觉就是「向低处收敛」
            float low = float.MaxValue;
            for (int j = j0; j <= j1; j++)
            for (int i = i0; i <= i1; i++)
            {
                float dx = (i - gx) * _cell;
                float dz = (j - gz) * _cell;
                if (Mathf.Sqrt(dx * dx + dz * dz) * invR >= 1f) continue;
                if (_h[i, j] < low) low = _h[i, j];
            }
            if (low == float.MaxValue) return 0;

            int newlyScraped = 0;
            bool anyCleared = false;

            for (int j = j0; j <= j1; j++)
            for (int i = i0; i <= i1; i++)
            {
                float dx = (i - gx) * _cell;
                float dz = (j - gz) * _cell;
                if (Mathf.Sqrt(dx * dx + dz * dz) * invR >= 1f) continue;

                _h[i, j] = Mathf.Lerp(_h[i, j], low, 0.35f);

                // 刮到层底也算挖穿
                if (_h[i, j] <= bottomY + 0.0005f && !_cleared[i, j])
                {
                    _cleared[i, j] = true;
                    _clearedCount++;
                    anyCleared = true;
                }

                // 判定「已刮平」：看这个格子与邻域最低点的差距有没有被抹到阈值内。
                // 注意不能用 (_h[i,j] - low) —— Lerp 每次只收敛 35%，
                // 第一次调用时差距还很大，永远判不上，覆盖率就会一直是 0。
                // 正确做法是看「本格与周围的最大高差」，代表这一小块平不平。
                if (!_scraped[i, j])
                {
                    float localMax = _h[i, j];
                    float localMin = _h[i, j];
                    for (int nj = Mathf.Max(0, j - 1); nj <= Mathf.Min(n - 1, j + 1); nj++)
                    for (int ni = Mathf.Max(0, i - 1); ni <= Mathf.Min(n - 1, i + 1); ni++)
                    {
                        if (_h[ni, nj] > localMax) localMax = _h[ni, nj];
                        if (_h[ni, nj] < localMin) localMin = _h[ni, nj];
                    }

                    if (localMax - localMin < 0.004f)   // 4mm 内算平
                    {
                        _scraped[i, j] = true;
                        _scrapedCount++;
                        newlyScraped++;
                    }
                }
            }

            _dirtyVerts = true;
            Version++;
            if (anyCleared) _dirtyTris = true;
            else _colliderDirty = true;

            float ratio = ScrapedRatio;
            if (Mathf.Abs(ratio - _lastReportedScrape) > 0.01f)
            {
                _lastReportedScrape = ratio;
                OnScrapeProgress?.Invoke(this, ratio);
            }

            return newlyScraped;
        }

        // ---------- 查询 ----------
        public float GetHeightAt(Vector3 worldPoint)
        {
            EnsureBuilt();
            if (_h == null) return topY;
            int n = resolution;
            int i = Mathf.Clamp(Mathf.RoundToInt((worldPoint.x - _origin.x) / _cell), 0, n - 1);
            int j = Mathf.Clamp(Mathf.RoundToInt((worldPoint.z - _origin.z) / _cell), 0, n - 1);
            return _h[i, j];
        }

        /// <summary>
        /// 查询「铲面覆盖范围内」的最高土面。
        ///
        /// 为什么不能只查中心点：
        ///   铲面是 30×26cm 的一片，中心点可能在已经挖过的坑里，
        ///   而铲面边缘还压着没挖的土。只查中心会误判成「这里已经挖平了」，
        ///   表现为铲子扫过坑边却铲不动。
        /// </summary>
        public float GetMaxHeightInArea(Vector3 worldCenterXZ, Vector2 size, float yawDegrees)
        {
            EnsureBuilt();
            if (_h == null) return topY;

            int n = resolution;

            float halfW = size.x * 0.5f;
            float halfD = size.y * 0.5f;
            float radius = Mathf.Sqrt(halfW * halfW + halfD * halfD);

            int i0 = Mathf.Clamp(Mathf.FloorToInt((worldCenterXZ.x - radius - _origin.x) / _cell), 0, n - 1);
            int i1 = Mathf.Clamp(Mathf.CeilToInt((worldCenterXZ.x + radius - _origin.x) / _cell), 0, n - 1);
            int j0 = Mathf.Clamp(Mathf.FloorToInt((worldCenterXZ.z - radius - _origin.z) / _cell), 0, n - 1);
            int j1 = Mathf.Clamp(Mathf.CeilToInt((worldCenterXZ.z + radius - _origin.z) / _cell), 0, n - 1);

            float rad = -yawDegrees * Mathf.Deg2Rad;
            float cos = Mathf.Cos(rad);
            float sin = Mathf.Sin(rad);

            float maxH = float.MinValue;
            for (int j = j0; j <= j1; j++)
            for (int i = i0; i <= i1; i++)
            {
                float dx = (_origin.x + i * _cell) - worldCenterXZ.x;
                float dz = (_origin.z + j * _cell) - worldCenterXZ.z;

                float lx = dx * cos - dz * sin;
                float lz = dx * sin + dz * cos;

                if (Mathf.Abs(lx) > halfW || Mathf.Abs(lz) > halfD) continue;
                if (_h[i, j] > maxH) maxH = _h[i, j];
            }

            return maxH == float.MinValue ? GetHeightAt(worldCenterXZ) : maxH;
        }

        /// <summary>某点是否已被挖穿（该处已露出下一层）。</summary>
        public bool IsClearedAt(Vector3 worldPoint)
        {
            if (_h == null) return false;
            int n = resolution;
            int i = Mathf.Clamp(Mathf.RoundToInt((worldPoint.x - _origin.x) / _cell), 0, n - 1);
            int j = Mathf.Clamp(Mathf.RoundToInt((worldPoint.z - _origin.z) / _cell), 0, n - 1);
            return _cleared[i, j];
        }

        /// <summary>该格是否已刮平（供判分用）。</summary>
        public bool IsScrapedAt(Vector3 worldPoint)
        {
            if (_h == null) return false;
            int n = resolution;
            int i = Mathf.Clamp(Mathf.RoundToInt((worldPoint.x - _origin.x) / _cell), 0, n - 1);
            int j = Mathf.Clamp(Mathf.RoundToInt((worldPoint.z - _origin.z) / _cell), 0, n - 1);
            return _scraped[i, j];
        }

        /// <summary>把本层重置为初始状态（重玩当前关卡用）。</summary>
        [ContextMenu("重置本层")]
        public void ResetLayer()
        {
            Build();
        }

        /// <summary>
        /// 本层不持有文物引用，只提供高度查询。
        /// 文物显露由 ArtifactSpawner 逐帧调用 GetHeightAt 比对埋深。
        /// </summary>
        public void RevealArtifacts() { }

        // ---------- 编辑器辅助 ----------
        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.4f, 0.8f, 1f, 0.6f);
            Vector3 c = new Vector3(_origin.x + worldSize * 0.5f, topY, _origin.z + worldSize * 0.5f);
            Gizmos.DrawWireCube(c, new Vector3(worldSize, 0f, worldSize));

            Gizmos.color = new Color(1f, 0.6f, 0.2f, 0.6f);
            Vector3 cb = new Vector3(_origin.x + worldSize * 0.5f, bottomY, _origin.z + worldSize * 0.5f);
            Gizmos.DrawWireCube(cb, new Vector3(worldSize, 0f, worldSize));
        }
    }
}
