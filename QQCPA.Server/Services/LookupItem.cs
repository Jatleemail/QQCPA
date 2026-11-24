namespace QQCPA.Server.Services;

/// <summary>下拉数据项：Value 为业务键，Text 为显示文本。</summary>
public sealed record LookupItem(int Value, string Text);

/// <summary>字符串键的下拉数据项（如部门 OrganizationID）。</summary>
public sealed record LookupTextItem(string Value, string Text);

/// <summary>服务端分页结果：当前页数据与总行数。</summary>
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int TotalCount);
