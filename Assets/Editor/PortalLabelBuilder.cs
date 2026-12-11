// 给传送门加文字提示牌
using System.IO;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class PortalLabelBuilder
{
    const string TaskPath = "Library/portallabel.task";
    const string FontPath = "Assets/_Project/Art/Fonts/SimHei SDF.asset";

    static PortalLabelBuilder() { EditorApplication.update += Poll; }

    static bool _busy;
    static void Poll()
    {
        if (_busy || !File.Exists(TaskPath)) return;
        _busy = true;
        string[] lines = new string[0];
        try { lines = File.ReadAllLines(TaskPath); } catch { }
        try { File.Delete(TaskPath); } catch { }

        var sb = new StringBuilder();
        try
        {
            string scene = lines.Length > 0 ? lines[0].Trim() : "";
            string title = lines.Length > 1 ? lines[1].Trim() : "展厅";
            string sub = lines.Length > 2 ? lines[2].Trim() : "走进去参观";
            AddLabel(sb, scene, title, sub);
        }
        catch (System.Exception e) { sb.AppendLine("ERROR: " + e); }
        finally
        {
            File.WriteAllText("portallabel.txt", sb.ToString());
            _busy = false;
        }
    }

    static void AddLabel(StringBuilder sb, string portalName, string title, string sub)
    {
        var portal = GameObject.Find(portalName);
        if (portal == null) { sb.AppendLine($"找不到 {portalName}"); return; }

        var old = portal.transform.Find("Portal_Label");
        if (old != null) { Object.DestroyImmediate(old.gameObject); sb.AppendLine("删除旧的提示牌"); }

        var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        if (font == null) { sb.AppendLine($"字体加载失败: {FontPath}"); return; }
        sb.AppendLine($"字体 = {font.name}");

        // 牌子挂在门框顶部上方
        var go = new GameObject("Portal_Label");
        go.transform.SetParent(portal.transform, false);
        go.transform.localPosition = new Vector3(0f, 2.85f, 0f);

        var txt = go.AddComponent<TextMeshPro>();
        txt.font = font;
        txt.text = $"{title}\n<size=60%>{sub}</size>";
        txt.fontSize = 1.2f;
        txt.alignment = TextAlignmentOptions.Center;
        txt.color = new Color(0.85f, 0.95f, 1f);
        txt.rectTransform.sizeDelta = new Vector2(2.2f, 0.9f);
        txt.enableWordWrapping = false;
        txt.outlineWidth = 0.18f;
        txt.outlineColor = new Color(0.05f, 0.12f, 0.25f);
        txt.raycastTarget = false;

        // 文字牌朝向：让字面朝「玩家来的一侧」。
        //
        // TMP 文字的正面朝向本地 +Z，背面看就是镜像的。
        // 门本身可能被转过 90°/180°，这里不能写死 identity ——
        // 取门朝向与「世界 +X」的关系：门面法线若已朝 +X，
        // 文字牌要再转 180° 才把字面转向玩家。
        //
        // 判定方式：门本地 +Z 转到世界后，若它指向 +X（点积 > 0），
        // 说明门面朝 +X，文字牌需要 turn 180°；否则保持 0°。
        Vector3 worldForward = portal.transform.forward;
        float dotWithX = Vector3.Dot(worldForward, Vector3.right);
        float yaw = dotWithX > 0.1f ? 180f : 0f;
        go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);

        EditorUtility.SetDirty(go);
        EditorSceneManager.MarkAllScenesDirty();
        EditorSceneManager.SaveOpenScenes();

        sb.AppendLine($"已给 {portalName} 加文字：{title} / {sub}");
        sb.AppendLine($"场景 {EditorSceneManager.GetActiveScene().name} 已保存");
    }
}