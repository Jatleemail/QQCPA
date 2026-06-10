using DevExpress.Xpf.Core;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.SystemManagement;

public partial class DictionaryEditWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly SysDictionary? _editDict;

    public DictionaryEditWindow(string category, SysDictionary? dict = null)
    {
        InitializeComponent();
        _editDict = dict;

        var categories = _db.SysDictionaries.Select(d => d.Type).Distinct().OrderBy(t => t).ToList();
        CmbCategory.ItemsSource = categories;

        if (dict != null)
        {
            CmbCategory.EditValue = dict.Type;
            TxtName.Text = dict.Name;
            SpnValue.Value = dict.DicValue ?? 0;
            SpnSort.Value = dict.Sort ?? 0;
            TxtTableName.Text = dict.TableName;
            TxtDes.Text = dict.Des;
        }
        else
        {
            CmbCategory.EditValue = category;
            SpnSort.Value = 99;
        }
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        if (_editDict != null)
        {
            var dict = _db.SysDictionaries.Find(_editDict.DictionaryId);
            if (dict != null)
            {
                dict.Type = CmbCategory.EditValue?.ToString() ?? "General";
                dict.Name = TxtName.Text;
                dict.DicValue = (int?)SpnValue.Value;
                dict.Sort = (int?)SpnSort.Value;
                dict.TableName = TxtTableName.Text;
                dict.Des = TxtDes.Text;
                _db.SaveChanges();
            }
        }
        else
        {
            _db.SysDictionaries.Add(new SysDictionary
            {
                Type = CmbCategory.EditValue?.ToString() ?? "General",
                Name = TxtName.Text,
                DicValue = (int?)SpnValue.Value,
                Sort = (int?)SpnSort.Value,
                TableName = TxtTableName.Text,
                Des = TxtDes.Text,
                CreateTime = DateTime.Now,
                CreateUserId = Session.CurrentUser?.UserId
            });
            _db.SaveChanges();
        }
        DialogResult = true;
        Close();
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e) => Close();
}
