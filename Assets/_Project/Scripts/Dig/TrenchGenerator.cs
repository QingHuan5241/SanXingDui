// rev-01bbf6
using System.Collections.Generic;
using UnityEngine;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 探方生成器（凹进地面的版本）。
    ///
    /// 空间模型
    ///   地面            y = 0        ← 探方最高处与地面齐平
    ///   可挖层 0.3m     y = 0 ~ -0.3
    ///   生土底座        y = -0.3 ~ -1.5
    ///   隔梁顶面        y = 0        从地面向下延伸 1.5m，形成坑壁
    ///
    /// 为什么是「凹」的
    ///   真实发掘是把地面挖下去，不是把土堆起来。
    ///   隔梁也不是土台，而是「没有挖掉的那部分土」，顶面自然与地面齐平。
    ///
    /// 生成结构
    ///   Trench
    ///   ├─ DigArea          净发掘区占位（默认不生成）
    ///   ├─ SubsoilBase      生土底座 4×4
    ///   ├─ RidgeNorth       北侧隔梁 5×1（顶面 y=0，向下 1.5）
    ///   ├─ RidgeEast        东侧隔梁 1×4
    ///   ├─ KeyColumn        关键柱 1×1
    ///   └─ GridLines        标尺网格
    /// </summary>
    [ExecuteAlways]
    public class TrenchGenerator : MonoBehaviour
    {
        [Header("尺寸（米）")]
        [Tooltip("净发掘区边长，教学探方标准为 4")]
        public float digSize = 4f;

        [Tooltip("隔梁宽度，教学探方标准为 1")]
        public float ridgeWidth = 1f;

        [Header("高度（米，相对本物体原点）")]
        [Tooltip("地面高度（本物体原点即地面所在）。0 表示与地面齐平")]
        public float groundLevel = 0f;

        [Tooltip("可挖层厚度。Demo 阶段 0.3，三层叠满后再调")]
        public float digDepth = 0.3f;

        [Tooltip("探方总深度：从地面向下挖多深（含可挖层与生土）")]
        public float trenchDepth = 1.5f;

        [Header("生成选项")]
        [Tooltip("是否在 Awake 时自动生成探方。\n" +
                 "关掉后场景里不会有隔梁和网格，由布方流程（TrenchLayoutFlow）\n" +
                 "在玩家完成罗盘定位、打桩、拉绳之后手动调用 Generate()。")]
        public bool generateOnAwake = false;

        public bool generateRidges = true;

        [Tooltip("是否生成关键柱（两梁交汇处的 1×1 方块）。\n" +
                 "关掉后只有两条长方形隔梁，拐角处留一个 1×1 的空缺。\n" +
                 "默认关闭：那个方块会在两条梁的交汇处形成一个多余的方形面。")]
        public bool generateKeyColumn = false;

        public bool generateGridLines = true;

        [Tooltip("是否生成 DigArea 占位块。挂了 SoilLayer 之后建议关掉")]
        public bool generateDigAreaPlaceholder = false;

        [Header("生土底座")]
        public bool generateSubsoilBase = true;

        [Tooltip("生土颜色，比文化层更浅更黄")]
        public Color subsoilColor = new Color(0.70f, 0.60f, 0.45f);

        [Header("材质（留空则用默认纯色）")]
        public Material digAreaMaterial;
        public Material ridgeMaterial;

        [Header("标尺网格")]
        public float gridStep = 0.5f;
        public Color gridColor = new Color(0.95f, 0.95f, 0.9f, 0.55f);

        [HideInInspector] public Transform digArea;
        [HideInInspector] public Transform ridgeNorth;
        [HideInInspector] public Transform ridgeEast;
        [HideInInspector] public Transform keyColumn;
        [HideInInspector] public Transform subsoilBase;

        readonly List<GameObject> _generated = new List<GameObject>();

        float _snapDigSize, _snapRidgeWidth, _snapGround, _snapDigDepth, _snapTrenchDepth, _snapGridStep;
        bool _snapRidges, _snapKeyCol, _snapGridLines, _snapPlaceholder, _snapSubsoil;

        public float TrenchSize => digSize + ridgeWidth;

        /// <summary>探方顶面（= 地面）的世界高度。</summary>
        public float SurfaceWorldY => transform.position.y + groundLevel;

        /// <summary>可挖层底面的世界高度。</summary>
        public float DigLayerBottomWorldY => SurfaceWorldY - digDepth;

        /// <summary>探方最深处的世界高度。</summary>
        public float TrenchBottomWorldY => SurfaceWorldY - trenchDepth;

        /// <summary>净发掘区在 XZ 平面的世界矩形。</summary>
        public Rect DigAreaRect
        {
            get
            {
                Vector3 o = transform.position;
                return new Rect(o.x, o.z, digSize, digSize);
            }
        }

        void Awake()
        {
            // 布方流程需要空地开场，此时不能自动生成。
            // 由 TrenchLayoutFlow 在玩家布好方之后调用 Generate()。
            if (Application.isPlaying && generateOnAwake) Generate();
        }

#if UNITY_EDITOR
        void OnEnable()
        {
            if (Application.isPlaying) return;
            UnityEditor.EditorApplication.delayCall += () =>
            {
                if (this == null || Application.isPlaying) return;
                GenerateIfNeeded();
            };
        }

        void OnValidate()
        {
            if (Application.isPlaying || !isActiveAndEnabled) return;
            UnityEditor.EditorApplication.delayCall += () =>
            {
                if (this != null && !Application.isPlaying) GenerateIfNeeded();
            };
        }
#endif

        public void GenerateIfNeeded()
        {
            // 布方流程下（generateOnAwake = false）不在编辑器里自动补建：
            // 否则改一个参数探方就从空地里冒出来，和「开场是空地」冲突。
            // 需要看效果时用右键菜单「重建探方」手动生成。
            if (!generateOnAwake && transform.childCount == 0) return;

            bool changed = !Mathf.Approximately(_snapDigSize, digSize)
                        || !Mathf.Approximately(_snapRidgeWidth, ridgeWidth)
                        || !Mathf.Approximately(_snapGround, groundLevel)
                        || !Mathf.Approximately(_snapDigDepth, digDepth)
                        || !Mathf.Approximately(_snapTrenchDepth, trenchDepth)
                        || !Mathf.Approximately(_snapGridStep, gridStep)
                        || _snapRidges != generateRidges
                        || _snapKeyCol != generateKeyColumn
                        || _snapGridLines != generateGridLines
                        || _snapPlaceholder != generateDigAreaPlaceholder
                        || _snapSubsoil != generateSubsoilBase;

            if (!changed && transform.childCount > 0) return;

            Generate();
        }

        [ContextMenu("重建探方")]
        public void Generate()
        {
            Clear();

            TrenchSpace.Configure(transform.position, digSize, ridgeWidth);

            if (digAreaMaterial == null) digAreaMaterial = MakeMat(new Color(0.42f, 0.34f, 0.24f));
            if (ridgeMaterial == null) ridgeMaterial = MakeMat(new Color(0.35f, 0.28f, 0.20f));

            // 各层在世界坐标里的上下界
            float topY = groundLevel;                       // 0
            float digBottomY = groundLevel - digDepth;      // -0.3
            float trenchBottomY = groundLevel - trenchDepth;// -1.5

            // 1) 净发掘区占位块（挂了 SoilLayer 就关掉）
            if (generateDigAreaPlaceholder)
            {
                float h = Mathf.Max(0.01f, digDepth);
                digArea = CreateBox("DigArea",
                    new Vector3(digSize * 0.5f, digBottomY + h * 0.5f, digSize * 0.5f),
                    new Vector3(digSize, h, digSize),
                    digAreaMaterial,
                    withCollider: false);
            }

            // 2) 生土底座：从可挖层底一直填到探方底，保证坑底不悬空
            if (generateSubsoilBase)
            {
                float h = Mathf.Max(0.01f, digBottomY - trenchBottomY);
                subsoilBase = CreateBox("SubsoilBase",
                    new Vector3(digSize * 0.5f, (digBottomY + trenchBottomY) * 0.5f, digSize * 0.5f),
                    new Vector3(digSize, h, digSize),
                    MakeMat(subsoilColor),
                    withCollider: true);
            }

            // 3) 隔梁：顶面与地面齐平，向下延伸到探方底——它就是坑壁
            if (generateRidges)
            {
                float h = Mathf.Max(0.01f, topY - trenchBottomY);

                ridgeNorth = CreateLayeredRidge("RidgeNorth",
                    new Vector3(TrenchSize * 0.5f, 0f, digSize + ridgeWidth * 0.5f),
                    new Vector3(TrenchSize, h, ridgeWidth),
                    topY, trenchBottomY);

                ridgeEast = CreateLayeredRidge("RidgeEast",
                    new Vector3(digSize + ridgeWidth * 0.5f, 0f, digSize * 0.5f),
                    new Vector3(ridgeWidth, h, digSize),
                    topY, trenchBottomY);
            }

            // 4) 关键柱：东北角，与隔梁同高（同样按地层分段）
            if (generateKeyColumn && generateRidges)
            {
                float h = Mathf.Max(0.01f, topY - trenchBottomY);

                keyColumn = CreateLayeredRidge("KeyColumn",
                    new Vector3(digSize + ridgeWidth * 0.5f, 0f, digSize + ridgeWidth * 0.5f),
                    new Vector3(ridgeWidth, h, ridgeWidth),
                    topY, trenchBottomY);
            }

            // 5) 标尺网格：铺在土面高度（y=0），不是隔梁顶部
            if (generateGridLines) CreateGridLines(topY + 0.002f);

            Snapshot();

            Debug.Log($"[TrenchGenerator] 生成完成：探方 {TrenchSize}×{TrenchSize}m，" +
                      $"净发掘 {digSize}×{digSize}m，顶面 y={SurfaceWorldY:F2}，坑底 y={TrenchBottomWorldY:F2}");
        }

        void Snapshot()
        {
            _snapDigSize = digSize;
            _snapRidgeWidth = ridgeWidth;
            _snapGround = groundLevel;
            _snapDigDepth = digDepth;
            _snapTrenchDepth = trenchDepth;
            _snapGridStep = gridStep;
            _snapRidges = generateRidges;
            _snapKeyCol = generateKeyColumn;
            _snapGridLines = generateGridLines;
            _snapPlaceholder = generateDigAreaPlaceholder;
            _snapSubsoil = generateSubsoilBase;
        }

        [ContextMenu("清空探方")]
        public void Clear()
        {
            // 不能只清 _generated：脚本域重载后该列表会清空，
            // 而场景里的旧子物体还在，于是每次生成都会叠加一份。
            var doomed = new List<GameObject>();

            foreach (var go in _generated)
                if (go != null) doomed.Add(go);

            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var child = transform.GetChild(i);
                if (child == null) continue;
                if (IsGeneratorOwned(child.name) && !doomed.Contains(child.gameObject))
                    doomed.Add(child.gameObject);
            }

            foreach (var go in doomed)
            {
                if (go == null) continue;
                if (Application.isPlaying) Destroy(go);
                else DestroyImmediate(go);
            }

            _generated.Clear();

            // 分层隔梁每次生成都会 new 材质，不清掉会随重建次数累积泄漏
            if (_ridgeMats != null)
            {
                foreach (var m in _ridgeMats)
                    if (m != null) DestroyImmediateSafe(m);
                _ridgeMats.Clear();
            }

            digArea = ridgeNorth = ridgeEast = keyColumn = subsoilBase = null;
        }

        readonly List<Material> _ridgeMats = new List<Material>();

        /// <summary>
        /// 按地层分段生成立方体（隔梁 / 关键柱）。
        ///
        /// 为什么不能只用一个 Cube + 一张贴图
        ///   隔梁的四个侧面就是学生们要看的「剖面」。
        ///   真实探方的隔梁剖面从上到下是分层的：表土层 → 文化层 → 生土，
        ///   一层一个颜色。一个 Cube 只有一个材质，做不出这个效果。
        ///   所以按三层土的高度区间把柱体切成 3 段，每段套对应土层的贴图，
        ///   拼起来就是一条分层剖面，而且和旁边土层的高度完全对齐。
        ///
        /// 坐标
        ///   centerXZ 给出柱体的中心 XZ，Y 由按地层切分后各自算出，
        ///   所以这里只要 XZ，不用自己算 Y。
        /// </summary>
        Transform CreateLayeredRidge(string name, Vector3 centerXZ, Vector3 size, float top, float bottom)
        {
            var layers = GetSoilLayersSorted();

            // 没有可用土层就退回原来的单块纯色，避免柱子消失
            if (layers == null || layers.Count == 0)
                return CreateBox(name, new Vector3(centerXZ.x, (top + bottom) * 0.5f, centerXZ.z),
                                 size, ridgeMaterial, withCollider: true);

            var root = new GameObject(name);
            root.transform.SetParent(transform, false);
            root.transform.localPosition = centerXZ;
            _generated.Add(root);

            var col = root.AddComponent<BoxCollider>();
            col.size = size;
            col.center = new Vector3(0f, (top + bottom) * 0.5f - transform.position.y, 0f);

            // 从顶到底依次切分
            float cursorTop = top;
            for (int k = 0; k < layers.Count; k++)
            {
                var L = layers[k];
                float segTop = Mathf.Min(cursorTop, L.TopWorldY);
                float segBottom = Mathf.Max(bottom, L.BottomWorldY);

                // 这一层完全在柱子范围之外，跳过
                if (segTop <= segBottom + 0.0001f) continue;

                float sh = segTop - segBottom;
                float sy = (segTop + segBottom) * 0.5f;

                var seg = GameObject.CreatePrimitive(PrimitiveType.Cube);
                seg.name = $"{name}_{L.name}";
                seg.transform.SetParent(root.transform, false);
                seg.transform.localPosition = new Vector3(0f, sy - transform.position.y, 0f);
                seg.transform.localScale = new Vector3(size.x, sh, size.z);

                // 柱子有自己的 BoxCollider，碰撞体只在根节点留一个，
                // 子段上的 Collider 去掉，否则会重复挡铲子。
                var c = seg.GetComponent<Collider>();
                if (c != null) DestroyImmediateSafe(c);

                var rend = seg.GetComponent<Renderer>();
                if (rend != null) rend.sharedMaterial = MakeLayerMat(L, Mathf.Max(size.x, size.z), _ridgeMats);

                // 按真实世界尺寸重算 UV。
                //
                // 为什么要重算
                //   Cube 的默认 UV 每个面都是 0~1，不管这个面多大。
                //   土梁是 5m×0.2m×1m 这种细长的块，
                //   同样一张贴图铺在 5 米长和 0.2 米高的面上，
                //   结果就是长边被拉得极细、短边几乎没变化 —— 纹理严重拉伸。
                //   土层那边是按「整个 worldSize 归一化」算的，
                //   相当于每 textureTiling 米重复一次，土梁必须用同一套尺度才对得上。
                ApplyWorldUV(seg, size, L);

                // 顶点色也要补上。
                //
                // 着色器算的是：贴图 × 顶点色 × _Color。
                //   土层：顶点色 = layerColor，_Color = layerColor  → layerColor 乘两次
                //   Cube：顶点色默认是纯白，_Color = layerColor  → 只乘一次
                // 少乘一次的结果就是土梁明显偏亮、偏淡，看起来像另一种土。
                // 这里把 Cube 的顶点色统一刷成 layerColor，两边就一致了。
                ApplyVertexColor(seg, L);

                cursorTop = segBottom;
                if (cursorTop <= bottom + 0.0001f) break;
            }

            return root.transform;
        }

        /// <summary>
        /// 把土梁的顶点色刷成和土层一致。
        ///
        /// 着色器里颜色是这么算的：
        ///   albedo = 贴图 × 顶点色.rgb × _Color.rgb
        ///   ao     = lerp(0.60, 1.0, 顶点色.a)      然后乘进最终颜色
        ///
        /// 所以顶点色既影响颜色也影响亮度，必须和土层用同一套规则：
        ///   土层 RGB   = layerColor × Lerp(0.88, 1.12, perlinNoise)
        ///   土层 Alpha = Clamp(0.72 + 相邻格高度差 × 3.2, 0.55, 1.0)
        ///
        /// 土梁是规整的长方体，表面高度几乎不变，所以：
        ///   高度差 ≈ 0 → alpha ≈ 0.72（和土层平坦处的 AO 一致）
        ///   RGB 仍按每个顶点自己的世界位置取同样的 perlin 噪声，
        ///   这样梁上的颗粒感和地面就是连续的，不会「梁比地亮一块」。
        /// </summary>
        static void ApplyVertexColor(GameObject seg, SoilLayer layer)
        {
            var mf = seg.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) return;

            var mesh = mf.sharedMesh;
            var verts = mesh.vertices;
            var colors = new Color[verts.Length];

            // 和土层一致的噪声频率：土层是按 5cm 网格、世界坐标取的
            float noiseScale = 12f;

            for (int i = 0; i < colors.Length; i++)
            {
                Vector3 wp = seg.transform.TransformPoint(verts[i]);

                // PerlinNoise 用世界 XZ + 一点 Y，让侧面和顶面的花纹连续
                float n = Mathf.PerlinNoise(wp.x * noiseScale + 13.7f, wp.z * noiseScale + 7.3f);
                n = Mathf.Clamp01(n);

                Color c = layer.layerColor * Mathf.Lerp(0.88f, 1.12f, n);

                // 梁面平整 → 高度差约等于 0 → AO 取基准值 0.72，
                // 与土层没挖过的地方一致
                c.a = 0.72f;

                colors[i] = c;
            }

            mesh.colors = colors;
        }

        /// <summary>
        /// 把 Cube 的默认 UV（每面 0~1）重算成「按世界米数展开」。
        ///
        /// 土层那边是整个世界 4×4 归一化到 0~1，配合 texScale = worldSize/textureTiling，
        /// 效果等于每 textureTiling 米重复一次贴图。
        /// 土梁的每个侧面尺寸都不同（长边 5m、高 0.2m），
        /// 用 Cube 默认 UV 会让长边被极度拉伸。
        /// 这里按每个面的实际尺寸算 UV，让贴图密度和地面一致。
        /// </summary>
        static void ApplyWorldUV(GameObject seg, Vector3 size, SoilLayer layer)
        {
            var mf = seg.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) return;

            // 复制一份网格，避免改动共享的内置 Cube 网格
            var mesh = Object.Instantiate(mf.sharedMesh);
            mf.sharedMesh = mesh;

            var verts = mesh.vertices;
            var uvs = new Vector2[verts.Length];

            // TextureTiling 决定「一张贴图代表多少米」。
            // 材质里已经把 scale 设成 worldSize/textureTiling，
            // 所以这里 UV 只要按 worldSize 归一化即可，乘法和土层保持一致。
            float ws = Mathf.Max(0.1f, layer.worldSize);

            for (int k = 0; k < verts.Length; k++)
            {
                Vector3 v = verts[k];

                // 判断这个顶点属于哪个面：看它离包围盒边界的距离
                float dxMin = v.x + 0.5f, dxMax = 0.5f - v.x;
                float dyMin = v.y + 0.5f, dyMax = 0.5f - v.y;
                float dzMin = v.z + 0.5f, dzMax = 0.5f - v.z;

                float m = Mathf.Min(Mathf.Min(dxMin, dxMax),
                          Mathf.Min(Mathf.Min(dyMin, dyMax),
                                    Mathf.Min(dzMin, dzMax)));

                if (Mathf.Approximately(m, dyMin) || Mathf.Approximately(m, dyMax))
                {
                    // 上下两个面：用 X/Z 的米数（顶面几乎看不到，但保持一致）
                    uvs[k] = new Vector2(v.x * size.x / ws, v.z * size.z / ws);
                }
                else if (Mathf.Approximately(m, dxMin) || Mathf.Approximately(m, dxMax))
                {
                    // 左右两个面：横轴是 Z 方向长度，纵轴是高度
                    uvs[k] = new Vector2(v.z * size.z / ws, v.y * size.y / ws);
                }
                else
                {
                    // 前后两个面：横轴是 X 方向长度，纵轴是高度
                    uvs[k] = new Vector2(v.x * size.x / ws, v.y * size.y / ws);
                }
            }

            mesh.uv = uvs;
            mesh.RecalculateTangents();   // 法线贴图需要正确的切线
        }

        /// <summary>场景里的三层土，按顶面高度从高到低排好。</summary>
        static List<SoilLayer> GetSoilLayersSorted()
        {
            var result = new List<SoilLayer>();
            var all = Object.FindObjectsOfType<SoilLayer>();
            if (all == null || all.Length == 0) return result;

            foreach (var s in all)
                if (s != null) result.Add(s);

            result.Sort((a, b) => b.TopWorldY.CompareTo(a.TopWorldY));
            return result;
        }

        /// <summary>
        /// 用某个土层的贴图和颜色做一个材质，供隔梁分段使用。
        ///
        /// 关于平铺
        ///   Unity 内置 Cube 的六个面共享一组 0~1 的 UV，没法按各面自己的长宽比分别铺。
        ///   所以统一按「这段的最大边长」算平铺次数，
        ///   保证长条形的隔梁（5m × 0.2m）上贴图不会被拉成巨大的横条。
        ///   纵向自然会被压扁——那正好是薄地层在剖面上该有的样子（横条纹）。
        /// </summary>
        static Material MakeLayerMat(SoilLayer layer, float spanMeters,
                                     List<Material> register = null)
        {
            var sh = Shader.Find("SanXingDui/VertexColorLit");
            if (sh == null) return MakeMat(layer.layerColor);

            var mat = new Material(sh) { name = $"RidgeMat_{layer.name}" };
            if (register != null) register.Add(mat);

            // 和土层一致的组合：
            //   _Color = layerColor，贴图 = 本层 albedo
            // 贴图密度由两处共同决定：
            //   1) ApplyWorldUV 把 UV 按「米 / worldSize」展开
            //   2) 材质缩放 = worldSize / textureTiling
            //   两者相乘 => 每 textureTiling 米重复一次贴图，和土层完全一致。
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", layer.layerColor);

            float tile = Mathf.Max(0.1f, layer.textureTiling);
            float ws = Mathf.Max(0.1f, layer.worldSize);
            var scale = new Vector2(ws / tile, ws / tile);

            if (mat.HasProperty("_MainTex"))
            {
                mat.SetTexture("_MainTex", layer.albedoTexture);
                mat.SetTextureScale("_MainTex", scale);
            }
            if (mat.HasProperty("_BumpMap") && layer.normalTexture != null)
            {
                mat.SetTexture("_BumpMap", layer.normalTexture);
                mat.SetFloat("_BumpScale", 0.9f);
                mat.SetTextureScale("_BumpMap", scale);
                mat.EnableKeyword("_NORMALMAP");
            }

            // 环境光与 AO 也和土层保持一致。
            //
            // 之前这里把天地两色都提到接近 1、并把 AO 关掉，
            // 是为了让背光面不发黑；但那样会把贴图本色洗掉，
            // 梁和地面的同一种土呈现成两种颜色。
            // 现在交还给和土层相同的半球光，亮度由着色器保证。
            if (mat.HasProperty("_AmbSky")) mat.SetColor("_AmbSky", new Color(0.46f, 0.47f, 0.52f));
            if (mat.HasProperty("_AmbGround")) mat.SetColor("_AmbGround", new Color(0.26f, 0.22f, 0.17f));
            if (mat.HasProperty("_AoStrength")) mat.SetFloat("_AoStrength", 1f);

            return mat;
        }

        static void DestroyImmediateSafe(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o);
            else DestroyImmediate(o);
        }

        static bool IsGeneratorOwned(string n)
        {
            return n == "DigArea" || n == "RidgeNorth" || n == "RidgeEast"
                || n == "KeyColumn" || n == "SubsoilBase"
                || n == "GridLines" || n.StartsWith("GridLine");
        }

        Transform CreateBox(string name, Vector3 centerLocal, Vector3 size, Material mat, bool withCollider)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(transform, false);
            go.transform.localPosition = centerLocal;
            go.transform.localScale = size;

            var rend = go.GetComponent<Renderer>();
            if (rend != null && mat != null) rend.sharedMaterial = mat;

            var col = go.GetComponent<Collider>();
            if (!withCollider && col != null)
            {
                if (Application.isPlaying) Destroy(col);
                else DestroyImmediate(col);
            }

            _generated.Add(go);
            return go.transform;
        }

        /// <summary>
        /// 标尺网格：不再铺成一张悬空的平面，而是交给 SoilGridOverlay
        /// 按土层高度逐点采样，挖出坑以后网格会跟着凹下去、贴着土面。
        /// </summary>
        void CreateGridLines(float yLocal)
        {
            var root = new GameObject("GridLines");
            root.transform.SetParent(transform, false);
            _generated.Add(root);

            var overlay = root.AddComponent<SoilGridOverlay>();
            overlay.digSize = digSize;
            overlay.gridStep = gridStep;
            overlay.color = gridColor;
            overlay.heightOffset = 0.004f;

            // 采样间距跟着网格间距走：0.5m 一格 -> 每 5cm 一个折点
            overlay.sampleStep = Mathf.Clamp(gridStep * 0.1f, 0.02f, 0.10f);

            // 场景里的土层（SoilLayer_Top 是手动挂的，不在生成范围内）
            var soil = Object.FindObjectOfType<SoilLayer>();
            overlay.soilLayer = soil;

            if (soil == null)
                Debug.LogWarning("[TrenchGenerator] 没找到 SoilLayer，标尺网格将保持平面");

            overlay.Build();
        }

        /// <summary>按实际启用的渲染管线挑 shader，避免 HDRP 包在非 HDRP 工程里导致品红。</summary>
        static Material MakeMat(Color c)
        {
            Shader shader = null;
            var srp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;

            if (srp == null) shader = Shader.Find("Standard");
            else
            {
                string t = srp.GetType().FullName;
                if (t.Contains("Universal")) shader = Shader.Find("Universal Render Pipeline/Lit");
                else if (t.Contains("HDRenderPipeline") || t.Contains("HighDefinition"))
                    shader = Shader.Find("HDRP/Lit");
            }
            if (shader == null) shader = Shader.Find("Standard");
            if (shader == null) shader = Shader.Find("Sprites/Default");

            var mat = new Material(shader);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", c);
            return mat;
        }
    }
}
