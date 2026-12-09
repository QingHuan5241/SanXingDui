// 编辑器工具：快速把 Scene 视图对准手柄上的工具，方便调整位置和角度
using UnityEditor;
using UnityEngine;

public static class ToolViewHelper
{
    static readonly string[] ControllerNames = { "Right Controller", "Left Controller" };

    [MenuItem("Tools/对准工具/铲子 %#1", false, 100)]
    static void FocusShovel() => Focus("Shovel");

    [MenuItem("Tools/对准工具/手铲 %#2", false, 101)]
    static void FocusHandShovel() => Focus("HandShovelVisual");

    [MenuItem("Tools/对准工具/刷子 %#3", false, 102)]
    static void FocusBrush() => Focus("BrushVisual");

    [MenuItem("Tools/对准工具/三把工具一起 %#4", false, 103)]
    static void FocusAll()
    {
        var root = FindController();
        if (root == null) { Debug.LogWarning("[对准工具] 场景里没找到手柄"); return; }

        var bounds = new Bounds();
        bool has = false;

        foreach (var n in new[] { "Shovel", "HandShovelVisual", "BrushVisual" })
        {
            var t = root.Find(n);
            if (t == null) continue;
            CollectBounds(t, ref bounds, ref has);
        }

        if (!has) { Debug.LogWarning("[对准工具] 没找到任何工具模型"); return; }

        Frame(bounds);
        Debug.Log($"[对准工具] 已对准三把工具，中心 = {bounds.center}, 大小 = {bounds.size}");
    }

    [MenuItem("Tools/对准工具/选中右手柄 %#0", false, 110)]
    static void SelectController()
    {
        var root = FindController();
        if (root == null) return;
        Selection.activeGameObject = root.gameObject;
        EditorGUIUtility.PingObject(root.gameObject);
    }

    static Transform FindController()
    {
        var rig = GameObject.Find("XR Origin (XR Rig)");
        if (rig == null) return null;
        var camOffset = rig.transform.Find("Camera Offset");
        if (camOffset == null) return null;

        foreach (var n in ControllerNames)
        {
            var t = camOffset.Find(n);
            if (t != null) return t;
        }
        return null;
    }

    static void Focus(string childName)
    {
        var root = FindController();
        if (root == null) { Debug.LogWarning("[对准工具] 场景里没找到手柄"); return; }

        var t = root.Find(childName);
        if (t == null) { Debug.LogWarning($"[对准工具] 手柄下没找到 {childName}"); return; }

        Selection.activeGameObject = t.gameObject;

        var bounds = new Bounds();
        bool has = false;
        CollectBounds(t, ref bounds, ref has);

        if (!has)
        {
            Frame(new Bounds(t.position, Vector3.one * 0.5f));
            Debug.LogWarning($"[对准工具] {childName} 下面没有可见模型，按空物体框选");
            return;
        }

        Frame(bounds);
        Debug.Log($"[对准工具] 已对准 {childName}，世界中心 = {bounds.center}, 大小 = {bounds.size}");
    }

    /// <summary>把子物体的所有 Renderer 包围盒合并起来。</summary>
    static void CollectBounds(Transform t, ref Bounds bounds, ref bool has)
    {
        var renderers = t.GetComponentsInChildren<Renderer>(true);
        foreach (var r in renderers)
        {
            if (r == null) continue;
            if (!has) { bounds = r.bounds; has = true; }
            else bounds.Encapsulate(r.bounds);
        }
    }

    /// <summary>
    /// 把 Scene 视图相机摆到能完整看到 bounds 的位置。
    ///
    /// 用 SceneView.LookAt(point, rotation, size)：
    ///   一次调用同时设置观察中心、朝向和可视范围，
    ///   不用手动算距离和 near/far，是 Unity 编辑器里最省事的做法。
    /// </summary>
    static void Frame(Bounds bounds)
    {
        var sv = SceneView.lastActiveSceneView;
        if (sv == null) return;

        // 先切到 3D 视角，防止在 2D 模式下看不见
        sv.in2DMode = false;

        float radius = bounds.extents.magnitude;
        if (radius < 0.05f) radius = 0.05f;

        // 从斜上方看，能同时看清杆和头
        Vector3 forward = new Vector3(-0.9f, -0.5f, 0.6f).normalized;
        Quaternion rot = Quaternion.LookRotation(forward, Vector3.up);

        sv.LookAt(bounds.center, rot, radius * 2.5f);
        sv.Repaint();
    }
}