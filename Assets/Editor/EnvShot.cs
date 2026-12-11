// 环境截图：从几个角度看效果
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class EnvShot
{
    const string Task = "Library/envshot.task";
    static EnvShot() { EditorApplication.update += Poll; }
    static bool _busy;
    static void Poll()
    {
        if (_busy || !File.Exists(Task)) return;
        _busy = true;
        try { File.Delete(Task); } catch { }
        var sb = new System.Text.StringBuilder();
        try { Run(sb); }
        catch (System.Exception e) { sb.AppendLine("ERR " + e); }
        finally { File.WriteAllText("envshot.txt", sb.ToString()); _busy = false; }
    }

    static void Run(System.Text.StringBuilder sb)
    {
        // 玩家视角：站在出生点看向探方
        Shoot("env_1_playerview.png", new Vector3(2f, 1.6f, -1.6f), new Vector3(2.5f, 0.6f, 4f));

        // 俯瞰全貌
        Shoot("env_2_overview.png", new Vector3(-6f, 9f, -8f), new Vector3(3f, 0f, 4f));

        // 侧看工区（木箱 / 筛土台 / 遮阳棚）
        Shoot("env_3_toolarea.png", new Vector3(3f, 2.4f, 4f), new Vector3(9.5f, 1.0f, 4.2f));

        // 从探方看向标牌和堆土
        Shoot("env_4_sign.png", new Vector3(2.5f, 1.7f, 2.5f), new Vector3(-6.4f, 1.2f, 3.2f));

        // 拉远看远景丘陵
        Shoot("env_5_far.png", new Vector3(2.5f, 3.0f, -4f), new Vector3(2.5f, 2.0f, 30f));

        sb.AppendLine("截图完成");
    }

    static void Shoot(string file, Vector3 pos, Vector3 look)
    {
        var go = new GameObject("__ES");
        var c = go.AddComponent<Camera>();
        c.enabled = false;
        c.fieldOfView = 62f;
        c.clearFlags = CameraClearFlags.Skybox;
        c.targetTexture = new RenderTexture(1100, 760, 24);
        c.targetTexture.Create();
        c.transform.position = pos;
        c.transform.LookAt(look);
        c.Render();

        var rt = c.targetTexture;
        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        tex.Apply();
        RenderTexture.active = prev;
        File.WriteAllBytes(file, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(go);
    }
}
