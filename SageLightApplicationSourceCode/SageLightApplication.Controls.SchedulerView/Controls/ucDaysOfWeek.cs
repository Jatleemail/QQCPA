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
using SageLightApplication.Controls.SchedulerView.Utility;
using SageLightApplication.Controls.SchedulerView.ViewModel;
using SageLightApplication.Controls.SchedulerView.Panels;

namespace SageLightApplication.Controls.SchedulerView
{
    public class ucDaysOfWeek : Control
    {
        #region Variables
        private bool LoadedEventFired = false;
        private ScrollViewer svAppointments = null;
        private ContentControl ccContent = null;
        private AppointmentItemsExtPanel appPnl = null;
        #endregion

        #region Event Variables
        public event EventHandler ContentClicked;
        public event EventHandler ContentLoaded;
        #endregion

        #region Constructor
        public ucDaysOfWeek()
        {
            DefaultStyleKey = typeof(ucDaysOfWeek);
        }
        #endregion

        #region Methods
        #region OnApplyTemplate
        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();

            svAppointments = (ScrollViewer)base.GetTemplateChild("svAppointments");
            ccContent = (ContentControl)base.GetTemplateChild("ccContent");

            PopulateContent();
        }
        #endregion

        #region PopulateContent
        private void PopulateContent()
        {
            LoadedEventFired = false;

            DaysOfWeekVM vm = (DaysOfWeekVM)this.DataContext;
            CalendarVM cvm = vm.CalendarViewModel;
            ObservableCollection<ucDayOfWeekItem> _List = new ObservableCollection<ucDayOfWeekItem>();
            ucDayOfWeekItem _DayOfWeek = null;
            DayOfWeekItemsPanel pnl = new DayOfWeekItemsPanel();

            switch (cvm.CurrentDateView)
            {
                case DateView.Day:
                    vm.DisplayShortDay = false;
                    _DayOfWeek = new ucDayOfWeekItem();
                    _DayOfWeek.SizeChanged += new SizeChangedEventHandler(DayOfWeek_SizeChanged);
                    _DayOfWeek.DataContext = vm;
                    _DayOfWeek.Cursor = Cursors.Arrow;

                    _List.Add(_DayOfWeek);

                    ccContent.Margin = new Thickness(vm.CalendarViewModel.TimeSlotWidth, 0, 17, 0);
                    break;
                case DateView.WorkWeek:
                case DateView.FullWeek:
                    int DayOffSet = 0;

                    if (cvm.CurrentDateView == DateView.WorkWeek)
                        DayOffSet = 5;
                    else if (cvm.CurrentDateView == DateView.FullWeek)
                        DayOffSet = 7;

                    DateTime _StartDate = new DateTime();

                    if (cvm.CurrentDateView == DateView.WorkWeek)
                        _StartDate = cvm.CurrentDate.AddDays((int)System.DayOfWeek.Monday - (int)cvm.CurrentDate.DayOfWeek);
                    else
                        _StartDate = cvm.CurrentDate.AddDays((int)System.DayOfWeek.Sunday - (int)cvm.CurrentDate.DayOfWeek);

                    for (int i = 0; i < DayOffSet; i++)
                    {
                        DaysOfWeekVM wvm = new DaysOfWeekVM(vm.CalendarViewModel)
                        {
                            DaysOfWeekView = vm.DaysOfWeekView,
                            ActiveBackground = vm.ActiveBackground,
                            ActiveBorderBrush = vm.ActiveBorderBrush,
                            ActiveBorderThickness = vm.ActiveBorderThickness,
                            DisplayShortDay = vm.DisplayShortDay
                        };

                        wvm.DisplayShortDay = true;
                        wvm.CalendarViewModel.CurrentDate = _StartDate.AddDays(i);

                        _DayOfWeek = new ucDayOfWeekItem();
                        _DayOfWeek.SizeChanged += new SizeChangedEventHandler(DayOfWeek_SizeChanged);
                        _DayOfWeek.DataContext = wvm;
                        _DayOfWeek.Cursor = Cursors.Hand;
                        _DayOfWeek.Selected += new EventHandler(ContentClicked);

                        _List.Add(_DayOfWeek);
                    }

                    appPnl = new AppointmentItemsExtPanel();
                    appPnl.CalendarViewModel = cvm.Copy();

                    foreach (AppointmentVM app in vm.CalendarViewModel.Appointments)
                    {
                        if (app.StartDate.Date >= _StartDate.Date && app.StartDate.Date <= _StartDate.Date.AddDays(DayOffSet) && app.Length > 0)
                        {
                            ucAppointment ucApp = new ucAppointment(cvm, appPnl); 
                            ucApp.DataContext = app;
                            appPnl.Children.Add(ucApp);
                        }
                    }

                    svAppointments.Content = appPnl;

                    ccContent.Margin = new Thickness(vm.CalendarViewModel.TimeSlotWidth, 0, 17, 0);
                    svAppointments.Margin = new Thickness(vm.CalendarViewModel.TimeSlotWidth, 0, 0, 0);
                    break;
                case DateView.Month:
                case DateView.Year:
                    DateTime _YearStartDate = cvm.CurrentDate.AddDays((int)System.DayOfWeek.Sunday - (int)cvm.CurrentDate.DayOfWeek);

                    for (int i = 0; i < 7; i++)
                    {
                        DaysOfWeekVM yvm = new DaysOfWeekVM(vm.CalendarViewModel)
                        {
                            DaysOfWeekView = vm.DaysOfWeekView,
                            ActiveBackground = vm.ActiveBackground,
                            ActiveBorderBrush = vm.ActiveBorderBrush,
                            ActiveBorderThickness = vm.ActiveBorderThickness,
                            DisplayShortDay = vm.DisplayShortDay
                        };

                        yvm.DisplayShortDay = false;
                        yvm.CalendarViewModel.CurrentDate = _YearStartDate.AddDays(i);

                        _DayOfWeek = new ucDayOfWeekItem();
                        _DayOfWeek.SizeChanged += new SizeChangedEventHandler(DayOfWeek_SizeChanged);
                        _DayOfWeek.DataContext = yvm;
                        _DayOfWeek.Selected += new EventHandler(ContentClicked);
                        _DayOfWeek.Cursor = Cursors.Arrow;

                        _List.Add(_DayOfWeek);
                    }

                    ccContent.Margin = new Thickness(20, 0, 20, 0);
                    break;
            }

            foreach (ucDayOfWeekItem dwi in _List)
                pnl.Children.Add(dwi);

            ccContent.Content = pnl;
        }
        #endregion

        #region UpdateDataContext
        public void UpdateDataContext(CalendarVM vm)
        {
            if (this.DataContext != null && ccContent != null)
            {
                (this.DataContext as DaysOfWeekVM).CalendarViewModel = vm;
                PopulateContent();
            }
        }
        #endregion
        #endregion

        #region Events
        #region DayOfWeek_SizeChanged
        private void DayOfWeek_SizeChanged(object sender, EventArgs e)
        {
            (this.DataContext as DaysOfWeekVM).CalendarViewModel.DayItemWidth = ((sender as ucDayOfWeekItem).DataContext as DaysOfWeekVM).CalendarViewModel.DayItemWidth;

            if (ContentLoaded != null && !LoadedEventFired)
            {
                LoadedEventFired = true;
                ContentLoaded(this, null);

                if (appPnl != null)
                {
                    appPnl.CalendarViewModel = (this.DataContext as DaysOfWeekVM).CalendarViewModel;
                    appPnl.InvalidateMeasure();
                    appPnl.UpdateLayout();
                }
            }
        }
        #endregion
        #endregion
    }
}
