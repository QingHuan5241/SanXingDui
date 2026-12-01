// 占位文件。
//
// 这里原本是「把刷头对齐到铲刃」的编辑器工具。
// 刷子改成按瞄准点（手柄射线落点）工作之后，不再依赖刷头模型的位置，
// 对齐工具因此失去意义，逻辑已移除。
//
// 保留空文件是为了避免 Unity 的 AssetDatabase 残留引用报 CS2001。
namespace SanXingDui.EditorTools
{
    internal static class BrushEditorToolsPlaceholder
    {
        internal const string Note = "刷子已改为瞄准点驱动，无需对齐刷头。";
    }
}
