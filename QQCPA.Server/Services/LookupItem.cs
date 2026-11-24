namespace QQCPA.Server.Services;

/// <summary>下拉数据项：Value 为业务键，Text 为显示文本。</summary>
public sealed record LookupItem(int Value, string Text);
