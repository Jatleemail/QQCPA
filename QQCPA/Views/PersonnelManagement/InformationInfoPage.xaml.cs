using QQCPA.Data;
using QQCPA.Models;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.PersonnelManagement;

public partial class InformationInfoPage : UserControl
{
    private readonly SageLightDbContext _db = new();
    private SysInformation? _info;

    public InformationInfoPage()
    {
        InitializeComponent();
    }

    public InformationInfoPage(int infoId)
    {
        InitializeComponent();
        LoadInfo(infoId);
    }

    private void LoadInfo(int infoId)
    {
        _info = _db.SysInformations.FirstOrDefault(x => x.InformationId == infoId);
        if (_info != null)
        {
            TxtTitle.Text = _info.Title;
            TxtContent.Text = _info.Information;
            TxtAuthor.Text = _info.CreateUserId?.ToString();
            TxtPublishTime.Text = _info.CreateTime?.ToString("yyyy-MM-dd HH:mm:ss");

            LoadReadStatus();
        }
    }

    private void LoadReadStatus()
    {
        if (_info == null) return;
        var details = _db.SysInformationDetails
            .Where(d => d.InformationId == _info.InformationId)
            .OrderByDescending(d => d.ViewDateTime)
            .Select(d => new
            {
                d.DetailId,
                ToUserID = d.ToUserId,
                Status = d.Status == 1 ? "已发送" : d.Status == 2 ? "已接收" : d.Status == 3 ? "已读取" : "未知",
                ReceiveTime = d.ReceiveDateTime,
                ViewTime = d.ViewDateTime
            })
            .ToList();
        gridDetails.ItemsSource = details;
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        if (_info != null)
        {
            var info = _db.SysInformations.Find(_info.InformationId);
            if (info != null)
            {
                info.Title = TxtTitle.Text;
                info.Information = TxtContent.Text;
                _db.SaveChanges();
                MessageBox.Show("保存成功");
            }
        }
    }
}
