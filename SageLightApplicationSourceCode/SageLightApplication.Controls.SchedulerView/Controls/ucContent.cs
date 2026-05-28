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
using System.Collections.Generic;
using System.Collections.ObjectModel;
using SageLightApplication.Controls.SchedulerView.Utility;
using SageLightApplication.Controls.SchedulerView.ViewModel;

namespace SageLightApplication.Controls.SchedulerView
{
    public class ucContent : ContentControl
    {
        #region Event Variables
        public event EventHandler Day_Clicked;
        public event EventHandler Week_Clicked;
        public event EventHandler AppointmentItem_Updated;
        public event EventHandler AppointmentItem_Created;
        #endregion

        #region Constructor
        public ucContent()
        {
            DefaultStyleKey = typeof(ucContent);
            this.Loaded += new RoutedEventHandler(ucContent_Loaded);
        }
        #endregion

        #region Methods
        #region PopulateContent
        private void PopulateContent()
        {
            CalendarVM vm = (CalendarVM)this.DataContext;

            switch (vm.CurrentDateView)
            {
                case DateView.Day:
                    ucDay dc = new ucDay();
                    dc.DataContext = new DayVM(vm);                    
                    dc.AppointmentItem_Updated += new EventHandler(AppointmentItem_Updated);
                    dc.AppointmentItem_Created += new EventHandler(AppointmentItem_Created);

                    this.Content = dc;
                    break;
                case DateView.WorkWeek:
                case DateView.FullWeek:
                    ucWeek wc = new ucWeek();
                    wc.DataContext = new WeekVM(vm);
                    wc.AppointmentItem_Updated += new EventHandler(AppointmentItem_Updated);
                    wc.AppointmentItem_Created += new EventHandler(AppointmentItem_Created);

                    this.Content = wc;
                    break;
                case DateView.Month:
                    ucMonth mc = new ucMonth();
                    mc.DataContext = new MonthVM(vm);
                    mc.Week_Clicked += new EventHandler(Week_Clicked);
                    mc.Day_Clicked += new EventHandler(Day_Clicked);

                    this.Content = mc;
                    break;
                case DateView.Year:
                    ucYear yc = new ucYear();
                    yc.DataContext = new YearVM(vm);
                    yc.MonthDay_Clicked += new EventHandler(Day_Clicked);
                    yc.MonthWeek_Clicked += new EventHandler(Week_Clicked);

                    this.Content = yc;
                    break;
            }
        }
        #endregion

        #region UpdateDataContext
        public void UpdateDataContext(CalendarVM vm)
        {
            if (this.DataContext != null)
            {
                this.DataContext = vm;
                PopulateContent();
            }
        }
        #endregion
        #endregion

        #region Events
        #region ucContent_Loaded
        private void ucContent_Loaded(object sender, RoutedEventArgs e)
        {
            PopulateContent();
        }
        #endregion
        #endregion
    }
}

