// 手动编译工具的入口：处理 Library/xxx.task 文件，并提供一个菜单项。
// 文件监视器失效时（改了脚本没反应），用菜单 Tools/强制重新编译 即可。
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class CompileHelper
{
    const string TaskPath = "Library/compile.task";

    static CompileHelper() { EditorApplication.update += Poll; }

    static bool _busy;
    static void Poll()
    {
        if (_busy || !File.Exists(TaskPath)) return;
        _busy = true;
        try { File.Delete(TaskPath); } catch { }

        try
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
            UnityEditor.Compilation.CompilationPipeline.RequestScriptCompilation();
            File.WriteAllText("compile_helper.txt",
                $"已请求重新导入 + 编译 @ {System.DateTime.Now:HH:mm:ss}\n");
        }
        catch (System.Exception e)
        {
            File.WriteAllText("compile_helper.txt", "ERROR: " + e + "\n");
        }

        _busy = false;
    }

    [MenuItem("Tools/强制重新编译脚本 %#r")]
    static void ForceRecompile()
    {
        AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
        UnityEditor.Compilation.CompilationPipeline.RequestScriptCompilation();
        Debug.Log("[CompileHelper] 已请求重新编译");
    }
}