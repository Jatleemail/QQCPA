using System.Linq;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// 发票冲销后端直测：EF 模型映射与状态字典冒烟。
/// 后续任务在此类上扩展冲销流程 / 额度校验 / 红冲发票回写等用例。
/// </summary>
[Collection("QQCPA App")]
public sealed class InvoiceReversalServiceTests
{
    public InvoiceReversalServiceTests()
    {
        TestConfigBootstrap.Ensure();
        BackendSession.LoginAsTestUser();
    }

    [Fact(DisplayName = "TC-REV-00 字典与映射冒烟")]
    public void Model_And_Dictionary_Smoke()
    {
        using var db = new SageLightDbContext();
        var dict = InvoiceStatusService.Load(db).Single(d => d.DictionaryId == InvoiceStatusService.Reversed);
        Assert.Equal("已冲销", dict.Name);
        Assert.Empty(db.FinaInvoiceReversals.AsNoTracking().Where(r => r.Title == "UITEST_NO_SUCH"));
    }
}
