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
        public bool generateRidges = true;
        public bool generateKeyColumn = true;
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
            if (Application.isPlaying) Generate();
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
                float cy = (topY + trenchBottomY) * 0.5f;

                ridgeNorth = CreateBox("RidgeNorth",
                    new Vector3(TrenchSize * 0.5f, cy, digSize + ridgeWidth * 0.5f),
                    new Vector3(TrenchSize, h, ridgeWidth),
                    ridgeMaterial,
                    withCollider: true);

                ridgeEast = CreateBox("RidgeEast",
                    new Vector3(digSize + ridgeWidth * 0.5f, cy, digSize * 0.5f),
                    new Vector3(ridgeWidth, h, digSize),
                    ridgeMaterial,
                    withCollider: true);
            }

            // 4) 关键柱：东北角，与隔梁同高
            if (generateKeyColumn && generateRidges)
            {
                float h = Mathf.Max(0.01f, topY - trenchBottomY);
                float cy = (topY + trenchBottomY) * 0.5f;

                keyColumn = CreateBox("KeyColumn",
                    new Vector3(digSize + ridgeWidth * 0.5f, cy, digSize + ridgeWidth * 0.5f),
                    new Vector3(ridgeWidth, h, ridgeWidth),
                    MakeMat(new Color(0.32f, 0.26f, 0.18f)),
                    withCollider: true);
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
            digArea = ridgeNorth = ridgeEast = keyColumn = subsoilBase = null;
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

        void CreateGridLines(float yLocal)
        {
            var root = new GameObject("GridLines");
            root.transform.SetParent(transform, false);
            _generated.Add(root);

            var shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            var mat = new Material(shader) { color = gridColor };

            for (float z = 0f; z <= digSize + 0.001f; z += gridStep)
                AddLine(root.transform, new Vector3(0f, yLocal, z),
                        new Vector3(digSize, yLocal, z), mat);

            for (float x = 0f; x <= digSize + 0.001f; x += gridStep)
                AddLine(root.transform, new Vector3(x, yLocal, 0f),
                        new Vector3(x, yLocal, digSize), mat);
        }

        void AddLine(Transform parent, Vector3 a, Vector3 b, Material mat)
        {
            var go = new GameObject("GridLine");
            go.transform.SetParent(parent, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.material = mat;
            lr.useWorldSpace = false;
            lr.positionCount = 2;
            lr.SetPosition(0, a);
            lr.SetPosition(1, b);
            lr.startWidth = 0.008f;
            lr.endWidth = 0.008f;
            lr.numCapVertices = 0;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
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
