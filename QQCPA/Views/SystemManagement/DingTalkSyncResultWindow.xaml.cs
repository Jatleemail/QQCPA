using DevExpress.Xpf.Core;
using QQCPA.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.SystemManagement;

/// <summary>
/// 同步钉钉的结果展示：头部汇总计数，下方逐行显示未匹配/冲突清单（可滚动）。
/// Correlation: manual 行显示为「手工绑定未动」，不计入冲突（Task 4 审查裁定）。
/// </summary>
public partial class DingTalkSyncResultWindow : DXWindow
{
    public DingTalkSyncResultWindow(DingTalkSyncResult result)
    {
        InitializeComponent();

        TxtSummary.Text =
            $"新建自动绑定 {result.Bound}    更新 {result.Updated}    " +
            $"删除失效自动绑定 {result.AutoDeleted}    手工绑定未动 {result.ManualPreserved}";

        var lines = new List<string>();
        if (result.Unmatched.Count > 0)
        {
            lines.Add($"未匹配（{result.Unmatched.Count} 条）：");
            lines.AddRange(result.Unmatched.Select(m => "  " + m));
        }
        if (result.Conflicts.Count > 0)
        {
            if (lines.Count > 0) lines.Add(string.Empty);
            lines.Add($"冲突（{result.Conflicts.Count} 条）：");
            lines.AddRange(result.Conflicts.Select(m => "  " + m));
        }

        TxtDetails.Text = lines.Count == 0
            ? "所有钉钉用户均已唯一匹配，无未匹配或冲突。"
            : string.Join(Environment.NewLine, lines);
    }

    private void BtnOk_Click(object sender, RoutedEventArgs e) => Close();
}
