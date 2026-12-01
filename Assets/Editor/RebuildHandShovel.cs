using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using SanXingDui.Dig;

namespace SanXingDui.EditorTools
{
    /// <summary>
    /// 重建手铲模型：和铲子同款，尺寸减半。
    ///
    /// 关键点（之前踩过的坑）
    ///   铲子的杆用的是 Cylinder 图元，Unity 的 Cylinder 默认高度是 2 米。
    ///   我上一版换成 Cube（默认高 1 米），同样的 scale 只有一半长，
    ///   杆的两端就都连不上手柄和铲面了。
    ///   这里杆改回 Cylinder，并按 Cylinder 的高度换算。
    ///
    /// 构造和铲子完全一致
    ///   ShovelShaft : 杆（Cylinder），位置/角度/长度照抄铲子
    ///   ShovelHead  : 铲面 / 判定面（Cube），宽深为铲子的一半
    ///
    /// 菜单：工具/考古/重建手铲模型
    /// </summary>
    public static class RebuildHandShovel
    {
        const string ControllerPath = "XR Origin (XR Rig)/Camera Offset/Right Controller";

        [InitializeOnLoadMethod]
        static void AutoOnce()
        {
            EditorApplication.delayCall += () =>
            {
                if (Application.isPlaying) return;
                var right = GameObject.Find(ControllerPath);
                if (right == null) return;

                // 只在还没有正确结构时自动建一次（杆必须是 Cylinder）
                var root = right.transform.Find("HandShovelVisual");
                if (root != null)
                {
                    var sh = root.Find("ShovelShaft");
                    if (sh != null && sh.localScale.y > 0.9f) return;   // 已经是正确长度
                }
                Build(right.transform);
            };
        }

        [MenuItem("工具/考古/重建手铲模型")]
        public static void BuildFromMenu()
        {
            var right = GameObject.Find(ControllerPath);
            if (right == null) { Debug.LogWarning("[手铲] 没找到 Right Controller"); return; }
            Build(right.transform);
        }

        static Material _mat;

        static void Build(Transform right)
        {
            var scene = SceneManager.GetActiveScene();

            var bigHead = right.Find("ShovelHead");
            var bigShaft = right.Find("ShovelShaft");
            if (bigHead == null) { Debug.LogWarning("[手铲] 没找到 ShovelHead"); return; }

            // ---- 容器 ----
            var rootT = right.Find("HandShovelVisual");
            if (rootT == null)
            {
                var go = new GameObject("HandShovelVisual");
                go.transform.SetParent(right, false);
                rootT = go.transform;
            }
            rootT.localPosition = Vector3.zero;
            rootT.localRotation = Quaternion.identity;
            rootT.localScale = Vector3.one;

            // 旧模型先清掉
            foreach (var nm in new[] { "LYHead", "HandShovelHead", "LYShaft", "HandShovelShaft", "ShovelHead", "ShovelShaft" })
            {
                var t = rootT.Find(nm);
                if (t != null) Object.DestroyImmediate(t.gameObject);
            }

            // ---- 铲面：Cube（高 1），缩放即尺寸，和铲头一致 ----
            var headT = MakePrimitive(rootT, "ShovelHead", PrimitiveType.Cube);
            headT.localPosition = bigHead.localPosition;
            headT.localRotation = bigHead.localRotation;
            // 宽、深各取铲子的一半；厚度比铲子略厚一点，小模型更容易看清
            headT.localScale = new Vector3(
                bigHead.localScale.x * 0.5f,
                Mathf.Max(0.012f, bigHead.localScale.y * 1.2f),
                bigHead.localScale.z * 0.5f);

            // ---- 杆：Cylinder（高 2）。位置/角度照抄铲子，只把粗细改小 ----
            var shaftT = MakePrimitive(rootT, "ShovelShaft", PrimitiveType.Cylinder);
            if (bigShaft != null)
            {
                shaftT.localPosition = bigShaft.localPosition;
                shaftT.localRotation = bigShaft.localRotation;
                Vector3 ss = bigShaft.localScale;
                // 铲子的杆是 Cylinder（图元默认高 2），scale.y 直接沿用即可保证同样长度。
                // 只把粗细改细一点，小铲子配细杆。
                shaftT.localScale = new Vector3(ss.x * 0.6f, ss.y, ss.z * 0.6f);
            }

            // ---- 组件 ----
            var blade = rootT.GetComponent<ShovelBlade>();
            if (blade == null) blade = rootT.gameObject.AddComponent<ShovelBlade>();

            blade.bladeAnchor = headT;
            blade.targetSoil = ShovelBlade.TargetSoil.Normal;   // 兼容旧数据，不影响行为
            blade.maxAngle = 15f;
            blade.frontThreshold = 0f;
            blade.minMove = 0.002f;
            blade.contactTolerance = 0.05f;
            blade.minShaveDepth = 0.008f;
            blade.maxDepthPerFrame = 0.05f;
            blade.soilLayerMask = ~0;
            blade.blockOutsideTrench = true;
            blade.drawDebug = false;

            // ---- 接进 ToolSwitcher ----
            var sw = right.GetComponent<ToolSwitcher>();
            if (sw != null)
            {
                sw.handShovel = blade;
                sw.handShovelVisuals = new Transform[] { shaftT, headT };
            }

            rootT.gameObject.SetActive(false);
            Physics.SyncTransforms();

            Vector2 fp = blade.EffectiveFootprintSize;
            float shaftLen = 2f * Mathf.Abs(shaftT.lossyScale.y);
            float headWorldY = headT.position.y;
            float shaftBottomY = shaftT.position.y - shaftLen * 0.5f;

            Debug.Log($"[手铲] 已重建 铲面={headT.localScale} 覆盖={fp.x:F3}x{fp.y:F3} " +
                      $"杆长={shaftLen:F3}m 杆底={shaftBottomY:F3} 铲面={headWorldY:F3} " +
                      $"两端相接={Mathf.Abs(shaftBottomY - headWorldY) < 0.15f}");

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, scene.path);
        }

        static Transform MakePrimitive(Transform parent, string name, PrimitiveType type)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);

            var col = go.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);

            if (_mat == null)
            {
                var sh = Shader.Find("Standard");
                if (sh == null) sh = Shader.Find("Diffuse");
                _mat = new Material(sh) { name = "HandShovel_Mat" };
                _mat.color = new Color(0.45f, 0.42f, 0.36f);
            }
            var mr = go.GetComponent<MeshRenderer>();
            if (mr != null) mr.sharedMaterial = _mat;

            return go.transform;
        }
    }
}
