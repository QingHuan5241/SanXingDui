namespace SanXingDui.Dig
{
    /// <summary>
    /// 强制重编译用的杠杆。
    ///
    /// 团结编辑器的文件监视偶尔会漏掉外部修改，表现为「改了代码不重编、编译结果一直是旧的」。
    /// 通过 MCP 重写这个文件会走 AssetDatabase 导入，能可靠触发一次编译。
    /// 需要强制重编时把 Build 加一即可。
    /// </summary>
    internal static class RecompileLever
    {
        internal const int Build = 20;
    }
}
