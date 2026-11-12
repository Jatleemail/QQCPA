using System.Linq;
using QQCPA.Data;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// 发票状态字典来源：Sys_Dictionary(TableName='Fina_InvoiceState', Type='Fina_Invoice')。
/// 历史实现误查 TableName='Fina_Invoice' + Type='Status'，导致下拉为空、列表状态名为空。
/// </summary>
public sealed class InvoiceStatusServiceTests
{
    public InvoiceStatusServiceTests() => TestConfigBootstrap.Ensure();

    [Fact(DisplayName = "TC-INVSTATE-01 发票状态取自 Fina_InvoiceState 字典")]
    public void Load_ReturnsInvoiceStateDictionary()
    {
        using var db = new SageLightDbContext();

        var states = InvoiceStatusService.Load(db);

        Assert.Equal(6, states.Count);
        Assert.All(states, s => Assert.Equal("Fina_InvoiceState", s.TableName));
        Assert.All(states, s => Assert.Equal("Fina_Invoice", s.Type));
        Assert.Contains(states, s => s.DictionaryId == 249 && s.Name == "发票申请");
        Assert.Contains(states, s => s.DictionaryId == 263 && s.Name == "发票作废");
        Assert.Contains(states, s => s.DictionaryId == InvoiceStatusService.Reversed && s.Name == "已冲销");
        Assert.Equal(
            new short[] { 249, 250, 251, 252, 263, 276 },
            states.Select(s => s.DictionaryId).ToArray());
    }
}
