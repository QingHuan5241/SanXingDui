// 在展馆场景生成返回门（回到挖掘场景）
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using SanXingDui.Dig;

[InitializeOnLoad]
public static class ReturnPortalBuilder
{
    const string TaskPath = "Library/returnportal.task";

    static ReturnPortalBuilder() { EditorApplication.update += Poll; }

    static bool _busy;
    static void Poll()
    {
        if (_busy || !File.Exists(TaskPath)) return;
        _busy = true;
        try { File.Delete(TaskPath); } catch { }
        var sb = new StringBuilder();
        try { Build(sb); }
        catch (System.Exception e) { sb.AppendLine("ERROR: " + e); }
        finally
        {
            File.WriteAllText("returnportal.txt", sb.ToString());
            _busy = false;
        }
    }

    static void Build(StringBuilder sb)
    {
        // 展厅新版尺寸（C 按 1:1 真实考古比例重构后）：
        //   地面   中心 z=9, 22x22  -> x∈[-11,11], z∈[-2,20]
        //   防穿墙 中心 z=9, 21.7   -> x∈[-10.5,10.5], z∈[-1.5,19.5]
        //
        // 门必须落在防穿墙边界内，否则玩家会被挡住走不进去。
        // 沿用合并前的位置：展厅左侧深处，玩家逛完往回走时会经过。
        var pos = new Vector3(-6.37f, 0f, 12.79f);
        var rot = Quaternion.Euler(0f, 90f, 0f);

        // 避免重复生成
        var exist = GameObject.Find("Portal_返回挖掘场景");
        if (exist != null)
        {
            sb.AppendLine("已存在返回门，跳过");
            return;
        }

        PortalBuilder.BuildPortal(pos, rot, "SampleScene", new Color(1f, 0.75f, 0.35f));
        var root = GameObject.Find("Portal_门");
        if (root != null)
        {
            root.name = "Portal_返回挖掘场景";
            sb.AppendLine($"已生成返回门 位置={pos}");
        }
        else sb.AppendLine("生成失败");

        EditorSceneManager.MarkAllScenesDirty();
        EditorSceneManager.SaveOpenScenes();
        sb.AppendLine("已保存展馆场景");
    }
}