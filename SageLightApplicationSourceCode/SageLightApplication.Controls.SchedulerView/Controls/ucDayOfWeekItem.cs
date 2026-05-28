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
using SageLightApplication.Controls.SchedulerView.ViewModel;
using SageLightApplication.Controls.SchedulerView.Utility;

namespace SageLightApplication.Controls.SchedulerView
{
    public class ucDayOfWeekItem : Control
    {
        #region Variables
        private Border brdRoot = null;
        #endregion

        #region Event Variables
        public event EventHandler Selected;
        #endregion

        #region Constructor
        public ucDayOfWeekItem()
        {
            DefaultStyleKey = typeof(ucDayOfWeekItem);
        }
        #endregion

        #region Methods
        #region OnApplyTemplate
        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();

            brdRoot = (Border)base.GetTemplateChild("brdRoot");

            if (brdRoot == null) return;

            brdRoot.MouseLeftButtonUp += new MouseButtonEventHandler(brdRoot_MouseLeftButtonUp);

            PopulateContent();
        }
        #endregion

        #region PopulateContent
        private void PopulateContent()
        {
            DaysOfWeekVM vm = (DaysOfWeekVM)this.DataContext;

            if (vm.CalendarViewModel.CurrentDate.Date == DateTime.Today.Date)
            {
                (this.DataContext as DaysOfWeekVM).ActiveBackground = vm.DaysOfWeekView.CurrentDateBackground;
                (this.DataContext as DaysOfWeekVM).ActiveBorderBrush = vm.DaysOfWeekView.CurrentDateBorderBrush;
                (this.DataContext as DaysOfWeekVM).ActiveBorderThickness = vm.DaysOfWeekView.CurrentDateBorderThickness;
            }
            else
            {
                (this.DataContext as DaysOfWeekVM).ActiveBackground = vm.DaysOfWeekView.ContentBackground;
                (this.DataContext as DaysOfWeekVM).ActiveBorderBrush = vm.DaysOfWeekView.ContentBorderBrush;
                (this.DataContext as DaysOfWeekVM).ActiveBorderThickness = vm.DaysOfWeekView.ContentBorderThickness;
            }

            this.DataContext = vm;
        }
        #endregion
        #endregion

        #region Events
        #region brdRoot_MouseLeftButtonUp
        private void brdRoot_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if ((this.DataContext as DaysOfWeekVM).CalendarViewModel.CurrentDateView == DateView.WorkWeek || (this.DataContext as DaysOfWeekVM).CalendarViewModel.CurrentDateView == DateView.FullWeek)
            {
               if (Selected != null)
                    Selected(this, null);
            }
        }
        #endregion
        #endregion
    }
}
