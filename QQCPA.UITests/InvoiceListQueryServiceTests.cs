using System.Linq;
using QQCPA.Data;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// 发票列表 SQL 的状态名必须来自 Fina_InvoiceState 字典。
/// 旧 SQL 的 ds join 多加了 TableName='Fina_Invoice' + Type='Status'，状态名恒为空。
/// </summary>
public sealed class InvoiceListQueryServiceTests
{
    public InvoiceListQueryServiceTests() => TestConfigBootstrap.Ensure();

    [Fact(DisplayName = "TC-INVLIST-01 发票列表按状态字典返回状态名")]
    public void Query_ReturnsStatusNameFromInvoiceStateDictionary()
    {
        using var db = new SageLightDbContext();

        var row = InvoiceListQueryService.Query(db, currentUserId: 0)
            .Where(r => r.Status == InvoiceStatusService.Apply)
            .Take(1)
            .ToList()
            .SingleOrDefault();

        Assert.NotNull(row);
        Assert.Equal("发票申请", row!.StatusName);
    }
}
