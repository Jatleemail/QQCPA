using QQCPA.Views.ProjectManagement;

namespace QQCPA.Services;

/// <summary>
/// 客户新增向导节点条数据：固定三步「基本信息 / 联系人 / 确认创建」，
/// 节点状态由当前步驱动（不查库），供 FlowProgressView 展示。
/// </summary>
public static class CustomerWizardSteps
{
    private static readonly string[] NodeNames = { "基本信息", "联系人", "确认创建" };

    public const int TotalSteps = 3;

    public static System.Collections.Generic.List<FlowNodeItem> BuildNodes(int currentStep)
    {
        if (currentStep < 0 || currentStep >= TotalSteps)
            throw new System.ArgumentOutOfRangeException(nameof(currentStep),
                $"向导步骤必须在 0..{TotalSteps - 1}，实际 {currentStep}");

        var result = new System.Collections.Generic.List<FlowNodeItem>();
        for (int i = 0; i < TotalSteps; i++)
        {
            result.Add(new FlowNodeItem
            {
                NodeName = NodeNames[i],
                IsFirst = i == 0,
                IsCompleted = i < currentStep,
                IsCurrent = i == currentStep,
                IsPending = i > currentStep,
                StatusText = i < currentStep ? "已完成" : i == currentStep ? "进行中" : "未开始",
                ToolTipText = $"第 {i + 1}/{TotalSteps} 步：{NodeNames[i]}"
            });
        }
        return result;
    }
}
