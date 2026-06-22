using System;
using System.Collections.Generic;
using QQCPA.Helpers;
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
        // 单引号已被 '' 转义：1' → 1''，SQL 字符串字面量不会被提前闭合
        Assert.Contains("1''; DROP TABLE--", where);
        // 不应出现未转义的闭合模式 "'%" 后紧跟 ";"（即 '%1'; 这种注入形态）
        Assert.DoesNotContain("'%1';", where);
    }
}

public class CustomerFilterTests
{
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
        var f = new CustomerFilter();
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
}
