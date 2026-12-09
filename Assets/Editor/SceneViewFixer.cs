// 修复 Scene 视图看不到工具的问题
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class SceneViewFixer
{
    /// <summary>
    /// Scene 视图看不到某些物体，常见原因：
    ///   1. 2D 模式开着（3D 物体在 2D 正交视角下可能完全在视野外）
    ///   2. 相机离得太远 / 朝向不对，物体不在视野内
    ///   3. 某个 Layer 在 Scene 视图的可见性里被关掉了
    /// </summary>
    [MenuItem("Tools/修复 Scene 视图/对准右手工具并切回 3D", false, 200)]
    static void FixAndFocus()
    {
        var sv = SceneView.lastActiveSceneView;
        if (sv == null)
        {
            Debug.LogWarning("[Scene视图] 没有打开的 Scene 视图");
            return;
        }

        // 1) 关掉 2D 模式
        bool was2D = sv.in2DMode;
        if (was2D) sv.in2DMode = false;

        // 2) 让所有 Layer 在 Scene 视图里可见
        //    Scene 视图的相机 cullingMask 默认是全开的，
        //    但 2D 模式或手动改过之后可能会丢掉某些层。
        if (sv.camera != null)
            sv.camera.cullingMask = ~0;

        // 3) 对准右手柄上的工具
        var rig = GameObject.Find("XR Origin (XR Rig)");
        var right = rig?.transform.Find("Camera Offset/Right Controller");
        if (right == null)
        {
            Debug.LogWarning("[Scene视图] 没找到右手柄");
            sv.Repaint();
            return;
        }

        var bounds = new Bounds();
        bool has = false;
        foreach (var n in new[] { "Shovel", "HandShovelVisual", "BrushVisual" })
        {
            var t = right.Find(n);
            if (t == null) continue;
            foreach (var r in t.GetComponentsInChildren<Renderer>(true))
            {
                if (!has) { bounds = r.bounds; has = true; }
                else bounds.Encapsulate(r.bounds);
            }
        }

        if (!has)
        {
            Debug.LogWarning("[Scene视图] 三把工具都没有可见模型，无法对准");
            sv.Repaint();
            return;
        }

        // 从侧后方看，同时能看清杆和头
        var rot = Quaternion.LookRotation(new Vector3(-1f, -0.4f, 0.8f).normalized, Vector3.up);
        sv.LookAt(bounds.center, rot, bounds.extents.magnitude * 2.2f);
        sv.Repaint();

        Debug.Log($"[Scene视图] 已修复：2D模式 {was2D} -> false，cullingMask 全开，" +
                  $"已对准工具（中心={bounds.center}, 半径={bounds.extents.magnitude:F2}）");
    }

    [MenuItem("Tools/修复 Scene 视图/切到 3D 模式", false, 201)]
    static void Force3D()
    {
        var sv = SceneView.lastActiveSceneView;
        if (sv == null) return;
        bool was = sv.in2DMode;
        sv.in2DMode = false;
        sv.Repaint();
        Debug.Log($"[Scene视图] 2D模式 {was} -> false");
    }

    [MenuItem("Tools/修复 Scene 视图/检查当前设置", false, 202)]
    static void DumpSettings()
    {
        var sv = SceneView.lastActiveSceneView;
        if (sv == null) { Debug.LogWarning("没有打开的 Scene 视图"); return; }

        var sb = new System.Text.StringBuilder();
        sb.AppendLine("[Scene视图] 当前设置：");
        sb.AppendLine($"  in2DMode = {sv.in2DMode}");
        if (sv.camera != null)
        {
            sb.AppendLine($"  相机位置 = {sv.camera.transform.position}");
            sb.AppendLine($"  相机朝向 = {sv.camera.transform.forward}");
            sb.AppendLine($"  cullingMask = {sv.camera.cullingMask}");
            sb.AppendLine($"  near = {sv.camera.nearClipPlane}  far = {sv.camera.farClipPlane}");
            sb.AppendLine($"  orthographic = {sv.camera.orthographic}");
        }
        sb.AppendLine($"  size = {sv.size}");

        // 工具的包围盒，方便对比
        var rig = GameObject.Find("XR Origin (XR Rig)");
        var right = rig?.transform.Find("Camera Offset/Right Controller");
        if (right != null)
        {
            foreach (var n in new[] { "Shovel", "HandShovelVisual", "BrushVisual" })
            {
                var t = right.Find(n);
                if (t == null) { sb.AppendLine($"  {n}: 不存在"); continue; }
                var rs = t.GetComponentsInChildren<Renderer>(true);
                if (rs.Length == 0) { sb.AppendLine($"  {n}: 无 Renderer"); continue; }
                Bounds b = rs[0].bounds;
                for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
                sb.AppendLine($"  {n}: 中心={b.center} 半径={b.extents.magnitude:F2}");
            }
        }

        Debug.Log(sb.ToString());
    }
}