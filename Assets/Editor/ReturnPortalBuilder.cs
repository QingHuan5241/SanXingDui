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
        // 展馆入口在 z=1.2，玩家进来后转身就能看到返回门
        var pos = new Vector3(0f, 0f, -2.5f);
        // 朝向房间内部（Z+），玩家从里往外走会正面撞上
        var rot = Quaternion.Euler(0f, 0f, 0f);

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