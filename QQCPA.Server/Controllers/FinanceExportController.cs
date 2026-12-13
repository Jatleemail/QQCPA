using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using QQCPA.Server.Features.UC014_ProjectFinanceSummary;
using QQCPA.Server.Services.Auth;

namespace QQCPA.Server.Controllers;

/// <summary>财务 CSV 导出（当前筛选结果，UTF-8 BOM）。</summary>
[Authorize]
public sealed class FinanceExportController : Controller
{
    private readonly ProjectFinanceSummaryQuery _summaryQuery;
    private readonly PermissionService _permissions;

    public FinanceExportController(ProjectFinanceSummaryQuery summaryQuery, PermissionService permissions)
    {
        _summaryQuery = summaryQuery;
        _permissions = permissions;
    }

    [HttpGet("/finance/export/project-summary")]
    public async Task<IActionResult> ProjectSummary(
        [FromQuery] string? keyword,
        [FromQuery] byte? institutionId,
        [FromQuery] int? serviceTypeId,
        [FromQuery] string? annuals,
        [FromQuery] int? status,
        [FromQuery] int? salesUserId,
        [FromQuery] int? pmUserId,
        [FromQuery] int? channelId,
        [FromQuery] DateTime? beginFrom,
        [FromQuery] DateTime? beginTo,
        [FromQuery] int? hasCollection,
        [FromQuery] int? performance)
    {
        var request = new ProjectFinanceSummaryRequest(
            keyword,
            institutionId,
            serviceTypeId,
            string.IsNullOrWhiteSpace(annuals)
                ? Array.Empty<string>()
                : annuals.Split(',', StringSplitOptions.RemoveEmptyEntries),
            status,
            salesUserId,
            pmUserId,
            channelId,
            beginFrom,
            beginTo,
            hasCollection,
            performance,
            Skip: 0,
            Take: 100);

        var rows = await _summaryQuery.ExportAsync(request, _permissions);

        var csv = new StringBuilder();
        csv.AppendLine("项目编号,项目名称,年度,应收金额,已收金额,未收金额,收款结算,应付金额,已付金额,未付金额,付款结算,绩效");
        foreach (var row in rows)
        {
            csv.AppendLine(string.Join(",",
                Escape(row.ProjectNumber),
                Escape(row.Name),
                Escape(row.Annual),
                row.AccountReceiveable.ToString("F2"),
                row.HasAmount.ToString("F2"),
                row.NotHasAmount.ToString("F2"),
                row.RecivedBalanceAmount.ToString("F2"),
                row.Payable.ToString("F2"),
                row.HasPayable.ToString("F2"),
                row.NotPayable.ToString("F2"),
                row.PayableBalanceAmount.ToString("F2"),
                row.IsPerformance ? "是" : "否"));
        }

        var bytes = Encoding.UTF8.GetPreamble()
            .Concat(Encoding.UTF8.GetBytes(csv.ToString()))
            .ToArray();
        return File(bytes, "text/csv; charset=utf-8",
            $"项目财务汇总_{DateTime.Now:yyyyMMdd}.csv");
    }

    private static string Escape(string? value)
    {
        var text = value ?? string.Empty;
        return text.Contains('"') || text.Contains(',') || text.Contains('\n')
            ? "\"" + text.Replace("\"", "\"\"") + "\""
            : text;
    }
}
