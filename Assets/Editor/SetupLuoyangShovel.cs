using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using SanXingDui.Dig;

namespace SanXingDui.EditorTools
{
    /// <summary>
    /// 创建 / 修复洛阳铲。
    ///
    /// 洛阳铲 = 一把只铲「保护土」的铲子：
    ///   组件和铲子完全相同（ShovelBlade），只是 targetSoil 设成 Loose。
    ///   模型是一根杆加一个细长圆筒头，位置和铲头一致，手感也就一致。
    ///
    /// 菜单：工具/考古/创建洛阳铲（可重复执行，已存在就修一遍）
    /// 首次编译后会自动跑一次，之后不会重复。
    /// </summary>
    public static class SetupLuoyangShovel
    {
        const string ControllerPath = "XR Origin (XR Rig)/Camera Offset/Right Controller";

        [InitializeOnLoadMethod]
        static void AutoRunOnce()
        {
            EditorApplication.delayCall += () =>
            {
                if (Application.isPlaying) return;
                var right = GameObject.Find(ControllerPath);
                if (right == null) return;
                if (right.transform.Find("LuoyangVisual") != null) return;   // 已存在，不再自动建
                Build(right.transform);
            };
        }

        [MenuItem("工具/考古/创建洛阳铲")]
        public static void BuildFromMenu()
        {
            var right = GameObject.Find(ControllerPath);
            if (right == null) { Debug.LogWarning("[洛阳铲] 没找到 Right Controller"); return; }
            Build(right.transform);
        }

        static Material _mat;

        static void Build(Transform right)
        {
            var scene = SceneManager.GetActiveScene();

            // ---- 容器 ----
            var root = right.Find("LuoyangVisual");
            if (root == null)
            {
                var go = new GameObject("LuoyangVisual");
                go.transform.SetParent(right, false);
                root = go.transform;
            }
            root.localPosition = Vector3.zero;
            root.localRotation = Quaternion.identity;
            root.localScale = Vector3.one;

            // ---- 铲头：细长圆筒，位置和铲头一致 ----
            Vector3 headLocal = new Vector3(0f, -1.31f, 0.323f);
            var head = EnsureCylinder(root, "LYHead", new Vector3(0.16f, 0.22f, 0.16f), headLocal);

            // ---- 杆：从手柄连到铲头 ----
            var shaft = EnsureCylinder(root, "LYShaft",
                new Vector3(0.028f, headLocal.magnitude * 0.5f, 0.028f), headLocal * 0.5f);
            shaft.localRotation = Quaternion.FromToRotation(Vector3.up, headLocal.normalized);

            // ---- 组件：和铲子同一套，只是认保护土 ----
            var blade = root.GetComponent<ShovelBlade>();
            if (blade == null) blade = root.gameObject.AddComponent<ShovelBlade>();

            blade.bladeAnchor = head;
            blade.targetSoil = ShovelBlade.TargetSoil.Loose;
            blade.maxAngle = 15f;
            blade.frontThreshold = 0f;
            blade.minMove = 0.002f;
            blade.contactTolerance = 0.08f;
            blade.minShaveDepth = 0.01f;
            blade.maxDepthPerFrame = 0.05f;
            blade.soilLayerMask = ~0;
            blade.blockOutsideTrench = true;
            blade.drawDebug = false;

            // ---- 接进 ToolSwitcher ----
            var sw = right.GetComponent<ToolSwitcher>();
            if (sw != null)
            {
                sw.luoyang = blade;
                sw.luoyangVisuals = new Transform[] { shaft, head };
                if (sw.shovel == null) sw.shovel = right.GetComponent<ShovelBlade>();
                if (sw.brush == null) sw.brush = right.GetComponent<BrushTool>();
            }

            // 初始只显示铲子
            root.gameObject.SetActive(false);

            Physics.SyncTransforms();

            Debug.Log($"[洛阳铲] 已创建 铲头={headLocal} 覆盖={blade.EffectiveFootprintSize} " +
                      $"下沿={blade.BladeBottomY:F3} 目标土={blade.targetSoil}");

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, scene.path);
        }

        static Transform EnsureCylinder(Transform parent, string name, Vector3 scale, Vector3 localPos)
        {
            var t = parent.Find(name);
            if (t == null)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                go.name = name;
                go.transform.SetParent(parent, false);

                // 去掉碰撞体：工具模型不该挡住射线
                var col = go.GetComponent<Collider>();
                if (col != null) Object.DestroyImmediate(col);

                if (_mat == null)
                {
                    var sh = Shader.Find("Standard");
                    if (sh == null) sh = Shader.Find("Diffuse");
                    if (sh != null) _mat = new Material(sh) { color = new Color(0.28f, 0.30f, 0.34f) };
                }
                if (_mat != null) go.GetComponent<Renderer>().sharedMaterial = _mat;

                t = go.transform;
            }

            t.localPosition = localPos;
            t.localRotation = Quaternion.identity;
            t.localScale = scale;
            return t;
        }
    }
}
