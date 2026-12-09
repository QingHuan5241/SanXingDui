// 在当前打开的场景里生成一个发光门框（含传送门脚本）
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using SanXingDui.Dig;

[InitializeOnLoad]
public static class PortalBuilder
{
    const string TaskPath = "Library/buildportal.task";

    static PortalBuilder() { EditorApplication.update += Poll; }

    static bool _busy;
    static void Poll()
    {
        if (_busy || !File.Exists(TaskPath)) return;
        _busy = true;

        string target = "";
        try
        {
            var lines = File.ReadAllLines(TaskPath);
            if (lines.Length > 0) target = lines[0].Trim();
            File.Delete(TaskPath);
        }
        catch { }

        var sb = new StringBuilder();
        try { Build(sb, target); }
        catch (System.Exception e) { sb.AppendLine("ERROR: " + e); }
        finally
        {
            File.WriteAllText("buildportal.txt", sb.ToString());
            _busy = false;
        }
    }

    [MenuItem("Tools/传送门/在当前位置生成门", false, 300)]
    static void BuildAtSelection()
    {
        var sel = Selection.activeTransform;
        Vector3 pos = sel != null ? sel.position : Vector3.zero;
        Quaternion rot = sel != null ? sel.rotation : Quaternion.identity;
        BuildPortal(pos, rot, "", new Color(0.45f, 0.85f, 1f));
    }

    static void Build(StringBuilder sb, string targetScene)
    {
        // 从 Task 文件读参数：目标场景名
        var pos = new Vector3(0f, 0f, 2f);
        var rot = Quaternion.identity;
        var color = new Color(0.45f, 0.85f, 1f);

        BuildPortal(pos, rot, targetScene, color);
        sb.AppendLine($"已在 {pos} 生成门，目标场景 = {(string.IsNullOrEmpty(targetScene) ? "(未设置)" : targetScene)}");

        // 必须立刻保存：生成门之后如果直接切场景，未保存的改动会丢
        EditorSceneManager.MarkAllScenesDirty();
        EditorSceneManager.SaveOpenScenes();
        sb.AppendLine($"已保存场景 {EditorSceneManager.GetActiveScene().name}");
    }

    public static void BuildPortal(Vector3 pos, Quaternion rot, string targetScene, Color glow)
    {
        // 门框尺寸
        const float W = 1.6f;    // 内宽
        const float H = 2.4f;    // 内高
        const float T = 0.10f;   // 框子厚度
        const float D = 0.14f;   // 框子进深

        var root = new GameObject("Portal_门");
        Undo.RegisterCreatedObjectUndo(root, "Create Portal");
        root.transform.position = pos;
        root.transform.rotation = rot;

        var mat = MakeGlowMaterial(glow);

        // 左立柱
        MakeBar(root.transform, "Frame_Left",
            new Vector3(-(W + T) * 0.5f, H * 0.5f, 0f),
            new Vector3(T, H + T, D), mat);

        // 右立柱
        MakeBar(root.transform, "Frame_Right",
            new Vector3((W + T) * 0.5f, H * 0.5f, 0f),
            new Vector3(T, H + T, D), mat);

        // 上横梁
        MakeBar(root.transform, "Frame_Top",
            new Vector3(0f, H + T * 0.5f, 0f),
            new Vector3(W + T * 2f, T, D), mat);

        // 地面光带（提示可以踩进去）
        MakeBar(root.transform, "Floor_Glow",
            new Vector3(0f, 0.01f, 0f),
            new Vector3(W, 0.02f, D), mat);

        // 门内的半透明光幕
        var veil = GameObject.CreatePrimitive(PrimitiveType.Quad);
        veil.name = "Portal_Veil";
        veil.transform.SetParent(root.transform, false);
        veil.transform.localPosition = new Vector3(0f, H * 0.5f, 0f);
        veil.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        veil.transform.localScale = new Vector3(W, H, 1f);
        var vc = veil.GetComponent<Collider>();
        if (vc != null) Object.DestroyImmediate(vc);

        var veilMat = MakeGlowMaterial(new Color(glow.r, glow.g, glow.b, 0.22f), transparent: true);
        veil.GetComponent<Renderer>().sharedMaterial = veilMat;

        // 挂传送门脚本
        var portal = root.AddComponent<ScenePortal>();
        portal.targetSceneName = targetScene;
        portal.glowColor = glow;

        // 让门的正面朝向 Z+，和根物体一致
        EditorUtility.SetDirty(root);
        EditorSceneManager.MarkAllScenesDirty();
    }

    static GameObject MakeBar(Transform parent, string name, Vector3 localPos, Vector3 size, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = size;

        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        Object.DestroyImmediate(go.GetComponent<Collider>());
        return go;
    }

    static Material MakeGlowMaterial(Color c, bool transparent = false)
    {
        var sh = Shader.Find("Unlit/Color");
        if (sh == null) sh = Shader.Find("Standard");

        var m = new Material(sh) { name = transparent ? "PortalVeil" : "PortalGlow" };
        m.color = c;

        if (transparent)
        {
            m.SetFloat("_Mode", 3);
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.DisableKeyword("_ALPHATEST_ON");
            m.EnableKeyword("_ALPHABLEND_ON");
            m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            m.renderQueue = 3000;
        }

        return m;
    }
}