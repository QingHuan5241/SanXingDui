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
    public class SoilLayer : MonoBehaviour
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

        [Header("贴图（留空则用纯色）")]
        [Tooltip("底色贴图。会和 layerColor 相乘，所以颜色仍然由 layerColor 控制")]
        public Texture2D albedoTexture;

        [Tooltip("法线贴图。导入时必须把 Texture Type 设成 Normal map")]
        public Texture2D normalTexture;

        [Tooltip("贴图平铺：几米一次重复。数值越小图案越大")]
        public float textureTiling = 2f;

        /// <summary>土层自动材质的着色器名。这个着色器会把顶点色当反照率。</summary>
        public const string VertexColorShaderName = "SanXingDui/VertexColorLit";
        public Color layerColor = new Color(0.42f, 0.34f, 0.24f);

        [Tooltip("保护土颜色。文物周围那圈只能用洛阳铲铲的土，比生土深很多")]
        public Color protectSoilColor = new Color(0.16f, 0.10f, 0.07f);

        [Tooltip("侧壁（隔梁剖面）颜色，比顶面深，做出硬色带")]
        public Color sideWallColor = new Color(0.30f, 0.24f, 0.17f);

        [Tooltip("坑壁/裙边相对顶面的明暗系数。1 = 一样亮，调小则剖面更沉")]
        [Range(0.1f, 1.5f)]
        public float wallDarken = 0.95f;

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
        public float colliderRebuildInterval = 0.15f;

        // ---------- 事件（供 B / C 订阅，不要互相调方法） ----------

        /// <summary>本层某处第一次被挖穿（露出下一层）。</summary>
        public event Action<SoilLayer, Vector3> OnLayerBrokenThrough;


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

        // 挖出来的坑壁（近乎垂直的四边形）单独放第三个子网格。
        //
        // 为什么必须拆出来
        //   高度场里一格只有 5cm 宽，坑壁却有一整层的落差（0.2 / 0.6 / 0.7 米）。
        //   同一个四边形横跨 5cm、竖跨 0.6 米，UV 只能在 5cm 里铺一遍，
        //   贴图就被拉成一道道竖直的糊条，看着像木纹，完全不像剖面。
        //   坑壁单独用不带贴图的材质，只吃顶点色，
        //   于是三层坑壁就是三条干净的颜色带 —— 这正是「分层」要看到的东西。
        readonly List<int> _trisWall = new List<int>();

        // 坑壁自己的顶点（不与顶面共用）。
        //
        // 为什么要独立顶点
        //   坑壁四边形如果复用顶面的 4 个角顶点，就只能共用顶面那套 0~1 的 UV，
        //   贴图在 5cm 宽的横向空间里铺一整层高度，必然被拉成竖直糊条。
        //   独立之后可以按「沿墙水平距离 / 竖直高度」的真实米数给 UV，
        //   贴图像包住墙面一样均匀，剖面才有土的质感而不是一块纯色板。
        Vector3[] _wallVerts;
        Vector3[] _wallNormals;
        Color[] _wallColors;
        Vector2[] _wallUVs;
        int _wallVertCount;

        // 判定为「坑壁」的最小落差，单位是格子宽度的倍数。
        // 1.2 大约相当于 50° 的坡，正常的地面起伏到不了，
        // 只有挖穿留下的断面才会超过。
        const float WallSlopeThreshold = 1.2f;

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
        bool _brokenReported;

        // ---------- 对外查询 ----------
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
                _mesh = new Mesh { name = name };
                _mesh.indexFormat = vcount > 65000
                    ? UnityEngine.Rendering.IndexFormat.UInt32
                    : UnityEngine.Rendering.IndexFormat.UInt16;
                _mesh.MarkDynamic();
            }

            BuildSkirtBuffers();
            BuildStaticVertexCache();
            _tangentDirty = true;
            _colorsDirtyForUpload = true;
            _uvsDirtyForUpload = true;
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
                    // 除了着色器不对，贴图/颜色变了也要重建材质，
                    // 否则改了 albedoTexture、layerColor 后不会生效。
                    bool needNew = cur == null || cur.shader == null ||
                                   cur.shader.name != VertexColorShaderName ||
                                   _matTexCached != albedoTexture ||
                                   _matNormalCached != normalTexture ||
                                   _matColorCached != layerColor;
                    if (needNew)
                    {
                        // 旧材质是运行时生成的，换掉时顺手销毁，避免泄漏
                        if (cur != null && cur.name == "SoilLayer_AutoMat")
                        {
                            if (Application.isPlaying) Destroy(cur);
                            else DestroyImmediate(cur);
                        }
                        _mr.sharedMaterial = MakeFallbackMaterial(layerColor);
                        _matTexCached = albedoTexture;
                        _matNormalCached = normalTexture;
                        _matColorCached = layerColor;
                    }
                }

                // 每次都把贴图/颜色刷一遍。
                // 不放在 needNew 分支里，是因为材质可能是旧版本存下来的，
                // 那时还没有贴图字段，光靠 needNew 判断不一定能覆盖到。
                ApplyMaterialParams(_mr.sharedMaterial, layerColor);

                _mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                _mr.receiveShadows = true;

                // 第二个子网格 = 保护土，用深色材质。
                // 三个子网格就靠材质区分：
                //   0 生土（带贴图）/ 1 保护土（深褐）/ 2 坑壁与裙边（纯色，无贴图）
                //
                // 注意：这两块材质有可能被早先版本存进了场景（材质实例会跟着场景序列化）。
                // 所以不能只在「材质名不对」时重建，否则改了 wallDarken、保护土颜色
                // 之后场景里那份旧材质会一直留着，怎么调都不生效。
                // 这里改成每次 Build 都重新写一遍参数，重建和复用两条路都会刷新。
                var mats = _mr.sharedMaterials;
                Material matNormal = _mr.sharedMaterial;
                bool needNewMats = mats == null || mats.Length < 3 ||
                                   mats[1] == null || mats[1].name != ProtectMatName ||
                                   mats[2] == null || mats[2].name != WallMatName;

                if (needNewMats)
                {
                    if (mats != null)
                        for (int i = 1; i < mats.Length; i++)
                        {
                            if (mats[i] == null) continue;
                            if (Application.isPlaying) Destroy(mats[i]);
                            else DestroyImmediate(mats[i]);
                        }

                    _mr.sharedMaterials = new Material[]
                    {
                        matNormal, GetProtectMaterial(), GetWallMaterial()
                    };
                    mats = _mr.sharedMaterials;
                }

                // 保护土：只是颜色不同的一种土
                var matProtect = mats[1];
                if (matProtect.HasProperty("_Color")) matProtect.SetColor("_Color", protectSoilColor);
                else matProtect.color = protectSoilColor;

                // 坑壁 / 裙边：和顶面用同一张贴图、同一套颜色与光照参数，
// 三层土各用各的 albedoTexture，侧面就是这三种土本身的断面，
// 不再单独换纹理，也不再单独调整明暗。
                var matWall = mats[2];
                // 顶面走 ApplyMaterialParams，_Color = layerColor，
                // 顶点色里也带了一次 layerColor（BuildWallVertices 里写入）。
                // 坑壁要看起来是「同一种土」，必须用完全相同的组合：
                //   _Color = layerColor，顶点色 = layerColor，贴图 = 本层 albedo。
                // 之前这里用 0.95 的灰，等于少乘了一次层色，
                // 断面比顶面浅、发灰，像另一种土。
                Color wallTint = layerColor;
                if (matWall.HasProperty("_Color")) matWall.SetColor("_Color", wallTint);

                if (matWall.HasProperty("_MainTex"))
                {
                    matWall.SetTexture("_MainTex", albedoTexture);
                    // 和顶面 ApplyMaterialParams 用同一个平铺值，
                    // 坑壁 UV 现在是 0~1 归一化，这样断面和地表的贴图密度一致。
                    float tileW = Mathf.Max(0.1f, textureTiling);
                    var wallScale = new Vector2(worldSize / tileW, worldSize / tileW);
                    matWall.SetTextureScale("_MainTex", wallScale);
                }
                if (matWall.HasProperty("_BumpMap") && normalTexture != null)
                {
                    matWall.SetTexture("_BumpMap", normalTexture);
                    matWall.SetFloat("_BumpScale", 0.9f);
                    float tileB = Mathf.Max(0.1f, textureTiling);
                    matWall.SetTextureScale("_BumpMap", new Vector2(worldSize / tileB, worldSize / tileB));
                    matWall.EnableKeyword("_NORMALMAP");
                }

                // 坑壁的环境光和 AO 与顶面保持一致。
                //
                // 之前给坑壁单独调了一套「天地两色都接近 1」的强环境光并把 AO 关掉，
                // 是为了让背光面不发黑；但那套补光把贴图本色整个洗掉了，
                // 断面看起来是一块均匀的灰绿色带子，和顶面像是两种不同的土。
                // 现在三层土各自用同一张 albedo、同一套光照参数，
                // 侧面和顶面在颜色与纹理上自然统一。
                // 背光面的亮度由着色器里的半球环境光保证，不需要再单独拔高。
                if (matWall.HasProperty("_AmbSky")) matWall.SetColor("_AmbSky", new Color(0.46f, 0.47f, 0.52f));
                if (matWall.HasProperty("_AmbGround")) matWall.SetColor("_AmbGround", new Color(0.26f, 0.22f, 0.17f));
                if (matWall.HasProperty("_AoStrength")) matWall.SetFloat("_AoStrength", 1f);

                // 坑壁双面渲染。
                // 断面是从顶面高度场里「掉」下去形成的，绕序天生不稳定，
                // 单面渲染很容易朝内被剔除，表现为坑壁变成一块背景色的空洞。
                // 双面渲染顺便让玩家从坑内往外看时也能看到剖面。
                if (matWall.HasProperty("_Cull")) matWall.SetFloat("_Cull", 0f);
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

        // 上次生成材质时用的参数，用来判断需不需要重建
        Texture2D _matTexCached;
        Texture2D _matNormalCached;
        Color _matColorCached;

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

        Material _matWall;
        const string WallMatName = "SoilLayer_WallMat";

        /// <summary>
        /// 坑壁 / 裙边用的材质（第三个子网格）。
        ///
        /// 和顶面用完全相同的组合：本层 albedo 贴图 × layerColor。
        /// 三层土各用各的贴图，侧面就是这三种土自己的断面，
        /// 不为侧面单独准备别的纹理。
        /// </summary>
        Material GetWallMaterial()
        {
            // 和顶面 ApplyMaterialParams 一致：_Color 用 layerColor（不再乘 wallDarken）
            Color want = layerColor;
            want.a = 1f;

            if (_matWall != null && _matWall.shader != null &&
                _matWall.shader.name == VertexColorShaderName &&
                _matWall.color == want)
                return _matWall;

            if (_matWall != null)
            {
                if (Application.isPlaying) Destroy(_matWall);
                else DestroyImmediate(_matWall);
            }

            // 坑壁也要吃同一套半球环境光，否则背光面会和顶面割裂开
            var sh = Shader.Find(VertexColorShaderName);
            if (sh == null) sh = Shader.Find("Standard");
            if (sh == null) sh = Shader.Find("Diffuse");

            _matWall = new Material(sh) { name = WallMatName };
            if (_matWall.HasProperty("_Color")) _matWall.SetColor("_Color", want);
            if (_matWall.HasProperty("_MainTex")) _matWall.SetTexture("_MainTex", null);
            if (_matWall.HasProperty("_Glossiness")) _matWall.SetFloat("_Glossiness", 0.08f);
            return _matWall;
        }

        /// <summary>把颜色/贴图写进材质。可以重复调用，幂等。</summary>
        void ApplyMaterialParams(Material mat, Color c)
        {
            if (mat == null) return;

            if (mat.HasProperty("_Color")) mat.SetColor("_Color", c);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);

            float tile = Mathf.Max(0.1f, textureTiling);
            var scale = new Vector2(worldSize / tile, worldSize / tile);

            if (mat.HasProperty("_MainTex"))
            {
                mat.SetTexture("_MainTex", albedoTexture);
                mat.SetTextureScale("_MainTex", scale);
            }
            else
            {
                Debug.LogWarning($"[SoilLayer] {name} 材质没有 _MainTex 属性，贴图无法应用");
            }

            if (mat.HasProperty("_BumpMap") && normalTexture != null)
            {
                mat.SetTexture("_BumpMap", normalTexture);
                mat.SetFloat("_BumpScale", 0.9f);
                mat.SetTextureScale("_BumpMap", scale);
                mat.EnableKeyword("_NORMALMAP");
            }
        }

        Material MakeFallbackMaterial(Color c)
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
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.12f);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.12f);

            // 贴图：底色和 layerColor 相乘，所以颜色仍由 layerColor 控制
            if (albedoTexture != null && mat.HasProperty("_MainTex"))
            {
                mat.SetTexture("_MainTex", albedoTexture);
                mat.SetTextureScale("_MainTex", new Vector2(worldSize / Mathf.Max(0.1f, textureTiling),
                                                            worldSize / Mathf.Max(0.1f, textureTiling)));
            }

            if (normalTexture != null && mat.HasProperty("_BumpMap"))
            {
                mat.SetTexture("_BumpMap", normalTexture);
                mat.SetFloat("_BumpScale", 0.9f);
                mat.EnableKeyword("_NORMALMAP");
                mat.SetTextureScale("_BumpMap", new Vector2(worldSize / Mathf.Max(0.1f, textureTiling),
                                                            worldSize / Mathf.Max(0.1f, textureTiling)));
            }

            return mat;
        }

        // ---------- 顶点与法线 ----------

        // 顶点色只在「浮土 / 刮面状态」变化时才需要重算。
        // 平时挖土只改高度，颜色是不变的。
        bool _colorsDirty = true;

        // 上传到 GPU 的脏标记：颜色 / UV 真的变了才重传，避免每帧全量上传
        bool _colorsDirtyForUpload = true;
        bool _uvsDirtyForUpload = true;

        // 切线只在顶点数变化（拓扑变了）时才需要重算
        bool _tangentDirty = true;

        // 噪声和 UV 只跟格子坐标 (i,j) 有关，永远不变，建一次缓存住。
        // 之前每帧给 6553 个顶点各调一次 PerlinNoise，是 ApplyVertices 的主要开销。
        float[] _noiseCache;
        Vector2[] _uvCache;

        void BuildStaticVertexCache()
        {
            int n = resolution;
            int count = n * n;

            if (_noiseCache == null || _noiseCache.Length != count)
            {
                _noiseCache = new float[count];
                _uvCache = new Vector2[count];
            }

            for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                int k = j * n + i;
                _noiseCache[k] = Mathf.PerlinNoise(i * 0.12f, j * 0.12f);
                _uvCache[k] = new Vector2((float)i / (n - 1), (float)j / (n - 1));
            }

            _colorsDirty = true;
        }

        /// <summary>供外部（浮土 / 刮面标记变化）通知顶点色需要刷新。</summary>
        public void MarkColorsDirty() { _colorsDirty = true; }

        void ApplyVertices()
        {
            int n = resolution;

            if (_noiseCache == null || _noiseCache.Length != n * n)
                BuildStaticVertexCache();

            bool needColor = _colorsDirty;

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

                // UV 不变，直接取缓存
                _uvs[k] = _uvCache[k];

                // 颜色这一段是开销大头（含 AO 计算），状态没变就跳过
                if (!needColor) continue;

                // 顶点色：RGB 层色 + 噪声，A 存顶点 AO
                float noise = _noiseCache[k];
                Color c = Color.Lerp(layerColor, sideWallColor, _scraped[i, j] ? 0.25f : 0f);

                // 浮土：明显比生土浅、偏黄，一眼能看出「这里还需要刷」
                if (_loose[i, j]) c = Color.Lerp(c, protectSoilColor, 0.88f);

                c *= Mathf.Lerp(0.88f, 1.12f, noise);

                float neighborAvg = (hl + hr + hd + hu) * 0.25f;
                float ao = Mathf.Clamp(0.72f + (_h[i, j] - neighborAvg) * 3.2f, 0.55f, 1f);
                c.a = ao;
                _colors[k] = c;
            }

            if (needColor) { _colorsDirty = false; _colorsDirtyForUpload = true; }

            ApplySkirtVertices();

            // 坑壁顶点必须在 CombineVerts 之前准备好，
            // 而且要和 ApplyTriangles 用完全相同的遍历顺序，
            // 否则三角形会索引到别的墙上，坑壁就串了。
            BuildWallVertices();

            CombineVerts();
        }

        /// <summary>
        /// 给每个「坑壁四边形」生成 4 个独立顶点。
        ///
        /// 顶点顺序（与下面的三角形绕序对应）：
        ///   0 = 角00   1 = 角10   2 = 角01   3 = 角11
        /// UV 用真实米数：横轴沿墙走、纵轴沿高度走，
        /// 所以不管是 0.2 米还是 0.7 米深的断面，贴图密度都一样，
        /// 不会再被拉成竖条。
        /// </summary>
        void BuildWallVertices()
        {
            int n = resolution;
            int quadCount = 0;

            // 第一遍：数一下有多少个坑壁四边形，按需扩容
            for (int j = 0; j < n - 1; j++)
            for (int i = 0; i < n - 1; i++)
            {
                if (_cleared[i, j] && _cleared[i + 1, j] &&
                    _cleared[i, j + 1] && _cleared[i + 1, j + 1])
                    continue;

                bool isProtect = _loose != null &&
                    (_loose[i, j] || _loose[i + 1, j] || _loose[i, j + 1] || _loose[i + 1, j + 1]);
                if (isProtect) continue;

                float hmin = Mathf.Min(Mathf.Min(_h[i, j], _h[i + 1, j]),
                                       Mathf.Min(_h[i, j + 1], _h[i + 1, j + 1]));
                float hmax = Mathf.Max(Mathf.Max(_h[i, j], _h[i + 1, j]),
                                       Mathf.Max(_h[i, j + 1], _h[i + 1, j + 1]));
                if ((hmax - hmin) > _cell * WallSlopeThreshold) quadCount++;
            }

            int need = quadCount * 4;

            // 预留余量，按块增长。
            //
            // 挖掘过程中坑壁数量一直在波动（每挖一格，邻近格子的落差可能跨过阈值），
            // 如果「需要多少就分配多少」，几乎每帧都要 new 4 个数组，
            // 连续挖土会产生大量垃圾，触发 GC —— 表现就是周期性卡顿。
            // 这里一次多留 50%，只有当需求真的超过容量时才扩容，
            // 扩容次数从「每帧」降到「挖掉一大片才一次」。
            if (_wallVerts == null || _wallVerts.Length < need)
            {
                int cap = Mathf.Max(64, Mathf.CeilToInt(need * 1.5f));
                _wallVerts = new Vector3[cap];
                _wallNormals = new Vector3[cap];
                _wallColors = new Color[cap];
                _wallUVs = new Vector2[cap];
            }
            _wallVertCount = need;

            if (need == 0) return;

            // 贴图密度：按世界米数铺，1 个贴图单位 = 多少米沿用 textureTiling
            float texScale = Mathf.Max(0.1f, textureTiling);
            float ao = 0.92f;   // 断面本来就该比顶面暗一点，给它一个固定值，不再用高度场 AO

            int w = 0;
            for (int j = 0; j < n - 1; j++)
            for (int i = 0; i < n - 1; i++)
            {
                if (_cleared[i, j] && _cleared[i + 1, j] &&
                    _cleared[i, j + 1] && _cleared[i + 1, j + 1])
                    continue;

                bool isProtect = _loose != null &&
                    (_loose[i, j] || _loose[i + 1, j] || _loose[i, j + 1] || _loose[i + 1, j + 1]);
                if (isProtect) continue;

                float h00 = _h[i, j], h10 = _h[i + 1, j], h01 = _h[i, j + 1], h11 = _h[i + 1, j + 1];
                float hmin = Mathf.Min(Mathf.Min(h00, h10), Mathf.Min(h01, h11));
                float hmax = Mathf.Max(Mathf.Max(h00, h10), Mathf.Max(h01, h11));
                if ((hmax - hmin) <= _cell * WallSlopeThreshold) continue;

                // 四个角的局部坐标（顶点已减 _baseY，世界高度转局部）
                var a00 = new Vector3(i * _cell, h00 - _baseY, j * _cell);
                var a10 = new Vector3((i + 1) * _cell, h10 - _baseY, j * _cell);
                var a01 = new Vector3(i * _cell, h01 - _baseY, (j + 1) * _cell);
                var a11 = new Vector3((i + 1) * _cell, h11 - _baseY, (j + 1) * _cell);

                // 坑壁法线：取「水平朝向坑内」的方向。
                //
                // 旧写法是叉乘得到法线后强制 if (nrm.y < 0) nrm = -nrm，
                // 也就是把法线掰成朝上。这对平缓的坡面没问题，
                // 但坑壁是竖直断面，朝上的法线意味着它完全接不到主光的侧面照明，
                // 在双面渲染下（_Cull=0）背面还会用到翻转前的法线，
                // 结果就是一整片黑 —— 正是「侧面有时候变成黑色」的原因。
                //
                // 断面是从高处落向低处，法线应当指向「低的那一侧」，
                // 也就是土体表面的外法线方向。用梯度直接求：
                //   g = (dh/dx, 0, dh/dz)，外法线 ≈ normalize(g.x, 0, g.z) 取负号朝坑内。
                Vector3 nrm;
                {
                    float gx = ((h10 + h11) - (h00 + h01)) * 0.5f;
                    float gz = ((h01 + h11) - (h00 + h10)) * 0.5f;
                    // 沿 X 的落差比沿 Z 大，说明这是沿 Z 走向的墙，法线主要在 X 上
                    Vector3 grad = new Vector3(gx, 0f, gz);
                    if (grad.sqrMagnitude < 1e-10f) grad = Vector3.forward;

                    // 朝下坡方向：高度下降的方向 = -grad
                    nrm = -grad.normalized;

                    // 保留一点向上的分量，避免竖面法线完全水平导致顶光为 0
                    nrm = (nrm + Vector3.up * 0.35f).normalized;

                    if (nrm.sqrMagnitude < 1e-8f) nrm = Vector3.up;
                }

                _wallVerts[w + 0] = a00;
                _wallVerts[w + 1] = a10;
                _wallVerts[w + 2] = a01;
                _wallVerts[w + 3] = a11;

                // 横向 u 沿用顶面的归一化坐标（同一片贴图区域，颜色对得上）；
                // 纵向 v 按「竖面实际高度 / 格边长」换算成真正的贴图层数。
                //
                // 为什么要这一步
                //   坑壁是一格宽（5cm）、但高 20~70cm 的竖面。
                //   如果 v 也只跨一格，20cm 的高度会被压进 5cm 的贴图跨度里，
                //   贴图被纵向拉成长条 —— 看起来就是一条条竖纹，
                //   和顶面的颗粒感完全不像同一张图。
                //   按真实比例铺，断面上的颗粒大小就和地表一致了。
                float inv = 1f / (n - 1);
                float uA = i * inv;
                float uB = (i + 1) * inv;

                // 竖面在贴图里应该占的行数 = 实际高度 / 格边长
                float spanV = Mathf.Max(1f, (hmax - hmin) / Mathf.Max(1e-4f, _cell));
                float vBase = Mathf.Min(j, j + 1) * inv;
                float vTop = vBase;
                float vBot = vBase + spanV * inv;

                _wallUVs[w + 0] = new Vector2(uA, vTop);
                _wallUVs[w + 1] = new Vector2(uB, vTop);
                _wallUVs[w + 2] = new Vector2(uA, vBot);
                _wallUVs[w + 3] = new Vector2(uB, vBot);

                // 顶点色沿用该格子的层色（保护土已排除在外）
                Color c = layerColor;
                c.a = ao;
                for (int v = 0; v < 4; v++)
                {
                    _wallNormals[w + v] = nrm;
                    _wallColors[w + v] = c;
                }

                w += 4;
            }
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
            int wallCount = _wallVertCount;
            int skirtCount = (_skirtVerts != null) ? _skirtVerts.Length : 0;
            int total = surfaceCount + wallCount + skirtCount;

            // 按 total 精确分配。
            //
            // 之前试过「只增不减」复用缓冲区，但顶点数会随坑壁数量变化，
            // 四个数组只要有一个和 total 不一致，后面 Array.Copy / 下标赋值就会越界。
            // 坑壁数量只在挖穿/回填时变化，重分配的频率很低，
            // 用精确长度换掉一整类越界 bug 是划算的。
            // 缓冲区按「固定容量」分配，而不是按当前 total 精确分配。
            //
            // 为什么要定容量
            //   坑壁数量随挖掘在几百之间波动。按 total 精确分配的话，
            //   每变一次就要 new 4 个大数组，连续挖土会持续产生垃圾触发 GC，
            //   表现为周期性掉帧（实测尖峰可达 36ms）。
            //   容量一次算够（顶面 + 最坏情况坑壁 + 裙边），之后只改前 total 个，
            //   上传时用 SetVertices(..., 0, total) 告诉 GPU 实际长度。
            if (_allVerts == null || _allVerts.Length < total)
            {
                // 容量 = 当前需求再留 50% 余量，避免坑壁数量小幅波动就重新分配
                int cap = Mathf.CeilToInt(total * 1.5f);
                _allVerts = new Vector3[cap];
                _allNormals = new Vector3[cap];
                _allColors = new Color[cap];
                _allUVs = new Vector2[cap];

                // 顶点数变了 = 拓扑变了，切线必须重算
                _tangentDirty = true;
                _colorsDirtyForUpload = true;
                _uvsDirtyForUpload = true;
            }

            Array.Copy(_verts, 0, _allVerts, 0, surfaceCount);
            Array.Copy(_normals, 0, _allNormals, 0, surfaceCount);
            Array.Copy(_colors, 0, _allColors, 0, surfaceCount);
            Array.Copy(_uvs, 0, _allUVs, 0, surfaceCount);

            int wBase = surfaceCount;

            if (wallCount > 0)
            {
                Array.Copy(_wallVerts, 0, _allVerts, wBase, wallCount);
                Array.Copy(_wallNormals, 0, _allNormals, wBase, wallCount);
                Array.Copy(_wallColors, 0, _allColors, wBase, wallCount);
                Array.Copy(_wallUVs, 0, _allUVs, wBase, wallCount);
            }

            if (skirtCount > 0)
            {
                int sBase = wBase + wallCount;

                Array.Copy(_skirtVerts, 0, _allVerts, sBase, skirtCount);
                Array.Copy(_skirtNormals, 0, _allNormals, sBase, skirtCount);
                Array.Copy(_skirtColors, 0, _allColors, sBase, skirtCount);

                // 裙边 UV 用平面投影，避免拉成一条糊
                float t = Mathf.Max(0.01f, uvTiling);
                for (int k = 0; k < skirtCount; k++)
                {
                    Vector3 p = _skirtVerts[k];
                    _allUVs[sBase + k] = new Vector2((p.x + p.z) / t, (p.y + 1f) / t);
                }
            }

            // 缓冲区只增不减，所以必须明确告诉 Unity 实际用了多少个顶点，
            // 否则会把后面没用的空顶点也画进去。
            _mesh.SetVertices(_allVerts, 0, total);
            _mesh.SetNormals(_allNormals, 0, total);

            // 颜色和 UV 只在真的变了才上传。
            // 平时挖土只改高度，颜色 / UV 完全不变；
            // 每帧全量传 6553 个 Color + Vector2 是纯浪费。
            if (_colorsDirtyForUpload)
            {
                _mesh.SetColors(_allColors, 0, total);
                _colorsDirtyForUpload = false;
            }

            if (_colorsDirty || _uvsDirtyForUpload)
            {
                _mesh.SetUVs(0, _allUVs, 0, total);
                _uvsDirtyForUpload = false;
            }

            // 切线重算是整张网格遍历所有三角形，非常贵。
            // 只有顶点数变化（=坑壁数量变了，拓扑变了）时才需要重算；
            // 正常挖土 XZ 布局不变，切线可以一直用旧的。
            if (normalTexture != null && _tangentDirty)
            {
                _mesh.RecalculateTangents();
                _tangentDirty = false;
            }

            _allCount = total;
        }

        // ---------- 三角形 ----------
        void ApplyTriangles()
        {
            int n = resolution;
            _tris.Clear();
            _trisProtect.Clear();
            _trisWall.Clear();

            // 顶点布局：顶面(n*n) → 坑壁(_wallVertCount) → 裙边(_skirtVerts)
            int wallSlot = 0;
            int wallBase = n * n;
            int skirtBase = wallBase + _wallVertCount;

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

                // 落差很大的四边形是挖穿留下的断面（坑壁）。
                // 坑壁有自己的一套顶点（见 BuildWallVertices），
                // 所以这里不能再用 v00 这些顶面索引，要按顺序取坑壁顶点。
                float h00 = _h[i, j], h10 = _h[i + 1, j], h01 = _h[i, j + 1], h11 = _h[i + 1, j + 1];
                float hmin = Mathf.Min(Mathf.Min(h00, h10), Mathf.Min(h01, h11));
                float hmax = Mathf.Max(Mathf.Max(h00, h10), Mathf.Max(h01, h11));
                bool isWall = (hmax - hmin) > _cell * WallSlopeThreshold;

                if (isWall && !isProtect)
                {
                    // BuildWallVertices 按同样的双重循环顺序生成顶点，
                    // 这里按递增索引拼接，两边天然对齐。
                    int wb = wallBase + wallSlot * 4;
                    _trisWall.Add(wb + 0); _trisWall.Add(wb + 1); _trisWall.Add(wb + 3);
                    _trisWall.Add(wb + 0); _trisWall.Add(wb + 3); _trisWall.Add(wb + 2);
                    wallSlot++;
                    continue;
                }

                var dst = isProtect ? _trisProtect : _tris;

                // 绕序保证法线朝 +Y
                dst.Add(v00); dst.Add(v01); dst.Add(v11);
                dst.Add(v00); dst.Add(v11); dst.Add(v10);
            }

            // 裙边（顶点排在坑壁之后）
            int skirtCount = (_skirtVerts != null) ? _skirtVerts.Length : 0;
            if (skirtCount > 0)
            {
                int segs = n - 1;
                int quadCount = segs * 4;

                // 裙边也是垂直面，跟坑壁一起走同一个材质
                for (int q = 0; q < quadCount; q++)
                {
                    int o = skirtBase + q * 4;
                    // 上起(0) 上终(1) 下起(2) 下终(3)
                    _trisWall.Add(o + 0); _trisWall.Add(o + 2); _trisWall.Add(o + 3);
                    _trisWall.Add(o + 0); _trisWall.Add(o + 3); _trisWall.Add(o + 1);
                }
            }

            _mesh.subMeshCount = 3;
            _mesh.SetTriangles(_tris, 0);
            _mesh.SetTriangles(_trisProtect, 1);
            _mesh.SetTriangles(_trisWall, 2);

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
        public float ScoopArea(Vector3 worldCenterXZ, Vector2 size, float yawDegrees, float cutFloorY,
                               float stepLimit = 0f)
        {
            EnsureBuilt();
            if (_h == null || size.x <= 0f || size.y <= 0f) return 0f;

            int n = resolution;

            // 矩形的半对角长度 = 能覆盖到的最远距离。
            // 用它先框出一个粗略的索引范围，再在循环里做精确的旋转判定。
            //
            // 额外加一格：最外圈顶点有 boundaryPad 的放宽（见下面的覆盖判定），
            // 那个放宽超出了一格，如果索引范围只按 radius 算，
            // 最外圈那条边会直接不在循环里，永远削不到 ——
            // 表现就是沿着探方边界永远留一圈挖不掉的土埂。
            float halfW = size.x * 0.5f;
            float halfD = size.y * 0.5f;
            float radius = Mathf.Sqrt(halfW * halfW + halfD * halfD) + _cell;

            int i0 = Mathf.Clamp(Mathf.FloorToInt((worldCenterXZ.x - radius - _origin.x) / _cell), 0, n - 1);
            int i1 = Mathf.Clamp(Mathf.CeilToInt((worldCenterXZ.x + radius - _origin.x) / _cell), 0, n - 1);
            int j0 = Mathf.Clamp(Mathf.FloorToInt((worldCenterXZ.z - radius - _origin.z) / _cell), 0, n - 1);
            int j1 = Mathf.Clamp(Mathf.CeilToInt((worldCenterXZ.z + radius - _origin.z) / _cell), 0, n - 1);

            if (i0 > i1 || j0 > j1) return 0f;

            float floorY = Mathf.Max(cutFloorY, bottomY);

            // 高度场里不能出现非有限值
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
                // 保护土只是一种「颜色不同的土」，铲子和手铲都能铲。
                //
                // 之前它靠标记挡住铲子来「保护」文物，现在改成只做颜色区分：
                // 谁来铲都行，但铲到这一格时仍然上报文物，
                // 让工具弹出「发现文物」的提示 —— 玩家知道下面是器物。
                //
                // 真正不能动的是浮土（Artifact/Overburden 那层），它只归刷子。
                if (_loose != null && _loose[i, j] && !LastScoopBlockedByArtifact)
                {
                    var hit = ArtifactRegistry.FindAt(
                        new Vector3(_origin.x + i * _cell, 0f, _origin.z + j * _cell));
                    if (hit != null)
                    {
                        LastScoopBlockedByArtifact = true;
                        LastScoopArtifact = hit;
                    }
                }

                // 该顶点相对铲面中心的偏移
                float dx = (_origin.x + i * _cell) - worldCenterXZ.x;
                float dz = (_origin.z + j * _cell) - worldCenterXZ.z;

                // 反旋转到铲面局部坐标
                float lx = dx * cos - dz * sin;
                float lz = dx * sin + dz * cos;

                // 半格膨胀。
                //
                // 为什么不能只判「顶点严格落在矩形内」：
                //   高度场是离散顶点，铲面斜着扫过时，
                //   总有一圈格子的顶点刚好在矩形外、但格子的面其实压在铲面下面。
                //   那些顶点永远不被削，就在矩形边界上留下一圈尖刺，
                //   而且 GetMaxHeightInArea 读到的往往正是这些尖刺，
                //   于是 surfaceY 一直卡在尖刺高度，targetFloor 下不去。
                //
                // 最外圈要额外放宽
                //   土层边界上的顶点（i=0/n-1、j=0/n-1）代表的是「它外侧那半个格子」。
                //   铲面中心永远不可能越过土层边界，所以按普通判定它们永远不会被覆盖，
                //   结果就是沿着探方四边永远留一圈挖不掉的土埂。
                //   对这些顶点改用「只向内侧要求」的判定：只要铲面压到了边界附近就算覆盖。
                bool onEdgeI = (i == 0 || i == n - 1);
                bool onEdgeJ = (j == 0 || j == n - 1);

                float padI = _cell * 0.7071f + (onEdgeI ? _cell : 0f);
                float padJ = _cell * 0.7071f + (onEdgeJ ? _cell : 0f);

                if (Mathf.Abs(lx) > halfW + padI ||
                    Mathf.Abs(lz) > halfD + padJ) continue;

                float cellFloor = floorY;
                float artSurface = float.NaN;

                // 保护土这一格挖到器物表面时就不再算保护土（颜色回到普通土）。
                // 否则挖穿了还是深色，看起来像没挖动。
                if (_loose != null && _loose[i, j])
                {
                    var cellPt = new Vector3(_origin.x + i * _cell, 0f, _origin.z + j * _cell);
                    var artHere = ArtifactRegistry.FindAt(cellPt);
                    if (artHere != null)
                    {
                        float sy = artHere.ProtectFloorYAt(cellPt);
                        if (!artHere.OverburdenCleared) sy -= artHere.overburdenThickness;
                        if (!float.IsNaN(sy) && !float.IsInfinity(sy))
                        {
                            artSurface = sy;
                            cellFloor = Mathf.Max(cellFloor, sy);
                        }
                    }
                }

                if (_h[i, j] <= cellFloor) continue;

                // 每格独立限速。
                //
                // 之前是整片统一削到 cutFloorY，而 cutFloorY 由「区域内最高土面」算出。
                // 只要铲面边缘还压着一块没挖的高土，整片就都被压在那个深度上，
                // 中间已经挖到位的格子永远下不去，边缘的高土自己又削不平——
                // 这就是「剩一块尖的地方挖不掉」。
                // 现在让每格只削自己的一层：高的削得多、矮的削得少，
                // 几帧之后整片自然被削平，边界上的高土也能被削掉。
                float cellTarget = cellFloor;
                if (stepLimit > 0f)
                    cellTarget = Mathf.Max(cellFloor, _h[i, j] - stepLimit);

                if (_h[i, j] <= cellTarget) continue;

                float before = _h[i, j];
                _h[i, j] = cellTarget;
                removed += (before - cellTarget) * _cell * _cell;

                if (_scraped[i, j]) { _scraped[i, j] = false; _scrapedCount--; _colorsDirty = true; }

                // 挖到器物表面 -> 保护土挖完了，取消标记
                if (_loose != null && _loose[i, j] &&
                    (float.IsNaN(artSurface) || _h[i, j] <= artSurface + 0.0005f))
                {
                    _loose[i, j] = false;
                    _looseCount--;
                    _colorsDirty = true;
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
        /// 把文物覆盖范围内的土标记成「浮土」。
        /// 由 Artifact 在初始化时调用一次。
        ///
        /// 设计意图
        ///   浮土本质还是土层，只是颜色更浅、需要刷子才能去掉。
        ///   这样「保护」不再靠一个额外的高度限制，而是：
        ///   浮土本身就是土，刷子像铲子一样把它削掉，削到文物表面为止。
        ///   比之前「保护高度 + 进度」的方案简单得多，也不会残留。
        /// </summary>
        /// <summary>
        /// 重新应用所有文物的浮土标记。
        ///
        /// 为什么需要它
        ///   Build() 会 new 出新的 _loose 数组，之前标的浮土全部丢失。
        ///   而 Artifact.OnEnable 和 SoilLayer.Build 的先后顺序不保证，
        ///   让土层在建成后主动问一遍注册表，就不依赖顺序了。
        /// </summary>
        public void ReapplyLooseMarks()
        {
            if (_loose == null) return;

            var all = ArtifactRegistry.All;
            for (int k = 0; k < all.Count; k++)
            {
                var a = all[k];
                if (a == null || !a.isActiveAndEnabled || a.OverburdenCleared) continue;
                a.MarkSoilAsLoosePublic();
            }
        }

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
                _colorsDirty = true;
            }

            if (marked > 0) { _dirtyVerts = true; _dirtyTris = true; Version++; }
            return marked;
        }

        /// <summary>还剩多少浮土格（0 表示清干净了）。</summary>
        /// <summary>某点是否是保护土（用来看颜色/调试）。</summary>
        public bool IsLooseAt(Vector3 worldPoint)
        {
            EnsureBuilt();
            if (_loose == null) return false;
            int n = resolution;
            int i = Mathf.Clamp(Mathf.RoundToInt((worldPoint.x - _origin.x) / _cell), 0, n - 1);
            int j = Mathf.Clamp(Mathf.RoundToInt((worldPoint.z - _origin.z) / _cell), 0, n - 1);
            return _loose[i, j];
        }

        public int LooseCount => _looseCount;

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

            if (cleared > 0) { _dirtyVerts = true; Version++; _colorsDirty = true; }
            return cleared;
        }

        // ---------- 挖掘 ----------

        // ---------- 刮面 ----------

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
        /// 这个土层在 XZ 上是否覆盖该点。
        /// 网格要按层往下投影时，必须先问清某点归哪几层管，
        /// 否则外层（比如隔梁范围）也会被算进来。
        /// </summary>
        public bool CoversWorldXZ(Vector3 worldPoint)
        {
            EnsureBuilt();
            if (_h == null) return false;
            float lx = worldPoint.x - _origin.x;
            float lz = worldPoint.z - _origin.z;
            return lx >= -_cell * 0.5f && lz >= -_cell * 0.5f &&
                   lx <= worldSize + _cell * 0.5f && lz <= worldSize + _cell * 0.5f;
        }

        /// <summary>
        /// 该点所在格子是否已经挖穿（挖到本层底面）。
        /// 网格靠它判断「这一层过去了、该看下一层的高度了」。
        /// </summary>
        public bool IsClearedAt(Vector3 worldPoint)
        {
            EnsureBuilt();
            if (_h == null) return true;
            int n = resolution;
            int i = Mathf.Clamp(Mathf.RoundToInt((worldPoint.x - _origin.x) / _cell), 0, n - 1);
            int j = Mathf.Clamp(Mathf.RoundToInt((worldPoint.z - _origin.z) / _cell), 0, n - 1);
            return _cleared[i, j];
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
            // 和 ScoopArea 一样额外加一格，否则最外圈落在循环外
            float radius = Mathf.Sqrt(halfW * halfW + halfD * halfD) + _cell;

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

                // 必须和 ScoopArea 用完全相同的覆盖判定（含同样的半格膨胀和边界放宽），
                // 否则这里读到的最高点和实际会削的区域对不上：
                // 削得比这里判定的范围大，就会多削；小，就会留下尖刺。
                float padI = _cell * 0.7071f + ((i == 0 || i == n - 1) ? _cell : 0f);
                float padJ = _cell * 0.7071f + ((j == 0 || j == n - 1) ? _cell : 0f);

                if (Mathf.Abs(lx) > halfW + padI ||
                    Mathf.Abs(lz) > halfD + padJ) continue;

                if (_h[i, j] > maxH) maxH = _h[i, j];
            }

            return maxH == float.MinValue ? GetHeightAt(worldCenterXZ) : maxH;
        }

        /// <summary>把本层重置为初始状态（重玩当前关卡用）。</summary>
        [ContextMenu("重置本层")]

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