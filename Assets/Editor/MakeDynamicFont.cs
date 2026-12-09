// 用 SimHei.ttf 创建一个动态 SDF 字体资源，并把门的文字换成它
using System.IO;
using System.Reflection;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class MakeDynamicFont
{
    const string TaskPath = "Library/makefont.task";
    const string TtfPath = "Assets/_Project/Art/Fonts/SimHei.ttf";
    const string FontAssetPath = "Assets/_Project/Art/Fonts/SimHei SDF.asset";

    static MakeDynamicFont() { EditorApplication.update += Poll; }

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
            File.WriteAllText("makefont.txt", sb.ToString());
            _busy = false;
        }
    }

    static void Run(StringBuilder sb)
    {
        // 1) 确保 TTF 已导入
        AssetDatabase.ImportAsset(TtfPath, ImportAssetOptions.ForceUpdate);
        var ttf = AssetDatabase.LoadAssetAtPath<Font>(TtfPath);
        if (ttf == null) { sb.AppendLine($"✗ 加载 TTF 失败: {TtfPath}"); return; }
        sb.AppendLine($"TTF = {ttf.name}");

        // 2) 已存在就直接复用
        var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);
        if (existing != null)
        {
            sb.AppendLine($"字体资源已存在: {existing.name}  mode={existing.atlasPopulationMode}");
            ApplyFontToLabels(sb, existing);
            return;
        }

        // 3) 创建动态字体资源
        //    TMP 的创建走 CreateFontAsset 静态方法，参数较多，
        //    这里用最常用的重载：源字体 + 采样点数 + 图集尺寸 + 图集填充 + 模式
        var font = TMP_FontAsset.CreateFontAsset(
            ttf,
            90,                     // 采样点数，越大越清晰
            9,                      // 图集填充
            UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA,
            2048, 2048,
            AtlasPopulationMode.Dynamic,   // 关键：动态，运行时按需生成字形
            true);                  // 支持多图集

        if (font == null) { sb.AppendLine("✗ CreateFontAsset 返回 null"); return; }

        font.name = "SimHei SDF";

        // 4) 存成资源文件
        AssetDatabase.CreateAsset(font, FontAssetPath);

        // 图集贴图和材质是子资源，必须一起存，否则重启后丢失
        if (font.atlasTexture != null)
        {
            font.atlasTexture.name = "SimHei SDF Atlas";
            AssetDatabase.AddObjectToAsset(font.atlasTexture, font);
        }
        if (font.material != null)
        {
            font.material.name = "SimHei SDF Material";
            AssetDatabase.AddObjectToAsset(font.material, font);
        }

        EditorUtility.SetDirty(font);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        var saved = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);
        sb.AppendLine($"✓ 已创建字体资源: {FontAssetPath}");
        if (saved != null)
        {
            sb.AppendLine($"  mode = {saved.atlasPopulationMode}");
            sb.AppendLine($"  multiAtlas = {saved.isMultiAtlasTexturesEnabled}");
            sb.AppendLine($"  atlas = {saved.atlasTexture.width}x{saved.atlasTexture.height}");
            sb.AppendLine($"  已有字符 = {saved.characterTable.Count}");
        }

        if (saved != null) ApplyFontToLabels(sb, saved);
    }

    /// <summary>把场景里所有文字牌换成新字体。</summary>
    static void ApplyFontToLabels(StringBuilder sb, TMP_FontAsset font)
    {
        var labels = Object.FindObjectsOfType<TextMeshPro>(true);
        int n = 0;

        foreach (var t in labels)
        {
            if (!t.gameObject.name.StartsWith("Portal_Label")) continue;
            t.font = font;

            // 检查字形能否生成
            bool ok = font.TryAddCharacters(uint_arr(t.text));
            sb.AppendLine($"  换字体: {t.gameObject.name}  生成字形={(ok ? "成功" : "失败")}");
            n++;
        }

        if (n > 0)
        {
            EditorSceneManager.MarkAllScenesDirty();
            EditorSceneManager.SaveOpenScenes();
            sb.AppendLine($"已更新 {n} 个文字牌并保存场景");
        }
        else sb.AppendLine("场景里没有 Portal_Label");
    }

    static uint[] uint_arr(string s)
    {
        var a = new uint[s.Length];
        for (int i = 0; i < s.Length; i++) a[i] = s[i];
        return a;
    }
}