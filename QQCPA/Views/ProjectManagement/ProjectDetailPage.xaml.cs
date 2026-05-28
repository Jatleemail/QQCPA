using DevExpress.Xpf.Bars;
using QQCPA.Data;
using QQCPA.Models;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.ProjectManagement;

public partial class ProjectDetailPage : UserControl
{
    private readonly SageLightDbContext _db = new();
    private readonly int _projectId;

    public ProjectDetailPage(int projectId)
    {
        InitializeComponent();
        _projectId = projectId;
        LoadData();
    }

    private void LoadData()
    {
        var p = _db.ProjBaseInfos.FirstOrDefault(pr => pr.ProjectId == _projectId);
        if (p != null)
        {
            PanelInfo.Children.Clear();
            AddInfoRow("项目名称", p.Name);
            AddInfoRow("项目编号", p.ProjectNumber);
            AddInfoRow("年度", p.Annual);
            AddInfoRow("顺序号", p.SequenceNumber);
            AddInfoRow("合同ID", p.ContractId.ToString());
            AddInfoRow("地域ID", p.ReferenceId.ToString());
            AddInfoRow("机构编号", p.InstitutionId.ToString());
            AddInfoRow("服务类型ID", p.ServiceTypeId.ToString());
            AddInfoRow("状态", p.Status.ToString());
            AddInfoRow("组织编号", p.OrganizationId);
            AddInfoRow("销售渠道ID", p.ChannelId?.ToString());
            AddInfoRow("销售人员ID", p.SalesUserId?.ToString());
            AddInfoRow("项目经理ID", p.PmuserId?.ToString());
            AddInfoRow("客户编号", p.CustomerIds);
            AddInfoRow("服务对象", p.ServiceTargetIds);
            AddInfoRow("项目助理", p.AssistantUserIds);
            AddInfoRow("助理名称", p.AssistantUserName);
            AddInfoRow("工作方式", p.WorkMethod?.ToString());
            AddInfoRow("开始时间", p.BeginTime?.ToString("yyyy-MM-dd"));
            AddInfoRow("完成时间", p.CompleteTime?.ToString("yyyy-MM-dd"));
            AddInfoRow("结束时间", p.FinishTime?.ToString("yyyy-MM-dd"));
            AddInfoRow("创建时间", p.CreateTime?.ToString("yyyy-MM-dd"));
            AddInfoRow("绩效考核", p.IsPerformance == true ? "是" : "否");
            AddInfoRow("流程GUID", p.TransationGuid);
            AddInfoRow("描述", p.Description);
        }

        LoadTasks();
        LoadReports();
        LoadFlow(p);
    }

    private void AddInfoRow(string label, string value)
    {
        PanelInfo.Children.Add(new TextBlock
        {
            Text = $"{label}: {value ?? "(空)"}",
            Margin = new Thickness(0, 3, 0, 3),
            FontSize = 13
        });
    }

    private void LoadTasks()
    {
        gridTasks.ItemsSource = _db.ProjTaskRecords
            .Where(t => t.ProjectId == _projectId)
            .OrderByDescending(t => t.CreateTime)
            .ToList();
    }

    private void LoadReports()
    {
        gridReports.ItemsSource = _db.ProjReportInfos
            .Where(r => r.ProjectId == _projectId)
            .OrderByDescending(r => r.CreateTime)
            .ToList();
    }

    private void LoadFlow(ProjBaseInfo p)
    {
        var flowControl = new ProjectFlowControl();
        if (!string.IsNullOrEmpty(p?.TransationGuid))
        {
            flowControl.LoadFlow(p.TransationGuid);
        }
        FlowContent.Content = flowControl;
    }

    private void BtnTaskAdd_Click(object s, ItemClickEventArgs e)
    {
        _db.ProjTaskRecords.Add(new ProjTaskRecord
        {
            ProjectId = _projectId,
            Description = "新任务",
            CreateTime = DateTime.Now,
            State = 0
        });
        _db.SaveChanges();
        LoadTasks();
    }

    private void BtnTaskEdit_Click(object s, ItemClickEventArgs e)
    {
        var sel = gridTasks.GetFocusedRow() as ProjTaskRecord;
        if (sel != null)
        {
            sel.Description += "*";
            _db.SaveChanges();
            LoadTasks();
        }
    }

    private void BtnTaskDelete_Click(object s, ItemClickEventArgs e)
    {
        var sel = gridTasks.GetFocusedRow() as ProjTaskRecord;
        if (sel == null) return;
        if (MessageBox.Show("确认删除此任务?", "确认", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
        {
            _db.ProjTaskRecords.Remove(sel);
            _db.SaveChanges();
            LoadTasks();
        }
    }

    private void BtnTaskRefresh_Click(object s, ItemClickEventArgs e) => LoadTasks();

    private void BtnReportAdd_Click(object s, ItemClickEventArgs e)
    {
        _db.ProjReportInfos.Add(new ProjReportInfo
        {
            ProjectId = _projectId,
            SunReportNumber = "新报告",
            CreateTime = DateTime.Now
        });
        _db.SaveChanges();
        LoadReports();
    }

    private void BtnReportEdit_Click(object s, ItemClickEventArgs e)
    {
        var sel = gridReports.GetFocusedRow() as ProjReportInfo;
        if (sel != null)
        {
            sel.SunReportNumber += "*";
            _db.SaveChanges();
            LoadReports();
        }
    }

    private void BtnReportDelete_Click(object s, ItemClickEventArgs e)
    {
        var sel = gridReports.GetFocusedRow() as ProjReportInfo;
        if (sel == null) return;
        if (MessageBox.Show($"确认删除 {sel.SunReportNumber}?", "确认", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
        {
            _db.ProjReportInfos.Remove(sel);
            _db.SaveChanges();
            LoadReports();
        }
    }

    private void BtnReportRefresh_Click(object s, ItemClickEventArgs e) => LoadReports();

    private void BtnReportHistory_Click(object s, ItemClickEventArgs e)
    {
        var sel = gridReports.GetFocusedRow() as ProjReportInfo;
        if (sel != null)
        {
            new ReportHistoryWindow(sel.ReportId).ShowDialog();
        }
    }
}
