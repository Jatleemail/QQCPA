using System;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Views.CustomerManagement;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 合同列表筛选查询后端直测：验证 ContractFilter + ContractListPage.BuildListSql WHERE 注入
/// 命中数据库，且 SELECT 含 NameWithNumber / IsReturn 列。自清理。
/// </summary>
[Collection("QQCPA App")]
public sealed class ContractListQueryTests : IDisposable
{
    private const string Prefix = "UITEST_CONFLT_";
    private readonly ITestOutputHelper _out;
    private readonly int _contractId;
    private readonly string _name;

    public ContractListQueryTests(ITestOutputHelper output)
    {
        _out = output;
        TestConfigBootstrap.Ensure();
        BackendSession.LoginAsTestUser();
        Session.CurrentModuleId = BackendSession.ContractModuleId;
        _name = Prefix + Guid.NewGuid().ToString("N").Substring(0, 8);
        using var db = new SageLightDbContext();
        // 取一个真实机构 ID（InstitutionID 列 NOT NULL）
        var inst = db.SysInstitutions.OrderBy(i => i.InstitutionId).FirstOrDefault()
            ?? throw new InvalidOperationException("测试库无机构记录，无法构造合同");
        var c = new ContractBaseInfo
        {
            Name = _name,
            ContractNumber = "CNT-" + _name,
            InstitutionId = inst.InstitutionId.ToString(),
            InstitutionName = inst.Name,
            Status = 0,
            CreateTime = DateTime.Now,
            CreateUserId = Session.CurrentUser!.UserId
        };
        db.ContractBaseInfos.Add(c);
        db.SaveChanges();
        _contractId = c.ContractId;
        _out.WriteLine($"前置：新增合同 ContractID={_contractId} Name={_name}");
    }

    [Fact(DisplayName = "TC-CONFLT-01 关键字筛选命中并含 NameWithNumber/IsReturn 列")]
    public void TC_CONFLT_01_KeywordFilter_HitsWithCompositeColumn()
    {
        var filter = new ContractFilter { Keyword = _name };
        var where = CombinationFilter.BuildWhere(filter.BuildFilters());
        var kwWhere = filter.BuildKeywordWhere();
        Assert.NotEmpty(kwWhere);

        using var db = new SageLightDbContext();
        var sql = ContractListPage.BuildListSql(where, kwWhere);
        var uid = Session.CurrentUser!.UserId;
        var rows = db.ContractListRows.FromSqlRaw(sql, uid, uid.ToString()).ToList();
        var hit = rows.SingleOrDefault(r => r.ContractId == _contractId);
        Assert.NotNull(hit);
        Assert.Equal("CNT-" + _name, hit!.ContractNumber);
        Assert.Equal(_name, hit.Name);
        _out.WriteLine($"NameWithNumber={hit.NameWithNumber} ContractNumber={hit.ContractNumber}");
        // NameWithNumber 复合列：名称 + ' (' + 编号 + ')'
        Assert.Contains(_name, hit.NameWithNumber);
        Assert.Contains(hit.ContractNumber ?? "", hit.NameWithNumber);
        // IsReturn 默认 false
        Assert.False(hit.IsReturn);
    }

    [Fact(DisplayName = "TC-CONFLT-02 无筛选返回全部含目标")]
    public void TC_CONFLT_02_NoFilter_ReturnsAll()
    {
        using var db = new SageLightDbContext();
        var sql = ContractListPage.BuildListSql(string.Empty, string.Empty);
        var uid = Session.CurrentUser!.UserId;
        var rows = db.ContractListRows.FromSqlRaw(sql, uid, uid.ToString()).ToList();
        Assert.Contains(rows, r => r.ContractId == _contractId);
    }

    public void Dispose()
    {
        using var db = new SageLightDbContext();
        var c = db.ContractBaseInfos.Find(_contractId);
        if (c != null)
        {
            db.ContractBaseInfos.Remove(c);
            db.SaveChanges();
        }
    }
}
