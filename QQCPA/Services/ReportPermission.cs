using QQCPA.Config;
using System.Collections.Generic;

namespace QQCPA.Services;

/// <summary>报告页权限规则（纯函数，便于单测）。
/// 老系统：项目 90/92/93/94 允许报告增删改；流程中/审核中要求当前处理人或项目修改角色；
/// 完成态非特权用户只能补领取信息。</summary>
public static class ReportPermission
{
    public static bool StatusAllowsReportCrud(short? projectStatus)
    {
        if (projectStatus == null) return false;
        var ps = DataConfigModel.Instance.ProjectStatus;
        return projectStatus == ps.GetValueOrDefault("NotStart")?.DatabaseValue
            || projectStatus == ps.GetValueOrDefault("Process")?.DatabaseValue
            || projectStatus == ps.GetValueOrDefault("Verify")?.DatabaseValue
            || projectStatus == ps.GetValueOrDefault("Complete")?.DatabaseValue;
    }

    /// <summary>报告增删改的完整判定：状态允许 + 角色权限位允许 +
    /// （未开始/完成，或当前处理人，或项目修改角色）。完成态字段级锁定由
    /// <see cref="IsFieldLockedAtComplete"/> 另判。</summary>
    public static bool CanCrud(short? projectStatus, bool isProjectChangeUser,
        bool isCurrentHandler, bool roleAllows)
    {
        if (!roleAllows || !StatusAllowsReportCrud(projectStatus)) return false;

        var ps = DataConfigModel.Instance.ProjectStatus;
        var notStart = ps.GetValueOrDefault("NotStart")?.DatabaseValue;
        var complete = ps.GetValueOrDefault("Complete")?.DatabaseValue;
        if (projectStatus == notStart || projectStatus == complete) return true;

        return isProjectChangeUser || isCurrentHandler;
    }

    /// <summary>完成态且非项目修改角色：除领取人/领取方式/防伪编号外的报告字段锁定。</summary>
    public static bool IsFieldLockedAtComplete(short? projectStatus,
        bool isProjectChangeUser, string field)
    {
        if (isProjectChangeUser) return false;
        var complete = DataConfigModel.Instance.ProjectStatus
            .GetValueOrDefault("Complete")?.DatabaseValue;
        if (projectStatus != complete) return false;

        return field is not ("TakenPerson" or "TakenType" or "PreventMark");
    }
}
