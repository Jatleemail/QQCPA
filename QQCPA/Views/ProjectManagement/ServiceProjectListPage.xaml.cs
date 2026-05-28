using DevExpress.Xpf.Bars;
using QQCPA.Data;
using System.Linq;
using System.Windows.Controls;

namespace QQCPA.Views.ProjectManagement;

public partial class ServiceProjectListPage : UserControl
{
    private readonly SageLightDbContext _db = new();
    public ServiceProjectListPage() { InitializeComponent(); LoadData(); }

    private void LoadData()
    {
        var serviceTypeInfo = _db.SysDictionaries
            .Where(d => d.Type != null && d.Type.Contains("服务类型"))
            .ToList();

        gridControl.ItemsSource = _db.ProjBaseInfos
            .OrderBy(p => p.ServiceTypeId)
            .ThenByDescending(p => p.CreateTime)
            .Select(p => new
            {
                p.ProjectId,
                p.Name,
                p.ProjectNumber,
                p.Annual,
                服务类型 = serviceTypeInfo
                    .Where(d => d.DictionaryId == p.ServiceTypeId)
                    .Select(d => d.Name)
                    .FirstOrDefault() ?? "未知",
                p.ServiceTypeId,
                p.Status,
                p.BeginTime,
                p.CompleteTime,
                p.FinishTime,
                p.CustomerIds,
                p.ServiceTargetIds,
                p.Description
            })
            .ToList();
    }

    private void BtnRefresh_Click(object s, ItemClickEventArgs e) => LoadData();
}
