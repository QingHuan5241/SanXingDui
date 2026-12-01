// 占位文件。
//
// 这里原本是刷头验证测试脚本，验证完成后已删除逻辑。
// 保留空文件是为了避免 Unity 的 AssetDatabase 残留引用报 CS2001
// （团结编辑器在删掉脚本后仍会把它留在编译文件列表里）。
namespace SanXingDui.Dig
{
    internal static class BrushHeadVerifyPlaceholder
    {
        internal const string Note = "刷头验证已于 2026-12-01 完成：浮土 189→126，中心土面与器物表面完全贴合。";
    }
}
