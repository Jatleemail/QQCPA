using DevExpress.Xpf.Bars;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Linq;
using System.Windows.Controls;

namespace QQCPA.Views.PersonalManagement;

public partial class MySchedulePage : UserControl
{
    private readonly SageLightDbContext _db = new();

    public MySchedulePage()
    {
        InitializeComponent();
        LoadData();
    }

    private void LoadData()
    {
        var userId = Session.CurrentUser?.UserId;
        var projects = _db.ProjBaseInfos
            .Where(p => p.SalesUserId == userId || p.PmuserId == userId)
            .Select(p => new
            {
                p.ProjectId,
                p.Name,
                p.ProjectNumber,
                p.BeginTime,
                p.FinishTime,
                p.Status,
                p.Description,
                Type = "项目"
            })
            .ToList();

        gridControl.ItemsSource = projects;
    }

    private void BtnAdd_ItemClick(object sender, ItemClickEventArgs e)
    {
        var taskName = Microsoft.VisualBasic.Interaction.InputBox(
            "输入日程名称:", "新增日程", "新日程");
        if (!string.IsNullOrWhiteSpace(taskName))
        {
            _db.ProjTaskInfos.Add(new ProjTaskInfo
            {
                Name = taskName,
                CreateTime = DateTime.Now,
                CreateUserId = Session.CurrentUser?.UserId
            });
            _db.SaveChanges();
            LoadData();
        }
    }

    private void BtnRefresh_ItemClick(object sender, ItemClickEventArgs e) => LoadData();
}
