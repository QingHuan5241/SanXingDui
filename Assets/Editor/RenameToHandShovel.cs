using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using SanXingDui.Dig;

namespace SanXingDui.EditorTools
{
    /// <summary>
    /// 把「洛阳铲」改名为「手铲」，并重新接好 ToolSwitcher。
    ///
    /// 为什么要重接
    ///   C# 字段改名（luoyang -> handShovel）以后，场景里原来的序列化引用会丢，
    ///   组件和视觉模型都不会再跟着切换，所以由本工具重新赋值一次。
    ///
    /// 菜单：工具/考古/修复手铲接线
    /// 首次编译后自动跑一次。
    /// </summary>
    public static class RenameToHandShovel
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

                var sw = right.GetComponent<ToolSwitcher>();
                if (sw == null) return;

                // 已经接好就不动
                if (sw.handShovel != null &&
                    sw.handShovelVisuals != null &&
                    sw.handShovelVisuals.Length > 0) return;

                Fix(right.transform);
            };
        }

        [MenuItem("工具/考古/修复手铲接线")]
        public static void FixFromMenu()
        {
            var right = GameObject.Find(ControllerPath);
            if (right == null) { Debug.LogWarning("[手铲] 没找到 Right Controller"); return; }
            Fix(right.transform);
        }

        static void Fix(Transform right)
        {
            var scene = SceneManager.GetActiveScene();

            // 物体改名（旧名字 LuoyangVisual / LYHead / LYShaft）
            var root = right.Find("LuoyangVisual");
            if (root == null) root = right.Find("HandShovelVisual");
            if (root == null) { Debug.LogWarning("[手铲] 没找到手铲模型容器"); return; }

            root.name = "HandShovelVisual";

            var head = root.Find("LYHead");
            if (head == null) head = root.Find("HandShovelHead");
            if (head != null) head.name = "HandShovelHead";

            var shaft = root.Find("LYShaft");
            if (shaft == null) shaft = root.Find("HandShovelShaft");
            if (shaft != null) shaft.name = "HandShovelShaft";

            var blade = root.GetComponent<ShovelBlade>();
            if (blade != null && head != null)
            {
                blade.bladeAnchor = head;
                blade.targetSoil = ShovelBlade.TargetSoil.Loose;
            }

            var sw = right.GetComponent<ToolSwitcher>();
            if (sw != null)
            {
                sw.handShovel = blade;
                sw.handShovelVisuals = new Transform[] { shaft, head };
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, scene.path);

            Debug.Log($"[手铲] 已接线 组件={(blade != null)} 视觉={shaft?.name},{head?.name}");
        }
    }
}
