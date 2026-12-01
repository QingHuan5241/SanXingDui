using UnityEditor;
using UnityEngine;

namespace SanXingDui.EditorTools
{
    /// <summary>
    /// 强制重新导入着色器。
    ///
    /// 团结编辑器对 .shader 的文件监视也会卡住（和 .cs 一样的毛病），
    /// 表现是改了着色器代码，渲染结果一点不变。
    /// 这里通过 AssetDatabase 强制重新导入一次。
    ///
    /// 菜单：工具/考古/重新导入着色器
    /// </summary>
    public static class ReimportShaders
    {
        const string ShaderPath = "Assets/_Project/Shaders/VertexColorLit.shader";

        [InitializeOnLoadMethod]
        static void AutoOnce()
        {
            // 每次脚本重编译都强制刷一次着色器，避免读到旧版本
            EditorApplication.delayCall += () =>
            {
                if (Application.isPlaying) return;
                Force();
            };
        }

        [MenuItem("工具/考古/重新导入着色器")]
        public static void Force()
        {
            if (AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath) == null)
            {
                AssetDatabase.Refresh();
            }

            AssetDatabase.ImportAsset(ShaderPath, ImportAssetOptions.ForceUpdate);
            AssetDatabase.Refresh();

            var sh = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
            Debug.Log($"[着色器] 已重新导入 {(sh != null ? sh.name : "失败")}");

            // 让用了这个着色器的材质也刷新
            var mat = Shader.Find("SanXingDui/VertexColorLit");
            if (mat != null)
                Debug.Log($"[着色器] Shader.Find 可用");
            else
                Debug.LogWarning($"[着色器] Shader.Find 找不到，可能还没编译完");
        }
    }
}
