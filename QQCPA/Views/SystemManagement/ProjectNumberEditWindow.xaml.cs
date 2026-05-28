using DevExpress.Xpf.Core;
using QQCPA.Data;
using QQCPA.Models;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.SystemManagement;

public partial class ProjectNumberEditWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly ProjNumberRule? _editRule;

    public ProjectNumberEditWindow(ProjNumberRule? rule = null)
    {
        InitializeComponent();
        _editRule = rule;

        CmbInstitution.ItemsSource = _db.SysInstitutions.OrderBy(i => i.Name).ToList();
        CmbInstitution.DisplayMember = "Name";
        CmbInstitution.ValueMember = "InstitutionId";

        if (rule != null)
        {
            TxtAnnual.Text = rule.Annual;
            SpnReference.Value = rule.ReferenceId;
            CmbInstitution.EditValue = (byte)rule.InstitutionId;
            TxtMarkName.Text = rule.MarkName;
            SpnDigit.Value = rule.DigitCapacity;
            SpnInitial.Value = rule.InitialNumber;
            SpnSeq.Value = rule.SequenceNumber ?? 1;
            SpnSort.Value = rule.Sort ?? 1;
            TxtExpression.Text = rule.Expression;
        }
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        if (_editRule != null)
        {
            var rule = _db.ProjNumberRules.Find(_editRule.NumberRoleId);
            if (rule != null)
            {
                rule.Annual = TxtAnnual.Text;
                rule.ReferenceId = (short)SpnReference.Value;
                rule.InstitutionId = (byte)(CmbInstitution.EditValue as byte? ?? 1);
                rule.MarkName = TxtMarkName.Text;
                rule.DigitCapacity = (byte)SpnDigit.Value;
                rule.InitialNumber = (int)SpnInitial.Value;
                rule.SequenceNumber = (int?)SpnSeq.Value;
                rule.Sort = (int?)SpnSort.Value;
                rule.Expression = TxtExpression.Text;
                _db.SaveChanges();
            }
        }
        DialogResult = true;
        Close();
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e) => Close();
}
