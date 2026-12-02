// 占位文件。
//
// 这里原本是刷子调试探针，验证完成后已删除逻辑。
// 保留空文件是为了避免 Unity 的 AssetDatabase 残留引用报 CS2001。
namespace SanXingDui.Dig
{
    internal static class AimBrushVerifyPlaceholder
    {
        internal const string Note = "刷子已改为进度式（来回刷几下才清完），调试见 BrushTool.Progress。";
    }
}
