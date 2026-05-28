using System;
using System.Net;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using SageLightApplication.Controls.SchedulerView.Utility;
using SageLightApplication.Controls.SchedulerView.ViewModel;

namespace SageLightApplication.Controls.SchedulerView
{
    public class ucHeader : Control
    {
        #region Variables
        private ucImageButton btnPrevious = null;
        private ucImageButton btnNext = null;
        private ucGuideButton btnDay = null;
        private ucGuideButton btnWeek = null;
        private ucGuideButton btnMonth = null;
        private ucGuideButton btnYear = null;
        private RadioButton rbShowWorkWeek = null;
        private RadioButton rbShowFullWeek = null;
        #endregion

        #region Event Variables
        public event EventHandler ViewChanged;
        #endregion

        #region Constructor
        public ucHeader()
        {
            DefaultStyleKey = typeof(ucHeader);
        }
        #endregion

        #region Methods
        #region OnApplyTemplate
        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();

            btnPrevious = (ucImageButton)base.GetTemplateChild("btnPrevious");
            btnNext = (ucImageButton)base.GetTemplateChild("btnNext");
            btnDay = (ucGuideButton)base.GetTemplateChild("btnDay");
            btnWeek = (ucGuideButton)base.GetTemplateChild("btnWeek");
            btnMonth = (ucGuideButton)base.GetTemplateChild("btnMonth");
            btnYear = (ucGuideButton)base.GetTemplateChild("btnYear");
            rbShowWorkWeek = (RadioButton)base.GetTemplateChild("rbShowWorkWeek");
            rbShowFullWeek = (RadioButton)base.GetTemplateChild("rbShowFullWeek");

            if (btnDay != null)
                btnDay.Click += new RoutedEventHandler(btnDay_Click);

            if (btnWeek != null)
                btnWeek.Click += new RoutedEventHandler(btnWeek_Click);

            if (btnMonth != null)
                btnMonth.Click += new RoutedEventHandler(btnMonth_Click);

            if (btnYear != null)
                btnYear.Click += new RoutedEventHandler(btnYear_Click);

            rbShowWorkWeek.Checked += new RoutedEventHandler(rbShowWorkWeek_Checked);
            rbShowFullWeek.Checked += new RoutedEventHandler(rbShowFullWeek_Checked);

            btnPrevious.Click += new RoutedEventHandler(btnPrevious_Click);
            btnNext.Click += new RoutedEventHandler(btnNext_Click);

            UpdateDateInView();
        }
        #endregion

        #region UpdateCurrentDate
        private void UpdateCurrentDate(string Action)
        {
            CalendarVM cvm = (this.DataContext as HeaderVM).CalendarViewModel;

            if (Action == "Next")
            {
                switch (cvm.CurrentDateView)
                {
                    case DateView.Day:
                        cvm.CurrentDate = cvm.CurrentDate.AddDays(1);
                        break;
                    case DateView.WorkWeek:
                    case DateView.FullWeek:
                        cvm.CurrentDate = cvm.CurrentDate.AddDays(7);
                        break;
                    case DateView.Month:
                        cvm.CurrentDate = cvm.CurrentDate.AddMonths(1);
                        break;
                    case DateView.Year:
                        cvm.CurrentDate = cvm.CurrentDate.AddYears(1);
                        break;
                }
            }
            else if (Action == "Previous")
            {
                switch (cvm.CurrentDateView)
                {
                    case DateView.Day:
                        cvm.CurrentDate = cvm.CurrentDate.AddDays(-1);
                        break;
                    case DateView.WorkWeek:
                    case DateView.FullWeek:
                        cvm.CurrentDate = cvm.CurrentDate.AddDays(-7);
                        break;
                    case DateView.Month:
                        cvm.CurrentDate = cvm.CurrentDate.AddMonths(-1);
                        break;
                    case DateView.Year:
                        cvm.CurrentDate = cvm.CurrentDate.AddYears(-1);
                        break;
                }
            }

            (this.DataContext as HeaderVM).CalendarViewModel = cvm;

            UpdateDateInView();
        }
        #endregion

        #region UpdateDateInView
        private void UpdateDateInView()
        {
            UpdateDateInView((this.DataContext as HeaderVM).CalendarViewModel.CurrentDateView, true);
        }

        private void UpdateDateInView(DateView UpdateDateView, bool FireEvent)
        {
            CalendarVM cvm = (this.DataContext as HeaderVM).CalendarViewModel;

            cvm.CurrentDateView = UpdateDateView;

            switch ((this.DataContext as HeaderVM).CalendarViewModel.CurrentDateView)
            {
                case DateView.Day:
                    UpdateViewPressed("Day");

                    (this.DataContext as HeaderVM).ShowWorkWeek = false;
                    (this.DataContext as HeaderVM).DateInView = FunctionExtensions.FormatDate(DateFormat.LongMonthDayNumberYear, cvm.CurrentDate);
                    break;
                case DateView.WorkWeek:
                    UpdateViewPressed("Week");

                    (this.DataContext as HeaderVM).ShowWorkWeek = true;
                    rbShowWorkWeek.IsChecked = true;

                    if (cvm.CurrentDate.DayOfWeek != System.DayOfWeek.Monday && cvm.CurrentDate.DayOfWeek != System.DayOfWeek.Sunday)
                        cvm.CurrentDate = cvm.CurrentDate.AddDays((int)System.DayOfWeek.Monday - (int)cvm.CurrentDate.DayOfWeek);
                    else if (cvm.CurrentDate.DayOfWeek == System.DayOfWeek.Sunday)
                        cvm.CurrentDate = cvm.CurrentDate.AddDays(1);

                    (this.DataContext as HeaderVM).DateInView = FunctionExtensions.FormatDate(DateFormat.LongMonthDayNumberYear, cvm.CurrentDate) + " - " + FunctionExtensions.FormatDate(DateFormat.LongMonthDayNumberYear, cvm.CurrentDate.AddDays(4));
                    break;
                case DateView.FullWeek:
                    UpdateViewPressed("Week");

                    (this.DataContext as HeaderVM).ShowWorkWeek = true;

                    if (cvm.CurrentDate.DayOfWeek != System.DayOfWeek.Monday && cvm.CurrentDate.DayOfWeek != System.DayOfWeek.Sunday)
                        cvm.CurrentDate = cvm.CurrentDate.AddDays((int)System.DayOfWeek.Monday - (int)cvm.CurrentDate.DayOfWeek);
                    else if (cvm.CurrentDate.DayOfWeek == System.DayOfWeek.Monday)
                        cvm.CurrentDate = cvm.CurrentDate.AddDays(-1);

                    (this.DataContext as HeaderVM).DateInView = FunctionExtensions.FormatDate(DateFormat.LongMonthDayNumberYear, cvm.CurrentDate) + " - " + FunctionExtensions.FormatDate(DateFormat.LongMonthDayNumberYear, cvm.CurrentDate.AddDays(6));
                    break;
                case DateView.Month:
                    UpdateViewPressed("Month");

                    (this.DataContext as HeaderVM).ShowWorkWeek = false;
                    (this.DataContext as HeaderVM).DateInView = FunctionExtensions.FormatDate(DateFormat.LongMonthYear, cvm.CurrentDate);
                    break;
                case DateView.Year:
                    UpdateViewPressed("Year");

                    (this.DataContext as HeaderVM).ShowWorkWeek = false;
                    (this.DataContext as HeaderVM).DateInView = cvm.CurrentDate.Year.ToString();
                    break;
            }

            (this.DataContext as HeaderVM).CalendarViewModel = cvm;

            if (ViewChanged != null && FireEvent)
                ViewChanged(this.DataContext, null);
        }
        #endregion

        #region UpdateDataContext
        public void UpdateDataContext(CalendarVM vm)
        {
            if (this.DataContext != null)
            {
                (this.DataContext as HeaderVM).CalendarViewModel = vm;
                UpdateDateInView(vm.CurrentDateView, false);
            }
        }
        #endregion

        #region UpdateViewPressed
        private void UpdateViewPressed(string View)
        {
            switch (View)
            {
                case "Day":
                    btnDay.ButtonIsPressed = true;
                    btnWeek.ButtonIsPressed = false;
                    btnMonth.ButtonIsPressed = false;
                    btnYear.ButtonIsPressed = false;
                    break;
                case "Week":
                    btnDay.ButtonIsPressed = false;
                    btnWeek.ButtonIsPressed = true;
                    btnMonth.ButtonIsPressed = false;
                    btnYear.ButtonIsPressed = false;
                    break;
                case "Month":
                    btnDay.ButtonIsPressed = false;
                    btnWeek.ButtonIsPressed = false;
                    btnMonth.ButtonIsPressed = true;
                    btnYear.ButtonIsPressed = false;
                    break;
                case "Year":
                    btnDay.ButtonIsPressed = false;
                    btnWeek.ButtonIsPressed = false;
                    btnMonth.ButtonIsPressed = false;
                    btnYear.ButtonIsPressed = true;
                    break;
            }
        }
        #endregion
        #endregion

        #region Events
        #region btnNext_Click
        private void btnNext_Click(object sender, RoutedEventArgs e)
        {
            UpdateCurrentDate("Next");
        }
        #endregion

        #region btnPrevious_Click
        private void btnPrevious_Click(object sender, RoutedEventArgs e)
        {
            UpdateCurrentDate("Previous");
        }
        #endregion

        #region btnDay_Click
        private void btnDay_Click(object sender, RoutedEventArgs e)
        {
            UpdateDateInView(DateView.Day, true);
        }
        #endregion

        #region btnWeek_Click
        private void btnWeek_Click(object sender, RoutedEventArgs e)
        {
            if (rbShowWorkWeek.IsChecked.Value)
                UpdateDateInView(DateView.WorkWeek, true);
            else if (rbShowFullWeek.IsChecked.Value)
                UpdateDateInView(DateView.FullWeek, true);
        }
        #endregion

        #region btnMonth_Click
        private void btnMonth_Click(object sender, RoutedEventArgs e)
        {
            UpdateDateInView(DateView.Month, true);
        }
        #endregion

        #region btnYear_Click
        private void btnYear_Click(object sender, RoutedEventArgs e)
        {
            UpdateDateInView(DateView.Year, true);
        }
        #endregion

        #region rbShowWorkWeek_Checked
        void rbShowWorkWeek_Checked(object sender, RoutedEventArgs e)
        {
            if (((RadioButton)sender).IsChecked.Value)
                UpdateDateInView(DateView.WorkWeek, true);
        }
        #endregion

        #region rbShowFullWeek_Checked
        private void rbShowFullWeek_Checked(object sender, RoutedEventArgs e)
        {
            if (((RadioButton)sender).IsChecked.Value)
                UpdateDateInView(DateView.FullWeek, true);
        }
        #endregion
        #endregion
    }
}
