using System;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

public sealed class ReportFlowSummaryTests
{
    [Fact(DisplayName = "TC-RPTFLOW-SUM-01 各类流程状态文本")]
    public void FlowText_Cases()
    {
        Assert.Equal("历史数据", ReportFlowService.BuildFlowText(false, false, false, null, null));
        Assert.Equal("未启动", ReportFlowService.BuildFlowText(true, false, false, null, null));
        Assert.Equal("进行 · 报告发起",
            ReportFlowService.BuildFlowText(true, true, true, "进行", "报告发起"));
        Assert.Equal("已结束",
            ReportFlowService.BuildFlowText(true, true, false, "完成", "报告归档"));
        Assert.Equal("审核", ReportFlowService.BuildFlowText(true, true, true, "审核", null));
    }

    [Fact(DisplayName = "TC-RPTFLOW-SUM-02 修改汇总文本最多两项 + 省略")]
    public void ModifySummary_Cases()
    {
        var signs = new[]
        {
            new ReportFlowService.SignFlowRow
            {
                SignReportId = 1, StatusText = "完成 · 修改报告归档",
                CurrentNodeName = "修改报告归档", SummaryText = "1:完成 · 修改报告归档"
            },
            new ReportFlowService.SignFlowRow
            {
                SignReportId = 2, StatusText = "进行 · 修改审核",
                CurrentNodeName = "修改审核", SummaryText = "2:进行 · 修改审核"
            },
            new ReportFlowService.SignFlowRow
            {
                SignReportId = 3, StatusText = "未启动",
                CurrentNodeName = "", SummaryText = "3:未启动"
            }
        };
        Assert.Equal("1:完成 · 修改报告归档；2:进行 · 修改审核；…等3次",
            ReportFlowService.BuildModificationSummary(signs));
        Assert.Equal("", ReportFlowService.BuildModificationSummary(Array.Empty<ReportFlowService.SignFlowRow>()));
    }
}
