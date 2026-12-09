// 把罗盘接入 ToolSwitcher，并挂上 ToolPhaseController
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using SanXingDui.Dig;
using Archaeology.Toolbelt;

[InitializeOnLoad]
public static class WireCompassTool
{
    const string TaskPath = "Library/wirecompass.task";

    static WireCompassTool() { EditorApplication.update += Poll; }

    static bool _busy;
    static void Poll()
    {
        if (_busy || !File.Exists(TaskPath)) return;
        _busy = true;
        try { File.Delete(TaskPath); } catch { }
        var sb = new StringBuilder();
        try { Run(sb); }
        catch (System.Exception e) { sb.AppendLine("ERROR: " + e); }
        finally
        {
            File.WriteAllText("wirecompass.txt", sb.ToString());
            _busy = false;
        }
    }

    static void Run(StringBuilder sb)
    {
        var rig = GameObject.Find("XR Origin (XR Rig)");
        var right = rig?.transform.Find("Camera Offset/Right Controller");
        if (right == null) { sb.AppendLine("找不到右手柄"); return; }

        var sw = right.GetComponent<ToolSwitcher>();
        if (sw == null) { sb.AppendLine("右手柄上没有 ToolSwitcher"); return; }

        var compassT = right.Find("CompassTool");
        if (compassT == null) { sb.AppendLine("找不到 CompassTool"); return; }

        var compass = compassT.GetComponent<CompassTool>();
        if (compass == null) { sb.AppendLine("CompassTool 上没有 CompassTool 组件"); return; }

        // 绑定罗盘组件和视觉模型
        sw.compass = compass;
        sw.compassVisuals = new Transform[] { compassT };

        EditorUtility.SetDirty(sw);
        sb.AppendLine($"已绑定罗盘:");
        sb.AppendLine($"  compass 组件 = {compass.GetType().Name}");
        sb.AppendLine($"  compassVisuals = [{compassT.name}]");

        // 挂阶段控制器
        var menu = Object.FindObjectOfType<ArchaeologyRadialMenu>(true);
        var phaseGo = GameObject.Find("ToolPhaseController");
        if (phaseGo == null)
        {
            phaseGo = new GameObject("ToolPhaseController");
            Undo.RegisterCreatedObjectUndo(phaseGo, "Add ToolPhaseController");
        }

        var ctrl = phaseGo.GetComponent<ToolPhaseController>();
        if (ctrl == null) ctrl = Undo.AddComponent<ToolPhaseController>(phaseGo);

        var flow = Object.FindObjectOfType<TrenchLayoutFlow>();
        ctrl.flow = flow;
        ctrl.toolSwitcher = sw;
        ctrl.radialMenu = menu;
        ctrl.hideMenuDuringLayout = true;
        ctrl.forceEmptyHandDuringLayout = true;

        EditorUtility.SetDirty(ctrl);
        sb.AppendLine();
        sb.AppendLine($"已挂 ToolPhaseController:");
        sb.AppendLine($"  flow = {(flow == null ? "null" : flow.name)}");
        sb.AppendLine($"  menu = {(menu == null ? "null" : menu.name)}");

        // 转盘里的空槽位需要能选「空手」。
        // 目前 C 的转盘只支持有工具的槽位，空槽点击会忽略。
        // 这里打印各槽位配置，方便判断。
        if (menu != null)
        {
            sb.AppendLine();
            sb.AppendLine("=== 转盘槽位配置 ===");
            var slots = menu.GetComponentsInChildren<RadialToolSlot>(true);
            foreach (var s in slots)
            {
                var f = typeof(RadialToolSlot).GetField("toolType",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                var hf = typeof(RadialToolSlot).GetField("hasTool",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                var type = f != null ? f.GetValue(s) : null;
                var has = hf != null ? hf.GetValue(s) : null;
                sb.AppendLine($"  {s.name}: hasTool={has} toolType={type}");
            }
        }

        EditorSceneManager.MarkAllScenesDirty();
        EditorSceneManager.SaveOpenScenes();
        sb.AppendLine();
        sb.AppendLine("已保存场景");
    }
}