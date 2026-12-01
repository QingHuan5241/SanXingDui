using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using SanXingDui.Dig;

namespace SanXingDui.EditorTools
{
    /// <summary>
    /// 把「手铲」改成和铲子一样的构造，只是尺寸减半。
    ///
    /// 构造完全照抄铲子
    ///   ShovelShaft : 杆，从手柄连到铲面
    ///   ShovelHead  : 铲面（同时也是判定面，bladeAnchor 指向它）
    /// 差别
    ///   手铲的铲面宽深各取铲子的一半（0.15 x 0.13），
    ///   杆同比变细变短，所以模型看起来就是一把小铲子。
    ///
    /// 菜单：工具/考古/重建手铲模型（可重复执行）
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

                // 已经有正确的 ShovelHead 结构就不重建
                var root = right.transform.Find("HandShovelVisual");
                if (root != null && root.Find("ShovelHead") != null) return;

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

            // ---- 先量出铲子（ShovelHead）的实际规格 ----
            var bigHead = right.Find("ShovelHead");
            var bigShaft = right.Find("ShovelShaft");
            if (bigHead == null) { Debug.LogWarning("[手铲] 没找到 ShovelHead"); return; }

            Vector3 headPos = bigHead.localPosition;
            Vector3 headRot = bigHead.localEulerAngles;
            Vector3 headScale = bigHead.localScale;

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

            // 旧模型（LYHead / HandShovelHead / LYShaft / HandShovelShaft）先清掉
            foreach (var nm in new[] { "LYHead", "HandShovelHead", "LYShaft", "HandShovelShaft" })
            {
                var t = rootT.Find(nm);
                if (t != null) Object.DestroyImmediate(t.gameObject);
            }

            // ---- 铲面：轴对齐的单位立方体，缩放即尺寸，和铲头的做法一致 ----
            //     线框 + 实体都有，方便玩家看清判定范围
            var headT = MakeBox(rootT, "ShovelHead", Color.white, true);
            headT.localPosition = headPos;
            headT.localRotation = Quaternion.Euler(headRot);
            // 手铲铲面 = 铲子的一半（宽、深各半；厚度保持很薄）
            headT.localScale = new Vector3(headScale.x * 0.5f,
                                           Mathf.Max(0.01f, headScale.y * 0.6f),
                                           headScale.z * 0.5f);

            // ---- 杆：位置和铲子一致，只是更细 ----
            var shaftT = MakeBox(rootT, "ShovelShaft", new Color(0.55f, 0.42f, 0.28f), false);
            if (bigShaft != null)
            {
                shaftT.localPosition = bigShaft.localPosition;
                shaftT.localRotation = bigShaft.localRotation;
                Vector3 ss = bigShaft.localScale;
                shaftT.localScale = new Vector3(ss.x * 0.55f, ss.y, ss.z * 0.55f);
            }

            // ---- 组件 ----
            var blade = rootT.GetComponent<ShovelBlade>();
            if (blade == null) blade = rootT.gameObject.AddComponent<ShovelBlade>();

            blade.bladeAnchor = headT;
            blade.targetSoil = ShovelBlade.TargetSoil.Normal;   // 不再影响行为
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
            Debug.Log($"[手铲] 已重建 铲面={headT.localScale} 覆盖={fp.x:F3}x{fp.y:F3} " +
                      $"(铲子为 {bigHead.localScale.x:F3}x{bigHead.localScale.z:F3})");

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, scene.path);
        }

        /// <summary>建一个立方体（不带碰撞体），缩放就是尺寸。</summary>
        static Transform MakeBox(Transform parent, string name, Color color, bool wireToo)
        {
            var t = parent.Find(name);
            if (t == null)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = name;
                go.transform.SetParent(parent, false);

                var col = go.GetComponent<Collider>();
                if (col != null) Object.DestroyImmediate(col);

                if (_mat == null)
                {
                    var sh = Shader.Find("Standard");
                    if (sh == null) sh = Shader.Find("Diffuse");
                    _mat = new Material(sh) { name = "HandShovel_Mat" };
                }
                var mr = go.GetComponent<MeshRenderer>();
                if (mr != null) mr.sharedMaterial = _mat;

                t = go.transform;
            }

            return t;
        }
    }
}
