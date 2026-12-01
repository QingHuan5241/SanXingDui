using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using SanXingDui.Dig;

namespace SanXingDui.EditorTools
{
    /// <summary>
    /// 把刷头对齐到铲刃的位置和朝向。
    ///
    /// 为什么需要这个
    ///   刷子要「和铲子一样好用」，前提是两者的判定面在同一个地方。
    ///   铲刃在控制器下方 1.206m、前方 0.323m、倾斜 65°；
    ///   刷头只要和它完全一致，玩家用铲土的姿势去刷就一定能碰到浮土，
    ///   不需要任何瞄准/吸附之类的补偿逻辑。
    ///
    /// 什么时候用
    ///   换了刷子模型、或者手工调过铲头之后，跑一次这个菜单把两者重新对齐。
    /// </summary>
    public static class AlignBrushHead
    {
        [MenuItem("工具/考古/对齐刷头到铲刃")]
        public static void Align()
        {
            var scene = SceneManager.GetActiveScene();

            var right = GameObject.Find("XR Origin (XR Rig)/Camera Offset/Right Controller");
            if (right == null) { Debug.LogWarning("[对齐] 没找到 Right Controller"); return; }

            var head = right.transform.Find("ShovelHead");
            var brushRoot = right.transform.Find("BrushVisual");
            if (head == null) { Debug.LogWarning("[对齐] 没找到 ShovelHead"); return; }
            if (brushRoot == null) { Debug.LogWarning("[对齐] 没找到 BrushVisual"); return; }

            var handle = brushRoot.Find("Handle");
            var bristle = brushRoot.Find("Bristle");
            if (bristle == null) { Debug.LogWarning("[对齐] 没找到 Bristle"); return; }

            // 完全照抄铲头的局部变换
            bristle.localPosition = head.localPosition;
            bristle.localRotation = head.localRotation;
            bristle.localScale = new Vector3(head.localScale.x, 0.024f, head.localScale.z);

            // 柄从控制器连到刷毛
            if (handle != null)
            {
                Vector3 p = bristle.localPosition;
                handle.localPosition = p * 0.5f;
                handle.localRotation = Quaternion.FromToRotation(Vector3.up, p.normalized);
                handle.localScale = new Vector3(0.028f, p.magnitude * 0.5f, 0.028f);
            }

            Physics.SyncTransforms();

            var brush = right.GetComponent<BrushTool>();
            if (brush != null)
            {
                brush.brushAnchor = bristle;
                Vector2 f = brush.EffectiveFootprintSize;
                Debug.Log($"[对齐] 刷头={bristle.localPosition} 下沿={brush.BrushBottomY:F3} " +
                          $"覆盖={f.x:F3}x{f.y:F3}（应与铲刃一致）");
            }

            EditorSceneManager.MarkSceneDirty(scene);
            if (!Application.isPlaying)
                EditorSceneManager.SaveScene(scene, scene.path);

            Selection.activeGameObject = bristle.gameObject;
        }
    }
}
