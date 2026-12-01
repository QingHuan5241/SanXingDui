// 占位文件。
//
// 这里原本是「创建洛阳铲」的编辑器工具。
// 洛阳铲已改名为「手铲」，接线由 RenameToHandShovel.cs 负责，本工具已移除。
// 保留空文件是为了避免 Unity 的 AssetDatabase 残留引用报 CS2001。
namespace SanXingDui.EditorTools
{
    internal static class SetupLuoyangShovelPlaceholder
    {
        internal const string Note = "手铲的创建/接线见 RenameToHandShovel.cs。";
    }
}
