using System.Collections.Generic;
using UnityEngine;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 贴在土面上的标尺网格。
    ///
    /// 为什么不用直线
    ///   原来每条网格线是一根两点直线，整根都在同一个 Y 上，
    ///   所以挖出坑以后线还悬在空中，看起来像浮着的网格。
    ///
    /// 现在的做法
    ///   每条线按固定间距采样土层高度，变成一串折点，
    ///   土被挖凹下去，折点跟着沉下去，线就贴着表面走，像投影一样。
    ///
    /// 性能
    ///   只在土层版本号变化时才重算（SoilLayer.Version）。
    ///   不挖土时完全不消耗；挖土时几十条线各几十个点，开销很小。
    /// </summary>
    [ExecuteAlways]
    public class SoilGridOverlay : MonoBehaviour
    {
        [Header("数据源")]
        [Tooltip("要贴合的土层。留空会自动在场景里收集全部 SoilLayer")]
        public SoilLayer soilLayer;

        [Tooltip("三层土模式下，网格要跟着所有土层一起下沉。\n" +
                 "勾上后每帧取「该点最上层还没被挖穿的面」作为高度，\n" +
                 "挖穿表土后网格会落到文化层上，再挖穿就落到生土层上。\n" +
                 "关掉则只跟随上面指定的那一层。")]
        public bool followAllLayers = true;

        [Header("网格范围")]
        [Tooltip("网格覆盖的边长（米），一般等于探方净发掘边长")]
        public float digSize = 4f;

        [Tooltip("网格间距（米）")]
        public float gridStep = 0.5f;

        [Header("贴合")]
        [Tooltip("沿线采样间距（米）。越小越贴合曲面，但点更多")]
        public float sampleStep = 0.05f;

        [Tooltip("在土面之上抬起的距离（米），避免和土面闪烁")]
        public float heightOffset = 0.004f;

        [Header("外观")]
        public Color color = new Color(0.95f, 0.95f, 0.9f, 0.55f);

        [Tooltip("线宽（米）")]
        public float lineWidth = 0.008f;

        // ---------- 运行时 ----------
        const string LineRootName = "GridLine";

        readonly List<LineRenderer> _lines = new List<LineRenderer>();
        readonly List<Vector2> _ends = new List<Vector2>();   // 每条线两端的局部 XZ
        readonly List<bool> _alongX = new List<bool>();       // 这条线是不是沿 X 走

        // 三层土模式下要一起跟踪的所有土层（按 topY 从高到低排好）
        readonly List<SoilLayer> _layers = new List<SoilLayer>();

        // 用来判断「所有土层都没变」——原来只比一个层的版本号，
        // 挖文化层的时候表土层版本号不变，网格就完全不刷新。
        int _lastVersionSum = int.MinValue;
        bool _built;

        void Awake() { EnsureBuilt(); }

        void OnEnable()
        {
            _lastVersionSum = int.MinValue;
            EnsureBuilt();
        }

        void LateUpdate()
        {
            if (!_built) EnsureBuilt();
            if (soilLayer == null && _layers.Count == 0) return;

            // 任何一个土层变了都要重算
            int sum = VersionSum();
            if (sum == _lastVersionSum) return;
            _lastVersionSum = sum;
            RefreshPoints();
        }

        int VersionSum()
        {
            int s = 0;
            for (int i = 0; i < _layers.Count; i++)
                if (_layers[i] != null) s += _layers[i].Version;
            if (soilLayer != null && !_layers.Contains(soilLayer)) s += soilLayer.Version;
            return s;
        }

        /// <summary>
        /// 收集要跟随的土层。followAllLayers 打开时必须全部收集，
        /// 否则挖穿表土后网格会停在 -0.2 不动（那正是之前的 bug）。
        /// </summary>
        void CollectLayers()
        {
            _layers.Clear();

            if (!followAllLayers)
            {
                if (soilLayer != null) _layers.Add(soilLayer);
                return;
            }

            var all = Object.FindObjectsOfType<SoilLayer>();
            for (int i = 0; i < all.Length; i++)
                if (all[i] != null && all[i].isActiveAndEnabled) _layers.Add(all[i]);

            // 按顶面高度从高到低排，查高度时先碰到最上层
            _layers.Sort((a, b) => b.TopWorldY.CompareTo(a.TopWorldY));

            if (soilLayer == null && _layers.Count > 0) soilLayer = _layers[0];
        }

        /// <summary>
        /// 取该点「人眼能看到的最上面那层土」的高度。
        ///
        /// 规则：从上往下找第一个还没被挖穿的层，返回它的面高。
        ///   表土没挖穿   → 返回表土面（0）
        ///   表土挖穿了   → 落到文化层（-0.2 往下已经挖到的位置）
        ///   文化层也穿了 → 落到生土层（-0.8）
        /// 这就是「布线跟着往下投影」要的效果。
        /// </summary>
        float SurfaceHeightAt(Vector3 world)
        {
            if (!followAllLayers || _layers.Count == 0)
                return soilLayer != null ? soilLayer.GetHeightAt(world) : transform.position.y;

            // _layers 已按 topY 降序排好
            for (int i = 0; i < _layers.Count; i++)
            {
                var L = _layers[i];
                if (!L.CoversWorldXZ(world)) continue;

                // 这一格要是还没挖穿，它就是这个点的可见表面
                if (!L.IsClearedAt(world)) return L.GetHeightAt(world);

                // 挖穿了就继续往下一层找
            }

            // 全挖穿了，用最深那层的底
            return _layers[_layers.Count - 1].BottomWorldY;
        }

        // ---------- 构建 ----------
        void EnsureBuilt()
        {
            // 收集要跟随的土层（三层土模式会把所有层都收进来）
            if (_layers.Count == 0) CollectLayers();
            if (soilLayer == null) soilLayer = FindSoil();
            if (_built) return;

            // 优先「接管」场景里已有的线，而不是重建。
            //
            // 为什么不能直接重建：
            //   本组件带 ExecuteAlways，编辑模式下已经把线生成好并存进场景。
            //   运行时再 Build 一次，play 模式下 Destroy 是延迟到帧末的，
            //   于是同一帧里新旧两套线并存（点数是两倍），
            //   稍后旧线被销毁，外部还握着旧 LineRenderer 就会报
            //   MissingReferenceException。
            if (TryAdopt())
            {
                _built = true;
                _lastVersionSum = int.MinValue;
                return;
            }

            Build();
        }

        /// <summary>把场景里已有的 GridLine 子物体接管过来，读出两端坐标即可。</summary>
        bool TryAdopt()
        {
            var found = new List<LineRenderer>();
            for (int i = 0; i < transform.childCount; i++)
            {
                var c = transform.GetChild(i);
                if (!c.name.StartsWith(LineRootName)) continue;
                var lr = c.GetComponent<LineRenderer>();
                if (lr != null && lr.positionCount >= 2) found.Add(lr);
            }
            if (found.Count == 0) return false;

            _lines.Clear();
            _ends.Clear();
            _alongX.Clear();

            for (int i = 0; i < found.Count; i++)
            {
                var lr = found[i];
                // 端点转回本地，还原这条线的定义
                Vector3 l0 = transform.InverseTransformPoint(lr.GetPosition(0));
                Vector3 l1 = transform.InverseTransformPoint(lr.GetPosition(lr.positionCount - 1));

                _lines.Add(lr);
                _ends.Add(new Vector2(l0.x, l0.z));
                _ends.Add(new Vector2(l1.x, l1.z));
                _alongX.Add(Mathf.Abs(l1.x - l0.x) > Mathf.Abs(l1.z - l0.z));
            }
            return true;
        }

        SoilLayer FindSoil()
        {
            var s = GetComponentInParent<SoilLayer>();
            if (s != null) return s;

            var all = Object.FindObjectsOfType<SoilLayer>();
            if (all != null && all.Length > 0) return all[0];
            return null;
        }

        [ContextMenu("重建网格")]
        public void Build()
        {
            // 清掉旧的线
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var c = transform.GetChild(i);
                if (c.name.StartsWith(LineRootName)) SafeDestroy(c.gameObject);
            }

            _lines.Clear();
            _ends.Clear();
            _alongX.Clear();

            if (soilLayer == null) soilLayer = FindSoil();
            if (soilLayer == null)
            {
                Debug.LogWarning("[SoilGridOverlay] 没找到 SoilLayer，网格退化为平面");
            }

            var shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            if (shader == null) shader = Shader.Find("Standard");

            var mat = new Material(shader) { color = color };

            float step = Mathf.Max(0.01f, gridStep);
            float size = Mathf.Max(step, digSize);

            // 沿 X 走的线（固定 z）
            for (float z = 0f; z <= size + 0.001f; z += step)
                CreateLine(new Vector2(0f, z), new Vector2(size, z), alongX: true, mat);

            // 沿 Z 走的线（固定 x）
            for (float x = 0f; x <= size + 0.001f; x += step)
                CreateLine(new Vector2(x, 0f), new Vector2(x, size), alongX: false, mat);

            _built = true;
            _lastVersionSum = int.MinValue;
            RefreshPoints();
        }

        void CreateLine(Vector2 a, Vector2 b, bool alongX, Material mat)
        {
            var go = new GameObject(LineRootName);
            go.transform.SetParent(transform, false);

            var lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = mat;
            lr.useWorldSpace = true;
            lr.startWidth = lineWidth;
            lr.endWidth = lineWidth;
            lr.numCapVertices = 0;
            lr.numCornerVertices = 0;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.alignment = LineAlignment.View;
            lr.textureMode = LineTextureMode.Stretch;

            _lines.Add(lr);
            _ends.Add(a);
            _ends.Add(b);
            _alongX.Add(alongX);
        }

        // ---------- 采样 ----------
        void RefreshPoints()
        {
            if (_lines.Count == 0) return;

            float step = Mathf.Max(0.01f, sampleStep);
            float size = Mathf.Max(step, digSize);
            int perLine = Mathf.Max(2, Mathf.CeilToInt(size / step) + 1);

            for (int i = 0; i < _lines.Count; i++)
            {
                var lr = _lines[i];
                if (lr == null) continue;

                Vector2 a = _ends[i * 2];
                Vector2 b = _ends[i * 2 + 1];
                bool alongX = _alongX[i];

                int n = lr.positionCount;
                if (n != perLine) { lr.positionCount = perLine; n = perLine; }

                for (int k = 0; k < n; k++)
                {
                    float t = (n == 1) ? 0f : (float)k / (n - 1);
                    float lx = Mathf.Lerp(a.x, b.x, t);
                    float lz = Mathf.Lerp(a.y, b.y, t);

                    Vector3 world = transform.TransformPoint(new Vector3(lx, 0f, lz));
                    world.y = SurfaceHeightAt(world) + heightOffset;

                    lr.SetPosition(k, world);
                }
            }

            // alongX 目前只用于将来区分，保留以免列表错位
            if (_alongX.Count != _lines.Count) _alongX.Clear();
        }

        void SafeDestroy(GameObject go)
        {
            if (go == null) return;
            if (Application.isPlaying) Destroy(go);
            else DestroyImmediate(go);
        }
    }
}

