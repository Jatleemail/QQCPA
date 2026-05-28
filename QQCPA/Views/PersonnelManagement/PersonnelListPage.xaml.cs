using DevExpress.Xpf.Bars;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.PersonnelManagement;

public partial class PersonnelListPage : UserControl
{
    private readonly SageLightDbContext _db = new();

    public PersonnelListPage()
    {
        InitializeComponent();
        LoadData();
    }

    private void LoadData()
    {
        gridControl.ItemsSource = _db.PersEmployInfos
            .Include(e => e.User)
            .OrderBy(e => e.EmployId)
            .ToList();
    }

    private void BtnAdd_ItemClick(object sender, ItemClickEventArgs e)
    {
        var win = new PersonnelEditWindow();
        if (win.ShowDialog() == true) LoadData();
    }

    private void BtnEdit_ItemClick(object sender, ItemClickEventArgs e)
    {
        var emp = gridControl.GetFocusedRow() as PersEmployInfo;
        if (emp == null) return;
        var win = new PersonnelEditWindow(emp);
        if (win.ShowDialog() == true) LoadData();
    }

    private void BtnDelete_ItemClick(object sender, ItemClickEventArgs e)
    {
        var emp = gridControl.GetFocusedRow() as PersEmployInfo;
        if (emp == null) return;

        var userName = emp.User?.Name ?? emp.EmployId.ToString();
        if (MessageBox.Show($"确认删除员工 {userName} 的记录?", "确认", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
        {
            var entity = _db.PersEmployInfos.Find(emp.EmployId);
            if (entity != null)
            {
                _db.PersEmployInfos.Remove(entity);
                _db.SaveChanges();
                LoadData();
            }
        }
    }

    private void BtnRefresh_ItemClick(object sender, ItemClickEventArgs e) => LoadData();

    private void TableView_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        var emp = gridControl.GetFocusedRow() as PersEmployInfo;
        if (emp == null) return;
        var win = new PersonnelEditWindow(emp);
        if (win.ShowDialog() == true) LoadData();
    }
}
