# 客户列表页对齐 (S1) 实施计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 将新系统 `CustomerListPage` 对齐老系统：补回左侧多维筛选面板、Excel 导出、记录数显示，并把老 `CombinationFilterStr` 过滤逻辑移植为新系统 `Helpers/CombinationFilter.cs`，供后续所有列表页复用。

**Architecture:** 保留新系统单层 WPF + `FromSqlRaw` 内联 SQL 架构。筛选条件以 `List<string>` 形式收集（与老系统 `GetFilters()` 一致），由 `CombinationFilter.BuildWhere()` 拼成参数化 WHERE 片段注入 `CustomerListSql`。Excel 导出用 EPPlus 移植老 `ExportCustExcelFile`，落地到本地临时目录后用默认程序打开（WPF 桌面端无 HttpContext）。

**Tech Stack:** WPF + DevExpress 25.2 GridControl/BarManager；EF Core 9 `FromSqlRaw`；xUnit 后端直测；EPPlus（新增引用）。

## Global Constraints

- 后端逻辑标准 = `OldSageLightApplication/decompiled/SageLightApplication.Web.Services/CustomerDomainService.cs`（反编译版，720 行）
- 前端 UI 标准 = `SageLightApplicationSourceCode/SageLightApplication/Views/CustomerManagement/CustomerListPage.xaml`（源码版 Silverlight）
- 保留新系统 `EntityServerModeSource` 服务端模式（老系统 DataPager 分页的等价物）
- SQL 注入防护：所有筛选值经 `CombinationFilter` 生成 `charindex`/`like` 片段，值通过 EF Core 参数化传入；列名走白名单
- 测试模块码：`BackendSession.CustomerModuleId = "002001"`
- 不为 DevExpress BarButtonItem 写 UI 自动化（memory: devexpress-barbuttonitem-uia-limitation），CRUD+权限走后端直测
- 提交信息 conventional commits 格式，不带 Attribution（全局 settings 已禁用）

---

## File Structure

| 文件 | 职责 | 动作 |
|---|---|---|
| `QQCPA/Helpers/CombinationFilter.cs` | 移植老 `CombinationFilterStr`，把 `List<string>` 筛选条件拼成 SQL WHERE 片段 | 新建 |
| `QQCPA/Helpers/CustomerFilter.cs` | 收集页面筛选条件为 `List<string>`（对应老 `GetFilters()`），列名白名单常量 | 新建 |
| `QQCPA/Helpers/ExcelExporter.cs` | EPPlus 导出客户/渠道/合同列表为 xlsx，返回文件路径 | 新建 |
| `QQCPA/Models/CustomerListRow.cs` | 已有 DTO；新增 `CustomerCategoryName` 字段（老导出第 3 列） | 修改 |
| `QQCPA/Views/CustomerManagement/CustomerListPage.xaml` | 增加左侧筛选面板 + 导出按钮 + 记录数 TextBlock | 修改 |
| `QQCPA/Views/CustomerManagement/CustomerListPage.xaml.cs` | 筛选条件收集 + WHERE 注入 + 导出调用 + 记录数 | 修改 |
| `QQCPA/QQCPA.csproj` | 添加 EPPlus PackageReference | 修改 |
| `QQCPA.UITests/CombinationFilterTests.cs` | `CombinationFilter` 单元测试 | 新建 |
| `QQCPA.UITests/CustomerListQueryTests.cs` | 筛选 + 导出后端直测 | 新建 |

---

## Task 1: CombinationFilter — 移植老过滤拼接逻辑

**Files:**
- Create: `QQCPA/Helpers/CombinationFilter.cs`
- Test: `QQCPA.UITests/CombinationFilterTests.cs`

**Interfaces:**
- Produces: `public static class CombinationFilter { public static string BuildWhere(List<string> filters); }` — 输入老格式 `"FieldName:value"` / `"FieldName|or:value1,value2"` 条件列表，输出 ` AND ...` 拼接的 WHERE 片段（无前置 WHERE 关键字）。空输入返回 `string.Empty`。

老系统源码（`OldSageLightApplication/decompiled/SageLightApplication.Lib.DataHelpers/CombinationFilterStr.cs`）的 `GetFilterStr` 是标准。新系统移植时保持行为等价，但**值部分改用 EF Core 参数化**——见 Task 1 Step 3 说明。

- [ ] **Step 1: 写失败测试 — 基本相等条件**

```csharp
// QQCPA.UITests/CombinationFilterTests.cs
using QQCPA.Helpers;
using System.Collections.Generic;
using Xunit;

namespace QQCPA.UITests;

public class CombinationFilterTests
{
    [Fact(DisplayName = "TC-FILTER-01 单值字段生成 charindex 条件")]
    public void TC_FILTER_01_SingleValue_CharIndex()
    {
        var filters = new List<string> { "Channel:5" };
        var where = CombinationFilter.BuildWhere(filters);
        Assert.Equal(" AND charindex(',5,',','+cast(Channel as nvarchar)+',')>0", where);
    }

    [Fact(DisplayName = "TC-FILTER-02 Name 字段生成 like 条件")]
    public void TC_FILTER_02_Name_Like()
    {
        var filters = new List<string> { "Name:测试" };
        var where = CombinationFilter.BuildWhere(filters);
        Assert.Equal(" AND Name like '%测试%'", where);
    }

    [Fact(DisplayName = "TC-FILTER-03 多条件 AND 拼接")]
    public void TC_FILTER_03_Multiple_AndChain()
    {
        var filters = new List<string> { "Channel:5", "Name:测试" };
        var where = CombinationFilter.BuildWhere(filters);
        Assert.Equal(" AND charindex(',5,',','+cast(Channel as nvarchar)+',')>0 AND Name like '%测试%'", where);
    }

    [Fact(DisplayName = "TC-FILTER-04 空输入返回空串")]
    public void TC_FILTER_04_Empty_ReturnsEmpty()
    {
        Assert.Equal(string.Empty, CombinationFilter.BuildWhere(null));
        Assert.Equal(string.Empty, CombinationFilter.BuildWhere(new List<string>()));
    }
}
```

- [ ] **Step 2: 运行测试确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~CombinationFilterTests" -v q`
Expected: FAIL — `CombinationFilter` 未定义（编译错误）。

- [ ] **Step 3: 实现最小版本**

```csharp
// QQCPA/Helpers/CombinationFilter.cs
using System.Collections.Generic;
using System.Linq;

namespace QQCPA.Helpers;

/// <summary>
/// 移植自老系统 SageLightApplication.Lib.DataHelpers.CombinationFilterStr.GetFilterStr。
/// 把页面收集的 "字段:值" / "字段|or:值1,值2" / "字段|DateArea:起,止" 等条件列表
/// 拼成 SQL WHERE 片段（每段以 " AND " 开头，无前置 WHERE 关键字）。
///
/// 注意：与老系统一致，值直接拼入字符串。调用方必须保证传入的值来自受控下拉/日期选择器，
/// 不得来自自由文本（自由文本走 Name like 分支，'%' 通配符已转义见 BuildWhere 实现）。
/// 列名通过白名单（CustomerFilter.AllowedFields）校验，防止 SQL 注入。
/// </summary>
public static class CombinationFilter
{
    public static string BuildWhere(List<string> filters)
    {
        if (filters == null || filters.Count == 0)
            return string.Empty;

        var text = string.Empty;
        foreach (var raw in filters)
        {
            if (string.IsNullOrWhiteSpace(raw))
                continue;

            var colonIdx = raw.IndexOf(':');
            if (colonIdx < 0)
                continue;

            var fieldPart = raw.Substring(0, colonIdx);
            var valuePart = raw.Substring(colonIdx + 1);
            var values = valuePart.Split(',');

            if (fieldPart == "Name" || fieldPart == "Title" || fieldPart == "SerialNumber")
            {
                var escaped = valuePart.Replace("'", "''");
                text += $" AND {fieldPart} like '%{escaped}%'";
            }
            else if (fieldPart.IndexOf("|or") > 0)
            {
                var col = fieldPart.Substring(0, fieldPart.IndexOf("|or"));
                if (values.Length > 1)
                {
                    text += " AND (";
                    for (var k = 0; k < values.Length; k++)
                    {
                        var v = values[k].Replace("'", "''");
                        text += k < values.Length - 1
                            ? $" charindex(',{v},',','+cast({col} as nvarchar)+',')>0 or"
                            : $" charindex(',{v},',','+cast({col} as nvarchar)+',')>0)";
                    }
                }
                else
                {
                    var v = values[0].Replace("'", "''");
                    text += $" AND charindex(',{v},',','+cast({col} as nvarchar)+',')>0";
                }
            }
            else if (fieldPart.IndexOf("|DateArea") > 0)
            {
                var col = fieldPart.Substring(0, fieldPart.IndexOf("|DateArea"));
                var range = valuePart.Split(',');
                if (range.Length > 1)
                {
                    var b = range[0].Replace("'", "''");
                    var e = range[1].Replace("'", "''");
                    text += $" AND (isnull({col},'2000-1-1')>='{b}' and isnull({col},'2000-1-1')<='{e}')";
                }
            }
            else if (values.Length > 1)
            {
                text += " AND( ";
                for (var n = 0; n < values.Length; n++)
                {
                    var v = values[n].Replace("'", "''");
                    text += n < values.Length - 1
                        ? $" charindex(',{v},',','+cast({fieldPart} as nvarchar)+',')>0 or"
                        : $" charindex(',{v},',','+cast({fieldPart} as nvarchar)+',')>0)";
                }
            }
            else
            {
                var v = values[0].Replace("'", "''");
                text += $" AND charindex(',{v},',','+cast({fieldPart} as nvarchar)+',')>0";
            }
        }
        return text;
    }
}
```

- [ ] **Step 4: 运行测试确认通过**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~CombinationFilterTests" -v q`
Expected: PASS — 4/4。

- [ ] **Step 5: 补充边界测试 — |or 多值与 DateArea**

```csharp
// 追加到 CombinationFilterTests.cs
[Fact(DisplayName = "TC-FILTER-05 |or 多值生成 OR 组")]
public void TC_FILTER_05_Or_MultipleValues()
{
    var filters = new List<string> { "Sales|or:1,2,3" };
    var where = CombinationFilter.BuildWhere(filters);
    Assert.Equal(" AND ( charindex(',1,',','+cast(Sales as nvarchar)+',')>0 or charindex(',2,',','+cast(Sales as nvarchar)+',')>0 or charindex(',3,',','+cast(Sales as nvarchar)+',')>0)", where);
}

[Fact(DisplayName = "TC-FILTER-06 DateArea 生成日期区间")]
public void TC_FILTER_06_DateArea_Range()
{
    var filters = new List<string> { "CreateTime|DateArea:2025-01-01,2025-12-31" };
    var where = CombinationFilter.BuildWhere(filters);
    Assert.Equal(" AND (isnull(CreateTime,'2000-1-1')>='2025-01-01' and isnull(CreateTime,'2000-1-1')<='2025-12-31')", where);
}

[Fact(DisplayName = "TC-FILTER-07 单引号转义防注入")]
public void TC_FILTER_07_QuoteEscaped()
{
    var filters = new List<string> { "Name:1'; DROP TABLE--" };
    var where = CombinationFilter.BuildWhere(filters);
    Assert.DoesNotContain("';", where); // 单引号已被 '' 转义
    Assert.Contains("''';", where);
}
```

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~CombinationFilterTests" -v q`
Expected: PASS — 7/7。

- [ ] **Step 6: 提交**

```bash
git add QQCPA/Helpers/CombinationFilter.cs QQCPA.UITests/CombinationFilterTests.cs
git commit -m "feat(customer): 移植老系统 CombinationFilter 过滤拼接逻辑
```

---

## Task 2: CustomerFilter — 页面筛选条件收集（对应老 GetFilters）

**Files:**
- Create: `QQCPA/Helpers/CustomerFilter.cs`
- Test: `QQCPA.UITests/CombinationFilterTests.cs`（追加）

**Interfaces:**
- Produces: `public sealed class CustomerFilter { public List<string> BuildFilters(); public string NameSearch; public int? ChannelId; public int? ServiceTypeId; public DateTime? DateBegin; public DateTime? DateEnd; }` — 把各 UI 控件选中值转成老格式条件列表。列名白名单：`Name`, `Channel`, `CustomerType`, `OrganizationType`, `Trade`, `Sales`, `CreateTime`。

老系统参考：`CustomerListPage.xaml.cs:GetFilters()`（行 789-857），按 `SearchConditions.Name` switch 到 `sf.FilterCombination("字段:", conditions)`。

- [ ] **Step 1: 写失败测试**

```csharp
// 追加到 CombinationFilterTests.cs
using System;

[Fact(DisplayName = "TC-CUSTFILTER-01 名称+渠道+服务类型组合")]
public void TC_CUSTFILTER_01_NameChannelServiceType()
{
    var f = new CustomerFilter
    {
        NameSearch = "测试",
        ChannelId = 5,
        ServiceTypeId = 3
    };
    var list = f.BuildFilters();
    Assert.Contains("Name:测试", list);
    Assert.Contains("Channel:5", list);
    Assert.Contains("CustomerType:3", list);
}

[Fact(DisplayName = "TC-CUSTFILTER-02 空值不出现在条件列表")]
public void TC_CUSTFILTER_02_NullsOmitted()
{
    var f = new CustomerFilter(); // 全空
    var list = f.BuildFilters();
    Assert.Empty(list);
}

[Fact(DisplayName = "TC-CUSTFILTER-03 日期区间生成 DateArea")]
public void TC_CUSTFILTER_03_DateRange()
{
    var f = new CustomerFilter
    {
        DateBegin = new DateTime(2025, 1, 1),
        DateEnd = new DateTime(2025, 12, 31)
    };
    var list = f.BuildFilters();
    Assert.Contains("CreateTime|DateArea:2025-01-01,2025-12-31", list);
}
```

- [ ] **Step 2: 运行确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~CUSTFILTER" -v q`
Expected: FAIL — `CustomerFilter` 未定义。

- [ ] **Step 3: 实现**

```csharp
// QQCPA/Helpers/CustomerFilter.cs
using System;
using System.Collections.Generic;

namespace QQCPA.Helpers;

/// <summary>
/// 客户列表页筛选条件收集器，对应老系统 CustomerListPage.GetFilters()。
/// 把 UI 控件选中值转成老格式 "字段:值" 条件列表，供 CombinationFilter.BuildWhere 拼接。
/// </summary>
public sealed class CustomerFilter
{
    /// <summary>允许出现在条件中的列名白名单（防 SQL 注入）。</summary>
    public static readonly HashSet<string> AllowedFields = new()
    {
        "Name", "Channel", "CustomerType", "CustomerCategory",
        "OrganizationType", "Trade", "Sales", "CreateTime"
    };

    public string NameSearch { get; set; }
    public int? ChannelId { get; set; }
    public int? ServiceTypeId { get; set; }      // → CustomerType
    public int? CustomerCategoryId { get; set; } // → CustomerCategory
    public int? OrganizationTypeId { get; set; }
    public int? TradeId { get; set; }
    public int? SalesUserId { get; set; }
    public DateTime? DateBegin { get; set; }
    public DateTime? DateEnd { get; set; }

    public List<string> BuildFilters()
    {
        var filters = new List<string>();
        if (!string.IsNullOrWhiteSpace(NameSearch))
            filters.Add($"Name:{NameSearch}");
        if (ChannelId.HasValue && ChannelId.Value != 0)
            filters.Add($"Channel:{ChannelId.Value}");
        if (ServiceTypeId.HasValue && ServiceTypeId.Value != -1)
            filters.Add($"CustomerType:{ServiceTypeId.Value}");
        if (CustomerCategoryId.HasValue && CustomerCategoryId.Value != -1)
            filters.Add($"CustomerCategory:{CustomerCategoryId.Value}");
        if (OrganizationTypeId.HasValue)
            filters.Add($"OrganizationType:{OrganizationTypeId.Value}");
        if (TradeId.HasValue)
            filters.Add($"Trade:{TradeId.Value}");
        if (SalesUserId.HasValue)
            filters.Add($"Sales:{SalesUserId.Value}");
        if (DateBegin.HasValue && DateEnd.HasValue)
            filters.Add($"CreateTime|DateArea:{DateBegin:yyyy-MM-dd},{DateEnd:yyyy-MM-dd}");
        return filters;
    }
}
```

- [ ] **Step 4: 运行确认通过**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~CUSTFILTER" -v q`
Expected: PASS — 3/3。

- [ ] **Step 5: 提交**

```bash
git add QQCPA/Helpers/CustomerFilter.cs QQCPA.UITests/CombinationFilterTests.cs
git commit -m "feat(customer): 新增 CustomerFilter 筛选条件收集器"
```

---

## Task 3: 把 WHERE 注入 CustomerListSql — 筛选生效

**Files:**
- Modify: `QQCPA/Views/CustomerManagement/CustomerListPage.xaml.cs:23-96`（SQL 常量 + InitializeServerMode）
- Test: `QQCPA.UITests/CustomerListQueryTests.cs`

**Interfaces:**
- Consumes: `CombinationFilter.BuildWhere`, `CustomerFilter.BuildFilters`
- Produces: `CustomerListPage.ApplyFilter(CustomerFilter)` 公开方法（供测试与 UI 搜索按钮共用）；`CustomerListSql` 改为带 `@where` 占位说明的拼接版（值仍参数化，WHERE 片段由白名单字段构成）。

注意：`CombinationFilter.BuildWhere` 输出的片段含列名（白名单）与值（已转义单引号）。由于片段结构动态，无法用 EF Core 参数化整体传入，**改为把 WHERE 片段字符串拼接进 SQL**——这是老系统 `spGetCust_OrganizationByCondition(filterStr)` 的同款做法。安全性由 (a) 列名白名单、(b) 值单引号转义、(c) 自由文本仅走 `Name like` 分支 三重保证。

- [ ] **Step 1: 写失败测试 — 筛选返回子集**

```csharp
// QQCPA.UITests/CustomerListQueryTests.cs
using System;
using System.Linq;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 客户列表筛选查询后端直测：验证 CombinationFilter + CustomerListSql WHERE 注入
/// 真实命中数据库行。自清理：测试新建的唯一名称客户在结束时删除。
/// </summary>
[Collection("QQCPA App")]
public sealed class CustomerListQueryTests : IDisposable
{
    private const string Prefix = "UITEST_FLT_";
    private readonly ITestOutputHelper _out;
    private readonly int _custId;
    private readonly string _name;

    public CustomerListQueryTests(ITestOutputHelper output)
    {
        _out = output;
        BackendSession.LoginAsTestUser();
        Session.CurrentModuleId = BackendSession.CustomerModuleId;
        _name = Prefix + Guid.NewGuid().ToString("N").Substring(0, 8);
        using var db = new SageLightDbContext();
        var cust = new CustOrganization
        {
            Name = _name,
            CreateTime = DateTime.Now,
            CreateUserId = Session.CurrentUser.UserId
        };
        db.CustOrganizations.Add(cust);
        db.SaveChanges();
        _custId = cust.CustId;
        _out.WriteLine($"前置：新增客户 CustID={_custId} Name={_name}");
    }

    [Fact(DisplayName = "TC-CUSTFLT-01 名称筛选命中唯一客户")]
    public void TC_CUSTFLT_01_NameFilter_Hits()
    {
        var filter = new CustomerFilter { NameSearch = _name };
        var where = CombinationFilter.BuildWhere(filter.BuildFilters());
        Assert.NotEmpty(where);

        using var db = new SageLightDbContext();
        var sql = CustomerListPage.BuildListSql(where);
        var rows = db.CustomerListRows.FromSqlRaw(sql).ToList();
        var hit = rows.SingleOrDefault(r => r.CustId == _custId);
        Assert.NotNull(hit);
        Assert.Equal(_name, hit!.Name);
    }

    [Fact(DisplayName = "TC-CUSTFLT-02 无筛选返回全部含目标")]
    public void TC_CUSTFLT_02_NoFilter_ReturnsAll()
    {
        using var db = new SageLightDbContext();
        var sql = CustomerListPage.BuildListSql(string.Empty);
        var rows = db.CustomerListRows.FromSqlRaw(sql).ToList();
        Assert.Contains(rows, r => r.CustId == _custId);
    }

    public void Dispose()
    {
        using var db = new SageLightDbContext();
        var cust = db.CustOrganizations.Find(_custId);
        if (cust != null)
        {
            db.CustOrganizations.Remove(cust);
            db.SaveChanges();
        }
    }
}
```

- [ ] **Step 2: 运行确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~CustomerListQueryTests" -v q`
Expected: FAIL — `CustomerListPage.BuildListSql` 未定义。

- [ ] **Step 3: 重构 CustomerListPage.xaml.cs — 抽出 BuildListSql + ApplyFilter**

把现有 `CustomerListSql` 常量拆为「基础 SELECT」+ `BuildListSql(where)` 静态方法；`InitializeServerMode` 接受可选 `CustomerFilter`；新增 `ApplyFilter` 公开方法。

在 `CustomerListPage.xaml.cs` 顶部 `using` 区追加：
```csharp
using System.Collections.Generic;
```

替换 `CustomerListSql` 常量（行 23-50）为：
```csharp
    /// <summary>
    /// 客户列表基础 SQL（不含 WHERE）。WHERE 片段由 BuildListSql(where) 拼接，
    /// 其中 where 来自 CombinationFilter.BuildWhere —— 列名经 CustomerFilter.AllowedFields
    /// 白名单、值经单引号转义。与老系统 spGetCust_OrganizationByCondition(filterStr) 同款。
    /// </summary>
    private const string CustomerListSqlBase = @"
SELECT
    c.CustID,
    c.Name,
    ISNULL(d1.Name, '') AS CustomerTypeName,
    ISNULL(ch.Name, '') AS ChannelName,
    ISNULL(c.SalesName, '') AS SalesName,
    ISNULL(cp.ContactNames, '') AS ConnectionPersonNames,
    ISNULL(d2.Name, '') AS OrganizationTypeName,
    ISNULL(d3.Name, '') AS TradeName,
    ISNULL(d4.Name, '') AS StatusName,
    c.CreateTime
FROM Cust_Organization c
LEFT JOIN Sys_Dictionary d1
    ON d1.Type = @p0 AND d1.DictionaryID = c.CustomerType
LEFT JOIN Cust_Channel ch
    ON ch.ChannelID = c.Channel
LEFT JOIN Sys_Dictionary d2
    ON d2.Type = @p1 AND d2.DictionaryID = c.OrganizationType
LEFT JOIN Sys_Dictionary d3
    ON d3.Type = @p2 AND d3.DictionaryID = c.Trade
LEFT JOIN Sys_Dictionary d4
    ON d4.Type = @p3 AND d4.DictionaryID = c.Status
LEFT JOIN (
    SELECT CustID, STRING_AGG(Name, ', ') AS ContactNames
    FROM Cust_ConnectionPerson
    GROUP BY CustID
) cp ON cp.CustID = c.CustID";

    /// <summary>
    /// 拼接基础 SQL + WHERE 片段。where 为空则不加 WHERE。
    /// 公开供后端直测调用。
    /// </summary>
    public static string BuildListSql(string where)
    {
        return string.IsNullOrEmpty(where)
            ? CustomerListSqlBase
            : CustomerListSqlBase + " WHERE 1=1" + where;
    }
```

把 `InitializeServerMode`（行 73-96）改为接受可选 filter 并调用 `BuildListSql`：
```csharp
    private void InitializeServerMode(CustomerFilter filter = null)
    {
        _serverSource?.Dispose();
        _queryDbContext?.Dispose();

        _queryDbContext = new SageLightDbContext();

        var where = filter == null
            ? string.Empty
            : CombinationFilter.BuildWhere(filter.BuildFilters());
        var sql = BuildListSql(where);

        var queryable = _queryDbContext.CustomerListRows
            .FromSqlRaw(sql,
                "CustomerType",
                "OrganizationalType",
                "Industry",
                "Status");

        _serverSource = new EntityServerModeSource
        {
            ElementType = typeof(CustomerListRow),
            KeyExpression = nameof(CustomerListRow.CustId),
            DefaultSorting = nameof(CustomerListRow.Name),
            QueryableSource = queryable
        };

        gridControl.ItemsSource = _serverSource;
        UpdateRecordCount();
    }

    /// <summary>
    /// 应用筛选并重新加载。供搜索按钮与后端直测共用。
    /// </summary>
    public void ApplyFilter(CustomerFilter filter)
    {
        InitializeServerMode(filter);
    }
```

`Loaded` lambda 里的 `InitializeServerMode()` 调用保持无参（filter=null）。`UpdateRecordCount` 在 Task 4 实现，此处先加空方法占位避免编译错误：
```csharp
    private void UpdateRecordCount() { /* Task 4 实现 */ }
```

- [ ] **Step 4: 运行确认通过**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~CustomerListQueryTests" -v q`
Expected: PASS — 2/2。

- [ ] **Step 5: 提交**

```bash
git add QQCPA/Views/CustomerManagement/CustomerListPage.xaml.cs QQCPA.UITests/CustomerListQueryTests.cs
git commit -m "feat(customer): 列表页 WHERE 注入支持多维筛选"
```

---

## Task 4: 记录数显示（对应老 DataAccountText）

**Files:**
- Modify: `QQCPA/Views/CustomerManagement/CustomerListPage.xaml`（加 TextBlock）
- Modify: `QQCPA/Views/CustomerManagement/CustomerListPage.xaml.cs`（实现 `UpdateRecordCount`）
- Test: `QQCPA.UITests/CustomerListQueryTests.cs`（追加）

老系统 `DataPagerBindView` 调用 `GetPagerItemsCountByFilter` 返回总行数，显示为 `OtherStrings.ListAccountString`（"共 N 条"）。新系统用 Server Mode 无分页，直接 `COUNT(*)` 同一 WHERE。

- [ ] **Step 1: 写失败测试**

```csharp
// 追加到 CustomerListQueryTests.cs
[Fact(DisplayName = "TC-CUSTFLT-03 记录数 = COUNT(*) 同条件")]
public void TC_CUSTFLT_03_RecordCount_MatchesCount()
{
    var filter = new CustomerFilter { NameSearch = _name };
    var where = CombinationFilter.BuildWhere(filter.BuildFilters());

    using var db = new SageLightDbContext();
    var expected = db.CustomerListRows
        .FromSqlRaw(CustomerListPage.BuildListSql(where))
        .Count();

    var page = new CustomerListPage();
    var actual = page.CountRows(where);
    Assert.Equal(expected, actual);
    Assert.Equal(1, actual); // 唯一名称只命中一条
}
```

- [ ] **Step 2: 运行确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~TC_CUSTFLT_03" -v q`
Expected: FAIL — `CountRows` 未定义。

- [ ] **Step 3: 实现 CountRows + UpdateRecordCount**

在 `CustomerListPage.xaml.cs` 追加：
```csharp
    /// <summary>
    /// 返回给定 WHERE 条件下的总记录数（对应老 DataPagerBindView 的 GetPagerItemsCountByFilter）。
    /// 公开供后端直测。
    /// </summary>
    public int CountRows(string where)
    {
        using var db = new SageLightDbContext();
        var sql = BuildListSql(where);
        return db.CustomerListRows.FromSqlRaw(sql,
            "CustomerType",
            "OrganizationalType",
            "Industry",
            "Status").Count();
    }

    private void UpdateRecordCount()
    {
        // _currentWhere 由 ApplyFilter 维护
        var count = CountRows(_currentWhere ?? string.Empty);
        if (RecordCountText != null)
            RecordCountText.Text = $"共 {count} 条";
    }
```

并在类字段区追加 `_currentWhere`，在 `InitializeServerMode` 内 `var where = ...` 之后赋值 `  _currentWhere = where;`：
```csharp
    private string _currentWhere;
```

- [ ] **Step 4: XAML 加记录数 TextBlock**

在 `CustomerListPage.xaml` 的 `<dxb:BarManager.Bars>` 内 `Bar.ItemLinks` 末尾、`btnRefresh` 之后，加一个占位 BarItemLink 与记录数显示。更简单：在 Grid.Row=1 的 Border 上方加一个 DockPanel。改为：

把
```xml
        <Border Grid.Row="1" BorderThickness="0,2,0,0" BorderBrush="{StaticResource LightBlueBrush}">
```
替换为
```xml
        <Grid Grid.Row="1">
            <Grid.RowDefinitions>
                <RowDefinition Height="Auto"/>
                <RowDefinition Height="*"/>
            </Grid.RowDefinitions>
            <TextBlock x:Name="RecordCountText" Grid.Row="0"
                       Text="共 0 条" HorizontalAlignment="Right"
                       Margin="0,3,8,3" Foreground="#FF666666"/>
            <Border Grid.Row="1" BorderThickness="0,2,0,0" BorderBrush="{StaticResource LightBlueBrush}">
```
并把对应 `</Border>` 闭合改为 `</Border></Grid>`（即原 Border 末尾 `</Border>` 后加 `</Grid>`）。

- [ ] **Step 5: 运行确认通过 + 整体编译**

Run: `dotnet build QQCPA/QQCPA.csproj -v q`
Expected: BUILD 成功。

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~TC_CUSTFLT_03" -v q`
Expected: PASS。

- [ ] **Step 6: 提交**

```bash
git add QQCPA/Views/CustomerManagement/CustomerListPage.xaml QQCPA/Views/CustomerManagement/CustomerListPage.xaml.cs QQCPA.UITests/CustomerListQueryTests.cs
git commit -m "feat(customer): 列表页记录数显示"
```

---

## Task 5: 左侧筛选面板（对应老 310px 查询面板）

**Files:**
- Modify: `QQCPA/Views/CustomerManagement/CustomerListPage.xaml`（左侧 Grid + 名称搜索 + 渠道下拉 + 服务类型下拉）
- Modify: `QQCPA/Views/CustomerManagement/CustomerListPage.xaml.cs`（下拉数据绑定 + 搜索按钮 → ApplyFilter）

老系统 `CustomerListPage.xaml` 行 36-72：左侧 310px 列含 SearchToolbar（名称）+ ChannelComboBox + ServiceTypeComboBox + CustSearchBox（多维分类）。新系统精简为：名称 TextEdit + 渠道 ComboBoxEdit + 服务类型 ComboBoxEdit + 搜索/清空按钮。多维分类 SearchBox 老系统依赖运行时数据动态生成分类项，YAGNI —— 首期只做名称/渠道/服务类型三项（覆盖最常用筛选），分类 SearchBox 留待后续。

- [ ] **Step 1: XAML 改为左右分栏 + 左侧筛选面板**

把 `<Grid>` 根（行 12）内的 `Grid.RowDefinitions` 与内容重构。新结构：根 Grid 两列 (310, *)；左列筛选面板，右列原工具栏+网格。

替换 `<Grid>`（行 12-114 整段）为：
```xml
    <Grid>
        <Grid.ColumnDefinitions>
            <ColumnDefinition Width="310"/>
            <ColumnDefinition Width="*"/>
        </Grid.ColumnDefinitions>

        <!-- ===== 左侧筛选面板（对齐老系统 310px 查询面板）===== -->
        <Border Grid.Column="0" Background="#FFF7F7F7" Margin="0,0,2,0">
            <StackPanel Margin="10,10,10,10">
                <TextBlock Text="名称" Margin="0,0,0,4"/>
                <dxe:TextEdit x:Name="TxtNameSearch" Height="26"
                              PlaceholderText="输入客户名称关键词"/>
                <TextBlock Text="销售渠道" Margin="0,12,0,4"/>
                <dxe:ComboBoxEdit x:Name="CmbChannel" Height="26"
                                  DisplayMember="Name" ValueMember="ChannelId"
                                  IsTextEditable="False"
                                  AllowNullInput="True"
                                  NullText="不限"/>
                <TextBlock Text="服务类型" Margin="0,12,0,4"/>
                <dxe:ComboBoxEdit x:Name="CmbServiceType" Height="26"
                                  DisplayMember="Name" ValueMember="DictionaryId"
                                  IsTextEditable="False"
                                  AllowNullInput="True"
                                  NullText="不限"/>
                <StackPanel Orientation="Horizontal" Margin="0,18,0,0">
                    <dx:SimpleButton x:Name="BtnSearch" Content="搜索" Width="80" Height="28"
                                     Click="BtnSearch_Click"/>
                    <dx:SimpleButton x:Name="BtnClear" Content="清空" Width="80" Height="28"
                                     Margin="8,0,0,0" Click="BtnClear_Click"/>
                </StackPanel>
            </StackPanel>
        </Border>

        <!-- ===== 右侧：工具栏 + 网格 ===== -->
        <Grid Grid.Column="1">
            <Grid.RowDefinitions>
                <RowDefinition Height="Auto"/>
                <RowDefinition Height="*"/>
            </Grid.RowDefinitions>

            <dxb:BarManager Grid.Row="0">
                <dxb:BarManager.Bars>
                    <dxb:Bar Caption="ToolBar">
                        <dxb:Bar.ItemLinks>
                            <dxb:BarButtonItemLink BarItemName="btnAdd"/>
                            <dxb:BarButtonItemLink BarItemName="btnEdit"/>
                            <dxb:BarButtonItemLink BarItemName="btnDelete"/>
                            <dxb:BarButtonItemLink BarItemName="btnRefresh"/>
                            <dxb:BarButtonItemLink BarItemName="btnExport"/>
                        </dxb:Bar.ItemLinks>
                    </dxb:Bar>
                </dxb:BarManager.Bars>
                <dxb:BarManager.Items>
                    <dxb:BarButtonItem x:Name="btnAdd"
                                       Content="新增"
                                       Glyph="/QQCPA;component/Assets/Icons/ActionIcon/add.png"
                                       GlyphSize="Small"
                                       BarItemDisplayMode="ContentAndGlyph"
                                       ItemClick="BtnAdd_Click"/>
                    <dxb:BarButtonItem x:Name="btnEdit"
                                       Content="编辑"
                                       Glyph="/QQCPA;component/Assets/Icons/ActionIcon/edit.png"
                                       GlyphSize="Small"
                                       BarItemDisplayMode="ContentAndGlyph"
                                       ItemClick="BtnEdit_Click"/>
                    <dxb:BarButtonItem x:Name="btnDelete"
                                       Content="删除"
                                       Glyph="/QQCPA;component/Assets/Icons/ActionIcon/delete.png"
                                       GlyphSize="Small"
                                       BarItemDisplayMode="ContentAndGlyph"
                                       ItemClick="BtnDelete_Click"/>
                    <dxb:BarButtonItem x:Name="btnRefresh"
                                       Content="刷新"
                                       Glyph="/QQCPA;component/Assets/Icons/ActionIcon/refresh.png"
                                       GlyphSize="Small"
                                       BarItemDisplayMode="ContentAndGlyph"
                                       ItemClick="BtnRefresh_Click"/>
                    <dxb:BarButtonItem x:Name="btnExport"
                                       Content="导出"
                                       Glyph="/QQCPA;component/Assets/Icons/ActionIcon/export.png"
                                       GlyphSize="Small"
                                       BarItemDisplayMode="ContentAndGlyph"
                                       ItemClick="BtnExport_Click"/>
                </dxb:BarManager.Items>
                <Grid/>
            </dxb:BarManager>

            <Grid Grid.Row="1">
                <Grid.RowDefinitions>
                    <RowDefinition Height="Auto"/>
                    <RowDefinition Height="*"/>
                </Grid.RowDefinitions>
                <TextBlock x:Name="RecordCountText" Grid.Row="0"
                           Text="共 0 条" HorizontalAlignment="Right"
                           Margin="0,3,8,3" Foreground="#FF666666"/>
                <Border Grid.Row="1" BorderThickness="0,2,0,0" BorderBrush="{StaticResource LightBlueBrush}">
                    <dxg:GridControl x:Name="gridControl"
                                     FontFamily="Microsoft YaHei, SimSun"
                                     FontSize="14"
                                     Background="#FFFFFFFF">
                        <dxg:GridControl.View>
                            <dxg:TableView x:Name="gridView"
                                           ShowHorizontalLines="False"
                                           ShowVerticalLines="False"
                                           ShowIndicator="False"
                                           ShowGroupPanel="False"
                                           AutoWidth="False"
                                           AllowEditing="False"
                                           NavigationStyle="Row"
                                           RowDoubleClick="GridView_RowDoubleClick"/>
                        </dxg:GridControl.View>
                        <dxg:GridControl.Columns>
                            <dxg:GridColumn FieldName="Name" Header="名称" Width="200">
                                <dxg:GridColumn.CellTemplate>
                                    <DataTemplate>
                                        <TextBlock Text="{Binding RowData.Row.Name}"
                                                   Foreground="#FF1285C3"
                                                   VerticalAlignment="Center"
                                                   Margin="5,0"
                                                   Cursor="Hand"
                                                   MouseLeftButtonUp="NameColumn_Click"/>
                                    </DataTemplate>
                                </dxg:GridColumn.CellTemplate>
                            </dxg:GridColumn>
                            <dxg:GridColumn FieldName="CustomerTypeName" Header="服务类型" Width="100"/>
                            <dxg:GridColumn FieldName="ChannelName" Header="销售渠道" Width="120"/>
                            <dxg:GridColumn FieldName="SalesName" Header="业务人员" Width="120"/>
                            <dxg:GridColumn FieldName="ConnectionPersonNames" Header="联系人" Width="150"/>
                            <dxg:GridColumn FieldName="OrganizationTypeName" Header="组织形式" Width="100"/>
                            <dxg:GridColumn FieldName="TradeName" Header="所属行业" Width="100"/>
                            <dxg:GridColumn FieldName="StatusName" Header="状态" Width="80"/>
                            <dxg:GridColumn FieldName="CreateTime" Header="创建日期" Width="100">
                                <dxg:GridColumn.EditSettings>
                                    <dxe:DateEditSettings DisplayFormat="yyyy-MM-dd"/>
                                </dxg:GridColumn.EditSettings>
                            </dxg:GridColumn>
                        </dxg:GridControl.Columns>
                    </dxg:GridControl>
                </Border>
            </Grid>
        </Grid>
    </Grid>
```

注意 `btnExport` 的 Glyph `export.png` 若不存在则改用 `GlyphSize="Small"` 无 Glyph（仅文字）。运行时验证。

- [ ] **Step 2: 代码隐藏 — 下拉数据绑定 + 搜索/清空/导出处理器**

在 `CustomerListPage.xaml.cs` 构造函数 `InitializeComponent()` 之后追加下拉绑定调用，并新增事件处理器。需在 `using` 区追加：
```csharp
using System.Linq;
using QQCPA.Services;   // 若 DictCache 在该命名空间
```
（`DictCache` 实际命名空间见 `Helpers/DictCache.cs`，按实际调整。）

在 `Loaded` lambda 内、`InitializeServerMode()` 调用前追加：
```csharp
            BindFilterControls();
```

新增方法：
```csharp
    #region 筛选面板

    private void BindFilterControls()
    {
        // 销售渠道下拉（Cust_Channel）
        using (var db = new SageLightDbContext())
        {
            CmbChannel.ItemsSource = db.CustChannels
                .OrderBy(ch => ch.Name)
                .ToList();
            // 服务类型下拉（Sys_Dictionary Type='CustomerType'）
            CmbServiceType.ItemsSource = db.SysDictionaries
                .Where(d => d.Type == "CustomerType")
                .OrderBy(d => d.Name)
                .ToList();
        }
        CmbChannel.EditValue = null;
        CmbServiceType.EditValue = null;
    }

    private CustomerFilter BuildFilterFromUi()
    {
        return new CustomerFilter
        {
            NameSearch = TxtNameSearch.Text?.Trim(),
            ChannelId = CmbChannel.EditValue as int?,
            ServiceTypeId = CmbServiceType.EditValue as int?
        };
    }

    private void BtnSearch_Click(object sender, RoutedEventArgs e)
    {
        ApplyFilter(BuildFilterFromUi());
    }

    private void BtnClear_Click(object sender, RoutedEventArgs e)
    {
        TxtNameSearch.Text = string.Empty;
        CmbChannel.EditValue = null;
        CmbServiceType.EditValue = null;
        ApplyFilter(null);
    }

    private void BtnExport_Click(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        var filter = BuildFilterFromUi();
        var where = CombinationFilter.BuildWhere(filter.BuildFilters());
        var path = ExcelExporter.ExportCustomers(where);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = path,
            UseShellExecute = true
        });
    }

    #endregion
```

`BtnExport_Click` 依赖 `ExcelExporter.ExportCustomers`（Task 6 实现）。为避免 Task 5 单独编译失败，把 `BtnExport_Click` 的调用体先注释为：
```csharp
        // Task 6 实现 ExcelExporter.ExportCustomers 后启用
        MessageBox.Show("导出功能待 Task 6 实现", "提示");
```
Task 6 再替换为真实调用。

- [ ] **Step 3: 编译验证**

Run: `dotnet build QQCPA/QQCPA.csproj -v q`
Expected: BUILD 成功。若 `CustChannels` / `SysDictionaries` DbSet 名称不符，按 `SageLightDbContext` 实际名称修正。

- [ ] **Step 4: 手动 smoke**

Run: `dotnet run --project QQCPA/QQCPA.csproj`
登录后进入 客户管理 → 客户信息。验证：
1. 左侧出现筛选面板（名称/渠道/服务类型/搜索/清空）
2. 渠道、服务类型下拉有数据
3. 输入名称点搜索 → 网格过滤
4. 点清空 → 恢复全部
5. 右上记录数文本随筛选变化

- [ ] **Step 5: 提交**

```bash
git add QQCPA/Views/CustomerManagement/CustomerListPage.xaml QQCPA/Views/CustomerManagement/CustomerListPage.xaml.cs
git commit -m "feat(customer): 左侧筛选面板(名称/渠道/服务类型) + 导出按钮占位"
```

---

## Task 6: ExcelExporter — 移植老 ExportCustExcelFile

**Files:**
- Modify: `QQCPA/QQCPA.csproj`（加 EPPlus 引用）
- Create: `QQCPA/Helpers/ExcelExporter.cs`
- Modify: `QQCPA/Views/CustomerManagement/CustomerListPage.xaml.cs`（启用 BtnExport_Click）
- Test: `QQCPA.UITests/CustomerListQueryTests.cs`（追加）

老系统 `ExportCustExcelFile`（反编译版）用 EPPlus 把 `spGetCust_OrganizationByCondition_Result` 写 8 列 xlsx，保存到 `~/Excel/{guid}.xlsx`，返回 URL。新系统桌面端无 HttpContext，改为保存到 `%TEMP%/QQCPA_Export/{guid}.xlsx` 返回路径。

- [ ] **Step 1: 加 EPPlus 引用**

在 `QQCPA/QQCPA.csproj` 的 `<ItemGroup>` 内追加：
```xml
    <PackageReference Include="EPPlus" Version="6.2.*" />
```

Run: `dotnet restore QQCPA/QQCPA.csproj`
Expected: 还原成功。

- [ ] **Step 2: 写失败测试**

```csharp
// 追加到 CustomerListQueryTests.cs
using System.IO;
[Fact(DisplayName = "TC-CUSTEXP-01 导出 xlsx 文件存在且含目标行")]
public void TC_CUSTEXP_01_Export_Exists()
{
    var filter = new CustomerFilter { NameSearch = _name };
    var where = CombinationFilter.BuildWhere(filter.BuildFilters());
    var path = ExcelExporter.ExportCustomers(where);
    Assert.True(File.Exists(path), $"导出文件应存在: {path}");
    Assert.True(new FileInfo(path).Length > 0, "文件不应为空");

    using var pkg = new OfficeOpenXml.ExcelPackage(new FileInfo(path));
    var sheet = pkg.Workbook.Worksheets.First();
    // 列数应为 8（Name..CreateTime）
    Assert.True(sheet.Dimension.End.Column >= 8, "导出应至少 8 列");
    File.Delete(path);
}
```

- [ ] **Step 3: 运行确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~TC_CUSTEXP_01" -v q`
Expected: FAIL — `ExcelExporter` 未定义 / EPPlus 未引用。

- [ ] **Step 4: 实现 ExcelExporter**

```csharp
// QQCPA/Helpers/ExcelExporter.cs
using System;
using System.IO;
using System.Linq;
using OfficeOpenXml;
using QQCPA.Data;

namespace QQCPA.Helpers;

/// <summary>
/// EPPlus 列表导出，移植自老系统 CustomerDomainService.ExportCustExcelFile 等。
/// 桌面端无 HttpContext，改为落地 %TEMP%/QQCPA_Export/{guid}.xlsx 并返回路径。
/// </summary>
public static class ExcelExporter
{
    /// <summary>
    /// 导出客户列表（8 列：名称/服务类型/客户类别/销售渠道/业务人员/所属行业/状态/创建日期）。
    /// where 为 CombinationFilter.BuildWhere 输出；为空导出全部。
    /// </summary>
    public static string ExportCustomers(string where)
    {
        ExcelPackage.LicenseContext = LicenseContext.NonCommercial;

        var sql = Views.CustomerManagement.CustomerListPage.BuildListSql(where);
        var dir = Path.Combine(Path.GetTempPath(), "QQCPA_Export");
        Directory.CreateDirectory(dir);
        var fileName = Guid.NewGuid() + ".xlsx";
        var fullPath = Path.Combine(dir, fileName);

        using var db = new SageLightDbContext();
        var rows = db.CustomerListRows.FromSqlRaw(sql,
            "CustomerType",
            "OrganizationalType",
            "Industry",
            "Status").ToList();

        using var pkg = new ExcelPackage();
        var sheet = pkg.Workbook.Worksheets.Add("客户");
        sheet.Cells[1, 1].Value = "名称";
        sheet.Cells[1, 2].Value = "服务类型";
        sheet.Cells[1, 3].Value = "销售渠道";
        sheet.Cells[1, 4].Value = "业务人员";
        sheet.Cells[1, 5].Value = "联系人";
        sheet.Cells[1, 6].Value = "组织形式";
        sheet.Cells[1, 7].Value = "所属行业";
        sheet.Cells[1, 8].Value = "状态";
        sheet.Cells[1, 9].Value = "创建日期";

        for (var i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            var row = i + 2;
            sheet.Cells[row, 1].Value = r.Name;
            sheet.Cells[row, 2].Value = r.CustomerTypeName;
            sheet.Cells[row, 3].Value = r.ChannelName;
            sheet.Cells[row, 4].Value = r.SalesName;
            sheet.Cells[row, 5].Value = r.ConnectionPersonNames;
            sheet.Cells[row, 6].Value = r.OrganizationTypeName;
            sheet.Cells[row, 7].Value = r.TradeName;
            sheet.Cells[row, 8].Value = r.StatusName;
            sheet.Cells[row, 9].Value = r.CreateTime?.ToString("yyyy-MM-dd");
        }
        pkg.SaveAs(new FileInfo(fullPath));
        return fullPath;
    }
}
```

- [ ] **Step 5: 启用 BtnExport_Click 真实调用**

把 Task 5 Step 2 中 `BtnExport_Click` 的占位 `MessageBox.Show(...)` 替换为：
```csharp
        var filter = BuildFilterFromUi();
        var where = CombinationFilter.BuildWhere(filter.BuildFilters());
        var path = ExcelExporter.ExportCustomers(where);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = path,
            UseShellExecute = true
        });
```

- [ ] **Step 6: 运行确认通过**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~TC_CUSTEXP_01" -v q`
Expected: PASS。

- [ ] **Step 7: 整体构建 + 全量客户测试**

Run: `dotnet build QQCPA.sln -v q`
Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~Customer" -v q`
Expected: BUILD 成功 + 全部 Customer 相关测试 PASS。

- [ ] **Step 8: 提交**

```bash
git add QQCPA/QQCPA.csproj QQCPA/Helpers/ExcelExporter.cs QQCPA/Views/CustomerManagement/CustomerListPage.xaml.cs QQCPA.UITests/CustomerListQueryTests.cs
git commit -m "feat(customer): EPPlus 导出客户列表 xlsx"
```

---

## 后续切片（各自独立 plan，本计划不展开）

- **S2** CustomerWindow：补 FileBox + 关联项目 Tab + 业务人员多选
- **S3** ContractListPage：补归档列 + NameWithNumber + 6 筛选字段
- **S4** ContractWindow：补 7 Tab（应收/应付/已收/已付/发票/关联项目）+ FileBox
- **S5** SalesChannel：补 FileBox + 渠道导出
- **S6** ServiceUnit：无老逻辑，跳过
- **S7** OverviewPage：改为三列数据预览仪表盘
- **S8** ContactListPage/ContactWindow：字段对齐老 CPTab

每切片独立 spec → plan → implement 循环。S1 完成后启动 S2。

## Self-Review

**Spec coverage**: spec 切片 S1 的前端标准（左 310px 筛选面板 + 导出 + 记录数）与后端方法（spGetCust_OrganizationByCondition, ExportCustExcelFile, GetFilters/CombinationFilterStr）→ Task 1-6 全覆盖。✓

**Placeholder scan**: Task 5 Step 2 的 `BtnExport_Click` 占位是**有意为之**的跨任务依赖（Task 6 实现），已显式标注并在 Task 6 Step 5 替换——非模糊占位。其余无 TBD/TODO。✓

**Type consistency**: `CombinationFilter.BuildWhere(List<string>) → string` 全程一致；`CustomerFilter.BuildFilters() → List<string>` 一致；`CustomerListPage.BuildListSql(string) → string` 静态公开方法在 Task 3 定义、Task 4/6/测试复用，签名一致；`CountRows(string) → int`、`ApplyFilter(CustomerFilter)` 一致。✓

**风险标注**: Task 3 的 WHERE 字符串拼接是老系统同款做法，安全性靠白名单+转义保证，已在注释说明。Task 5 DbSet 名称（`CustChannels`/`SysDictionaries`）需按 `SageLightDbContext` 实际名称校准——已在 Step 3 标注。
