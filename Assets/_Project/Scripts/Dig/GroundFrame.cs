using UnityEngine;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 带方形开口的地面。
    ///
    /// 为什么不用 Unity 自带的 Plane：
    ///   探方要「凹进地面」——地面必须在探方位置留一个 5×5 的洞，
    ///   否则实心 Plane 会把坑口盖住，玩家看不到也走不进去。
    ///
    /// 生成方式：用四块矩形拼成一个「回」字（南/北/西/东四条边），
    /// 中间是开口。开口尺寸由 TrenchGenerator 的探方尺寸决定。
    /// </summary>
    [ExecuteAlways]
    public class GroundFrame : MonoBehaviour
    {
        [Header("开口（对齐探方footprint，世界 XZ）")]
        [Tooltip("开口左下角的世界 XZ")]
        public Vector2 holeMin = new Vector2(0f, 0f);

        [Tooltip("开口尺寸（米），应等于探方总尺寸 5×5")]
        public Vector2 holeSize = new Vector2(5f, 5f);

        [Header("地面尺寸")]
        [Tooltip("地面半径（米）。40 表示 80×80 的地面")]
        public float groundRadius = 40f;

        [Tooltip("UV 平铺：1 个贴图单位 = 多少米")]
        public float uvTiling = 4f;

        [Header("外观")]
        public Material groundMaterial;
        public Color groundColor = new Color(0.36f, 0.32f, 0.25f);

        Mesh _mesh;
        MeshFilter _mf;
        MeshRenderer _mr;
        MeshCollider _mc;

        void Awake()
        {
            if (Application.isPlaying || isActiveAndEnabled) Build();
        }

#if UNITY_EDITOR
        void OnEnable()
        {
            if (Application.isPlaying) return;
            UnityEditor.EditorApplication.delayCall += () =>
            {
                if (this != null && !Application.isPlaying) Build();
            };
        }
#endif

        [ContextMenu("重建地面")]
        public void Build()
        {
            if (_mf == null) _mf = GetComponent<MeshFilter>();
            if (_mr == null) _mr = GetComponent<MeshRenderer>();
            if (_mc == null) _mc = GetComponent<MeshCollider>();

            if (_mf == null) _mf = gameObject.AddComponent<MeshFilter>();
            if (_mr == null) _mr = gameObject.AddComponent<MeshRenderer>();

            float cx = holeMin.x + holeSize.x * 0.5f;
            float cz = holeMin.y + holeSize.y * 0.5f;

            float x0 = cx - groundRadius, x1 = cx + groundRadius;
            float z0 = cz - groundRadius, z1 = cz + groundRadius;

            float hx0 = holeMin.x, hx1 = holeMin.x + holeSize.x;
            float hz0 = holeMin.y, hz1 = holeMin.y + holeSize.y;

            var verts = new System.Collections.Generic.List<Vector3>();
            var uvs = new System.Collections.Generic.List<Vector2>();
            var tris = new System.Collections.Generic.List<int>();

            // 四块矩形：南、北、西、东（按世界 XZ）
            AddQuad(verts, uvs, tris, x0, z0, x1, hz0);   // 南
            AddQuad(verts, uvs, tris, x0, hz1, x1, z1);   // 北
            AddQuad(verts, uvs, tris, x0, hz0, hx0, hz1); // 西
            AddQuad(verts, uvs, tris, hx1, hz0, x1, hz1); // 东

            if (_mesh != null)
            {
                if (Application.isPlaying) Destroy(_mesh); else DestroyImmediate(_mesh);
            }

            _mesh = new Mesh { name = "GroundFrame" };
            _mesh.SetVertices(verts);
            _mesh.SetUVs(0, uvs);
            _mesh.SetTriangles(tris, 0);
            _mesh.RecalculateNormals();
            _mesh.RecalculateBounds();

            _mf.sharedMesh = _mesh;

            if (groundMaterial != null)
            {
                _mr.sharedMaterial = groundMaterial;
            }
            else if (_mr.sharedMaterial == null)
            {
                _mr.sharedMaterial = MakeMat(groundColor);
            }

            // 碰撞体：让玩家能站在地上
            if (_mc == null) _mc = gameObject.AddComponent<MeshCollider>();
            _mc.sharedMesh = null;
            _mc.sharedMesh = _mesh;
            _mc.convex = false;

            _mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            _mr.receiveShadows = true;
        }

        void AddQuad(System.Collections.Generic.List<Vector3> verts,
                     System.Collections.Generic.List<Vector2> uvs,
                     System.Collections.Generic.List<int> tris,
                     float xMin, float zMin, float xMax, float zMax)
        {
            if (xMax - xMin <= 0.0001f || zMax - zMin <= 0.0001f) return;

            int b = verts.Count;
            float t = Mathf.Max(0.01f, uvTiling);

            // 逆时针（俯视），法线朝 +Y
            verts.Add(new Vector3(xMin, 0f, zMin));
            verts.Add(new Vector3(xMin, 0f, zMax));
            verts.Add(new Vector3(xMax, 0f, zMax));
            verts.Add(new Vector3(xMax, 0f, zMin));

            uvs.Add(new Vector2(xMin / t, zMin / t));
            uvs.Add(new Vector2(xMin / t, zMax / t));
            uvs.Add(new Vector2(xMax / t, zMax / t));
            uvs.Add(new Vector2(xMax / t, zMin / t));

            tris.Add(b + 0); tris.Add(b + 1); tris.Add(b + 2);
            tris.Add(b + 0); tris.Add(b + 2); tris.Add(b + 3);
        }

        static Material MakeMat(Color c)
        {
            Shader shader = null;
            var srp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;

            if (srp == null) shader = Shader.Find("Standard");
            else
            {
                string tn = srp.GetType().FullName;
                if (tn.Contains("Universal")) shader = Shader.Find("Universal Render Pipeline/Lit");
                else if (tn.Contains("HDRenderPipeline") || tn.Contains("HighDefinition"))
                    shader = Shader.Find("HDRP/Lit");
            }
            if (shader == null) shader = Shader.Find("Standard");

            var m = new Material(shader);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            return m;
        }
    }
}
