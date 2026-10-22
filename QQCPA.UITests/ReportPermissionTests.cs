using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

/// <summary>报告页权限规则（纯函数）：项目状态 90/92/93/94 允许 CRUD；
/// 流程中/审核中要求当前处理人或项目修改角色；完成后仅领取信息可改。</summary>
public class ReportPermissionTests
{
    [Theory(DisplayName = "TC-RPTPERM-01 CRUD 状态：未开始/进行中/审核中/完成允许，结束/终止/空禁止")]
    [InlineData((short)90, true)]
    [InlineData((short)92, true)]
    [InlineData((short)93, true)]
    [InlineData((short)94, true)]
    [InlineData((short)95, false)]
    [InlineData((short)96, false)]
    [InlineData(null, false)]
    public void StatusAllowsReportCrud_Rule(short? status, bool expected)
    {
        Assert.Equal(expected, ReportPermission.StatusAllowsReportCrud(status));
    }

    [Fact(DisplayName = "TC-RPTPERM-02 CanCrud：未开始/完成放行，进行中要求处理人或项目修改角色")]
    public void CanCrud_Rule()
    {
        // 未开始：角色允许即可，无需处理人
        Assert.True(ReportPermission.CanCrud(90, false, false, true));

        // 进行中/审核中：当前处理人可编辑
        Assert.True(ReportPermission.CanCrud(92, false, true, true));
        Assert.True(ReportPermission.CanCrud(93, false, true, true));

        // 进行中：既非处理人也非项目修改角色 → 禁止
        Assert.False(ReportPermission.CanCrud(92, false, false, true));
        Assert.False(ReportPermission.CanCrud(93, false, false, true));

        // 项目修改角色/超管 → 放行
        Assert.True(ReportPermission.CanCrud(92, true, false, true));

        // 完成：非特权用户仍可进入编辑，以补领取信息（字段级锁定另判）
        Assert.True(ReportPermission.CanCrud(94, false, false, true));

        // 结束/终止 → 禁止
        Assert.False(ReportPermission.CanCrud(95, true, true, true));
        Assert.False(ReportPermission.CanCrud(96, true, true, true));

        // 角色权限位本身不允许 → 禁止
        Assert.False(ReportPermission.CanCrud(90, true, true, false));
    }

    [Theory(DisplayName = "TC-RPTPERM-03 完成态字段锁定：仅领取人/领取方式/防伪编号可改")]
    [InlineData("SunReportNumber", false)]
    [InlineData("SunServiceTypeId", false)]
    [InlineData("ReportNum", false)]
    [InlineData("ReportType", false)]
    [InlineData("AccountantLeader", false)]
    [InlineData("ServiceCampanyId", false)]
    [InlineData("ReportTime", false)]
    [InlineData("BeginTime", false)]
    [InlineData("EndTime", false)]
    [InlineData("TakenPerson", true)]
    [InlineData("TakenType", true)]
    [InlineData("PreventMark", true)]
    public void CompleteFieldLock_Rule(string field, bool editable)
    {
        Assert.Equal(!editable, ReportPermission.IsFieldLockedAtComplete(94, false, field));
        // 项目修改角色不受完成态字段锁定
        Assert.False(ReportPermission.IsFieldLockedAtComplete(94, true, field));
        // 非完成态不锁
        Assert.False(ReportPermission.IsFieldLockedAtComplete(92, false, field));
    }
}
