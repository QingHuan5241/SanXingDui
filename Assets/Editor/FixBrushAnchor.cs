using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using SanXingDui.Dig;

namespace SanXingDui.EditorTools
{
    /// <summary>
    /// 把刷子的 brushAnchor 接回 BrushVisual/Bristle。
    ///
    /// 为什么需要它
    ///   场景里 brushAnchor 是 {fileID: 0}（空引用）。
    ///   虽然 BrushTool 有 brushOffset 兜底、位置恰好也对，
    ///   但空引用意味着「刷头尺寸」也跟着退化成 brushRadius，不再是刷头模型的实际大小，
    ///   而且一改刷头模型就会错位。接上更稳。
    ///
    /// 用 EditorApplication.update 轮询而不是 delayCall，
    /// 因为 delayCall 在域重载后的时机不稳定，之前跑不到。
    /// </summary>
    [InitializeOnLoad]
    public static class FixBrushAnchor
    {
        const string ControllerPath = "XR Origin (XR Rig)/Camera Offset/Right Controller";
        const int MaxTries = 200;

        static int _tries;

        static FixBrushAnchor()
        {
            _tries = 0;
            EditorApplication.update += Tick;
        }

        static void Tick()
        {
            if (Application.isPlaying) { Done(); return; }
            if (++_tries > MaxTries) { Done(); return; }

            var right = GameObject.Find(ControllerPath);
            if (right == null) return;

            var brush = right.GetComponent<BrushTool>();
            if (brush == null) return;

            if (brush.brushAnchor != null) { Done(); return; }

            var root = right.transform.Find("BrushVisual");
            var bristle = root != null ? root.Find("Bristle") : null;
            if (bristle == null) return;

            brush.brushAnchor = bristle;
            brush.brushOffset = bristle.localPosition;
            Physics.SyncTransforms();

            var scene = SceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, scene.path);

            Debug.Log($"[刷子] 锚点已接回 Bristle 位置={bristle.localPosition} " +
                      $"半径={brush.EffectiveRadius:F3}");

            Done();
        }

        static void Done()
        {
            EditorApplication.update -= Tick;
        }

        [MenuItem("工具/考古/修复刷子锚点")]
        public static void FixFromMenu()
        {
            var right = GameObject.Find(ControllerPath);
            if (right == null) { Debug.LogWarning("[刷子] 没找到 Right Controller"); return; }

            var brush = right.GetComponent<BrushTool>();
            var root = right.transform.Find("BrushVisual");
            var bristle = root != null ? root.Find("Bristle") : null;
            if (brush == null || bristle == null) { Debug.LogWarning("[刷子] 组件或 Bristle 缺失"); return; }

            brush.brushAnchor = bristle;
            brush.brushOffset = bristle.localPosition;
            Physics.SyncTransforms();

            var scene = SceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, scene.path);

            Debug.Log($"[刷子] 锚点已接回 Bristle（菜单）位置={bristle.localPosition}");
        }
    }
}
