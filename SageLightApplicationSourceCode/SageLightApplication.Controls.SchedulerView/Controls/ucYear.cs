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
using System.Collections.ObjectModel;
using SageLightApplication.Controls.SchedulerView.ViewModel;

namespace SageLightApplication.Controls.SchedulerView
{
    public class ucYear : ItemsControl
    {
        #region Variables
        private ScrollViewer svContent = null;
        #endregion

        #region Event Variables
        public event EventHandler MonthDay_Clicked;
        public event EventHandler MonthWeek_Clicked;
        #endregion

        #region Constructor
        public ucYear()
        {
            DefaultStyleKey = typeof(ucYear);
        }
        #endregion

        #region Methods
        #region OnApplyTemplate
        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();

            svContent = (ScrollViewer)base.GetTemplateChild("svContent");

            PopulateContent();
        }
        #endregion

        #region PopulateContent
        private void PopulateContent()
        {
            YearVM vm = (YearVM)this.DataContext;
            
            for (int i = 1; i <= 12; i++)
            {
                WrapPanel wp = new WrapPanel();
                Border brd = new Border();
                StackPanel sp = new StackPanel();
                TextBlock tb = new TextBlock();

                DateTime tempYearDate = new DateTime(vm.CalendarViewModel.CurrentDate.Year, i, 1);
                tb.HorizontalAlignment = HorizontalAlignment.Center;
                tb.Text = Utility.FunctionExtensions.FormatDate(Utility.DateFormat.LongMonth, tempYearDate);
                tb.Margin = new Thickness(0, 5, 0, 5);

                brd.Margin = new Thickness(0);
                sp.Orientation = Orientation.Vertical;

                sp.Children.Add(tb);

                MonthVM mvm = vm.MonthViewModel.Copy();
                mvm.CalendarViewModel.CurrentDate = tempYearDate;
                mvm.IsInYearView = true;

                ucMonth mc = new ucMonth();
                mc.DataContext = mvm;
                mc.Week_Clicked += new EventHandler(MonthWeek_Clicked);
                mc.Day_Clicked += new EventHandler(MonthDay_Clicked);

                sp.Children.Add(mc);                
                brd.Child = sp;
                this.Items.Add(brd);
            }

            svContent.ScrollToVerticalOffset(svContent.ExtentHeight / 12 * (DateTime.Now.Month - 1));
        }
        #endregion
        #endregion
    }
}
