using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using System.Collections.Generic;
using System.Linq;

namespace QQCPA.Services;

/// <summary>
/// 启动流程时的候选流程筛选。
///
/// 规则（bounded 设计 2026-11-02）：
///   1. 先按模块取表单类型；
///   2. 传入服务类型时，在模块内再按 Flow_FormType.ServiceTypeID 收窄；
///      模块内没有该服务类型时回退到模块级（历史项目存在服务类型 1，库里没有对应表单类型）；
///   3. 模块本身查不到时，保留“按服务类型兜底”的老行为；
///   4. 都查不到就返回空——不再兜底成系统全部流程。
/// </summary>
public static class FlowCandidateService
{
    public static List<FlowBaseInfo> Resolve(
        SageLightDbContext db, string? moduleId, int? serviceTypeId)
    {
        if (string.IsNullOrWhiteSpace(moduleId))
            return new List<FlowBaseInfo>();

        var moduleHasFormTypes = db.FlowFormTypes.AsNoTracking()
            .Any(ft => ft.ModuleId == moduleId);

        var query = db.FlowBaseInfos.AsNoTracking()
            .Include(f => f.FormType)
            .Where(f => f.Flag == true || f.Flag == null);

        if (moduleHasFormTypes)
        {
            query = query.Where(f => f.FormType.ModuleId == moduleId);
        }
        else if (serviceTypeId.HasValue)
        {
            // 报告等历史调用只传服务类型、模块号与 Flow_FormType 不对应，保留原兜底路径。
            query = query.Where(f => f.FormType.ServiceTypeId == serviceTypeId.Value);
        }
        else
        {
            return new List<FlowBaseInfo>();
        }

        var flows = query.OrderBy(f => f.FlowName).ToList();

        if (serviceTypeId.HasValue)
        {
            var narrowed = flows
                .Where(f => f.FormType.ServiceTypeId == serviceTypeId.Value)
                .ToList();
            if (narrowed.Count > 0)
                return narrowed;
        }

        return flows;
    }
}
