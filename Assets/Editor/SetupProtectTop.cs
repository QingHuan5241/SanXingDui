// 占位文件。
//
// 这里原本是「生成保护土标记」的编辑器工具，
// 后来改成由 Artifact.EnsureProtectTop() 在运行时/编辑时自建，工具已移除。
// 保留空文件是为了避免 Unity 的 AssetDatabase 残留引用报 CS2001。
namespace SanXingDui.EditorTools
{
    internal static class SetupProtectTopPlaceholder
    {
        internal const string Note = "保护土标记已改由 Artifact 自动创建。";
    }
}
