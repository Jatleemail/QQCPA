using System;
using System.IO;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Views.FinanceManagement;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class RealPayableImportPageTests
{
    private const string TitlePrefix = "UITEST_实付导入_";

    public RealPayableImportPageTests()
    {
        TestConfigBootstrap.Ensure();
        BackendSession.LoginAsTestUser();
        Session.CurrentModuleId = BackendSession.PayableModuleId;
    }

    [Fact(DisplayName = "TC-RP-IMP-PAGE-01 工具栏存在导入/模板/日志按钮")]
    public void Page_HasImportButtons()
    {
        var names = RealPayableImportTestData.RunOnSta(() =>
        {
            var page = new PayableListPage();
            return (
                Import: page.ImportButtonForTest != null,
                Template: page.ImportTemplateButtonForTest != null,
                Log: page.ImportLogButtonForTest != null);
        });

        Assert.True(names.Import);
        Assert.True(names.Template);
        Assert.True(names.Log);
    }

    [Fact(DisplayName = "TC-RP-IMP-PAGE-02 页面导入入口写入主表与明细")]
    public void Page_ImportFileForTest_WritesMasterAndDetails()
    {
        var project = RealPayableImportTestData.PickProjects(1)[0];
        var title = TitlePrefix + Guid.NewGuid().ToString("N")[..8];
        var path = RealPayableImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealPayableImportTestData.AddSheet(pkg, "实付信息",
                "实付单标识", "实付内容", "实付金额");
            RealPayableImportTestData.AddRow(real, 2, "A001", title, 10m);

            var detail = RealPayableImportTestData.AddSheet(pkg, "已付信息",
                "实付单标识", "项目ID（勿修改）", "金额");
            RealPayableImportTestData.AddRow(detail, 2, "A001", project.ProjectId, 10m);
        });

        try
        {
            Assert.True(Session.CanCreate(Session.CurrentModuleId),
                "测试用户应有付款管理新增权限");

            var result = RealPayableImportTestData.RunOnSta(() =>
            {
                var page = new PayableListPage();
                return page.ImportFileForTest(path);
            });

            Assert.Equal(1, result.Success);
            using var db = new SageLightDbContext();
            var master = db.FinaRealPayables.AsNoTracking()
                .Single(p => p.Title == title);
            Assert.Equal(10m, master.Amount);
            Assert.True(db.FinaHasPayables.AsNoTracking()
                .Any(h => h.RealPayableId == master.RealPayableId));
        }
        finally
        {
            File.Delete(path);
            RealPayableImportTestData.CleanupByTitlePrefix(TitlePrefix);
        }
    }
}
