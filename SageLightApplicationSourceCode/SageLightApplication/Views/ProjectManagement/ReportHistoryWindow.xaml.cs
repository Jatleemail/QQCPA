using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using SageLightApplication.Web.Models;

namespace SageLightApplication.Views.ProjectManagement
{
    public partial class ReportHistoryWindow : ChildWindow
    {
        public ProjectInfoWindow ParentPage { get; set; }
        public ReportHistoryWindow(ProjectInfoWindow parentPage, Proj_SignReport signReport)
        {
            InitializeComponent();
            ReportHistory.ParentPage = parentPage;
            ReportHistory.ReportID = signReport.ReportID;
            ReportHistory.TransationGUID = signReport.TransationGUID;
            ReportHistory.SignReprotID = signReport.SignReportID;
            ReportHistory.ProjSignReprot = signReport;
        }

        private void OKButton_Click(object sender, RoutedEventArgs e)
        {
            this.DialogResult = true;
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            this.DialogResult = false;
        }
    }
}

