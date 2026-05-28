using System;
using System.Windows;
using System.Windows.Controls;
using SageLightApplication.Controls.SchedulerView.Utility;
using SageLightApplication.Controls.SchedulerView.ViewModel;
using SageLightApplication.Controls.SchedulerView.DataAccessLayer;
using System.Collections;
using System.Collections.Generic;
using System.Xml.Linq;
using System.Linq;

namespace SageLightApplication.Controls.SchedulerView
{
    public class ucCalendar : Control
    {
        #region Dependency Variables
        private static readonly DependencyProperty DateViewProperty = DependencyProperty.Register("DateView", typeof(DateView), typeof(ucCalendar), new PropertyMetadata(DateView.Day, new PropertyChangedCallback(DateView_Changed)));
        private static readonly DependencyProperty MinutesPerHourProperty = DependencyProperty.Register("MinutesPerHour", typeof(Utility.MinutesPerHour), typeof(ucCalendar), new PropertyMetadata(Utility.MinutesPerHour.Sixty, new PropertyChangedCallback(MinutesPerHour_Changed)));
        private static readonly DependencyProperty HoursPerDayProperty = DependencyProperty.Register("HoursPerDay", typeof(HoursPerDay), typeof(ucCalendar), new PropertyMetadata(HoursPerDay.TwentyFour, new PropertyChangedCallback(HoursPerDay_Changed)));
        // 设置或获得绑定的数据源（属性）
        public static readonly DependencyProperty ItemsSourceProperty =
            DependencyProperty.Register("ItemsSource", typeof(IEnumerable), typeof(ucCalendar), new PropertyMetadata(new PropertyChangedCallback(ItemsSourcePropertyChangedCallBack)));
        public static readonly AppointmentValueVM _appointmentValueVM = new AppointmentValueVM(1, AppointmentValueOptions.Normal, FunctionExtensions.ConvertStringToColor("LightBlue"));
        #endregion

        #region Dependency Properties
        public DateView DateView
        {
            get { return (DateView)this.GetValue(DateViewProperty); }
            set { this.SetValue(DateViewProperty, value); }
        }
        public Utility.MinutesPerHour MinutesPerHour
        {
            get { return (Utility.MinutesPerHour)this.GetValue(MinutesPerHourProperty); }
            set { this.SetValue(MinutesPerHourProperty, value); }
        }
        public HoursPerDay HoursPerDay
        {
            get { return (HoursPerDay)this.GetValue(HoursPerDayProperty); }
            set { this.SetValue(HoursPerDayProperty, value); }
        }
        /// <summary>  
        /// 数据源  
        /// </summary>  
        public IEnumerable ItemsSource
        {
            get
            {
                return (IEnumerable)this.GetValue(ItemsSourceProperty);
            }
            set
            {
                this.SetValue(ItemsSourceProperty, value);
            }
        }
        #endregion

        #region Dependency Events
        #region DateView_Changed
        private static void DateView_Changed(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            (sender as ucCalendar).OnDateView_Changed(e);
        }

        //--属性更改的回调事件  
        public static void ItemsSourcePropertyChangedCallBack(DependencyObject sender, DependencyPropertyChangedEventArgs args)
        {
            if (sender != null)
            {
                ucCalendar calendar = sender as ucCalendar;
                calendar.LoadCalendarDataWithList();
            }
        }

        /// <summary>  
        /// 用列表的方式加载数据源  
        /// </summary>  
        private void LoadCalendarDataWithList()
        {
            CalendarVM vm = new CalendarVM()
            {
                CurrentDate = DateTime.Now,
                CurrentDateView = this.DateView,
                HoursPerDay = this.HoursPerDay,
                MinutesPerHour = this.MinutesPerHour
            };

            this.DataContext = vm; 
            List<AppointmentValueVM> appointValue = new List<AppointmentValueVM>();
            appointValue.Add(_appointmentValueVM);
            List<AppointmentVM> appointList = new List<AppointmentVM>();
            foreach (var item in ItemsSource)
            {
                AppointmentVM avm = new AppointmentVM();
                avm = (item as AppointmentVM);
                avm.AppointmentValueViewModel = _appointmentValueVM;
                appointList.Add(avm);
            }
            Appointments_Loaded(appointList, appointValue);
        }
        #endregion

        #region MinutesPerHour_Changed
        private static void MinutesPerHour_Changed(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            (sender as ucCalendar).OnMinutesPerHour_Changed(e);
        }
        #endregion

        #region HoursPerDay_Changed
        private static void HoursPerDay_Changed(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            (sender as ucCalendar).OnHoursPerDay_Changed(e);
        }
        #endregion
        #endregion

        #region Dependency Methods
        #region OnDateView_Changed
        protected virtual void OnDateView_Changed(DependencyPropertyChangedEventArgs e)
        {
            DateView = (DateView)e.NewValue;

            if (this.DataContext != null)
                (this.DataContext as CalendarVM).CurrentDateView = DateView;
        }
        #endregion

        #region OnMinutesPerHour_Changed
        protected virtual void OnMinutesPerHour_Changed(DependencyPropertyChangedEventArgs e)
        {
            MinutesPerHour = (Utility.MinutesPerHour)e.NewValue;

            if (this.DataContext != null)
                (this.DataContext as CalendarVM).MinutesPerHour = MinutesPerHour;
        }
        #endregion

        #region OnHoursPerDay_Changed
        protected virtual void OnHoursPerDay_Changed(DependencyPropertyChangedEventArgs e)
        {
            HoursPerDay = (HoursPerDay)e.NewValue;

            if (this.DataContext != null)
                (this.DataContext as CalendarVM).HoursPerDay = HoursPerDay;
        }
        #endregion
        #endregion

        #region Variables
        private ucHeader _Header = null;
        private ucDaysOfWeek _DaysOfWeek = null;
        private ucContent _Content = null;
        private BusyIndicator biWait = null;
        private DockPanel dpContent = null;
        private AppointmentProvider provider = null;
        #endregion

        #region Constructor
        public ucCalendar()
        {
            DefaultStyleKey = typeof(ucCalendar);
            this.Loaded += new RoutedEventHandler(ucCalendar_Loaded);
        }
        #endregion

        #region Methods
        #region OnApplyTemplate
        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();

            biWait = (BusyIndicator)base.GetTemplateChild("biWait");
            dpContent = (DockPanel)base.GetTemplateChild("dpContent");
        }
        #endregion

        #region UpdateView
        private void UpdateView()
        {
            biWait.IsBusy = true;

            if (this.DataContext != null)
            {
                CalendarVM vm = (CalendarVM)this.DataContext;

                if (_Header != null)
                    _Header.UpdateDataContext(vm.Copy());

                if (_DaysOfWeek != null)
                    _DaysOfWeek.UpdateDataContext(vm.Copy());

                if (_Content != null)
                    _Content.UpdateDataContext(vm.Copy());
            }

            biWait.IsBusy = false;
        }
        #endregion
        #endregion

        #region Events
        #region ucCalendar_Loaded
        private void ucCalendar_Loaded(object sender, RoutedEventArgs e)
        {

        }
        #endregion

        #region Appointments_Loaded
        private void Appointments_Loaded(List<AppointmentVM> appointment, List<AppointmentValueVM> appointmentValue)
        {
            (this.DataContext as CalendarVM).Appointments = appointment;
            (this.DataContext as CalendarVM).AppointmentValues = appointmentValue;

            biWait.IsBusy = false;

            _Header = new ucHeader();
            _Header.DataContext = new HeaderVM((CalendarVM)this.DataContext);
            _Header.ViewChanged += new EventHandler(Header_ViewChanged);
            DockPanel.SetDock(_Header, Dock.Top);
            dpContent.Children.Add(_Header);

            _DaysOfWeek = new ucDaysOfWeek();
            _DaysOfWeek.DataContext = new DaysOfWeekVM((CalendarVM)this.DataContext);
            _DaysOfWeek.ContentClicked += new EventHandler(DayOfWeek_Clicked);
            _DaysOfWeek.ContentLoaded += new EventHandler(DaysOfWeek_ContentLoaded);
            _DaysOfWeek.VerticalAlignment = VerticalAlignment.Top;
            DockPanel.SetDock(_DaysOfWeek, Dock.Top);
            dpContent.Children.Add(_DaysOfWeek);

            _Content = new ucContent();
            _Content.Week_Clicked += new EventHandler(Content_MonthWeek_Clicked);
            _Content.Day_Clicked += new EventHandler(Content_MonthDay_Clicked);
            _Content.AppointmentItem_Created += new EventHandler(Content_AppointmentItem_Created);
            _Content.AppointmentItem_Updated += new EventHandler(Content_AppointmentItem_Updated);
            dpContent.Children.Add(_Content);
        }
        #endregion

        #region Header_ViewChanged
        private void Header_ViewChanged(object sender, EventArgs e)
        {
            (this.DataContext as CalendarVM).CurrentDateView = (sender as HeaderVM).CalendarViewModel.CurrentDateView;
            (this.DataContext as CalendarVM).CurrentDate = (sender as HeaderVM).CalendarViewModel.CurrentDate;

            UpdateView();
        }
        #endregion

        #region DayOfWeek_Clicked
        private void DayOfWeek_Clicked(object sender, EventArgs e)
        {
            (this.DataContext as CalendarVM).CurrentDateView = DateView.Day;
            (this.DataContext as CalendarVM).CurrentDate = ((sender as ucDayOfWeekItem).DataContext as DaysOfWeekVM).CalendarViewModel.CurrentDate;

            UpdateView();
        }
        #endregion

        #region DaysOfWeek_ContentLoaded
        private void DaysOfWeek_ContentLoaded(object sender, EventArgs e)
        {
            (this.DataContext as CalendarVM).DayItemWidth = ((sender as ucDaysOfWeek).DataContext as DaysOfWeekVM).CalendarViewModel.DayItemWidth;

            if (_Content != null)
                _Content.UpdateDataContext((this.DataContext as CalendarVM).Copy());
        }
        #endregion

        #region Content_MonthWeek_Clicked
        private void Content_MonthWeek_Clicked(object sender, EventArgs e)
        {
            (this.DataContext as CalendarVM).CurrentDateView = DateView.WorkWeek;
            (this.DataContext as CalendarVM).CurrentDate = (DateTime)sender;

            UpdateView();
        }
        #endregion

        #region Content_MonthDay_Clicked
        private void Content_MonthDay_Clicked(object sender, EventArgs e)
        {
            (this.DataContext as CalendarVM).CurrentDateView = DateView.Day;
            (this.DataContext as CalendarVM).CurrentDate = (sender as MonthVM).CalendarViewModel.CurrentDate;

            UpdateView();
        }
        #endregion

        #region Content_AppointmentItem_Updated
        private void Content_AppointmentItem_Updated(object sender, EventArgs e)
        {
            (this.DataContext as CalendarVM).Appointments = UpdateAppointment((this.DataContext as CalendarVM).Appointments, (AppointmentVM)sender);
            
            UpdateView();
        }

        public List<AppointmentVM> UpdateAppointment(List<AppointmentVM> _List, AppointmentVM app)
        {
            AppointmentVM avm = _List.Where(n => n.ID == app.ID).SingleOrDefault();
            _List.Remove(avm);

            avm.StartDate = app.StartDate;
            avm.StartTime = app.StartTime;
            avm.EndDate = app.EndDate;
            avm.EndTime = app.EndTime;
            avm.IsNewAppointment = app.IsNewAppointment;
            avm.Desc = app.Desc;
            avm.AppointmentValueViewModel = _appointmentValueVM;
            _List.Add(avm);
            return _List;
        }
        #endregion

        #region Content_AppointmentItem_Created
        private void Content_AppointmentItem_Created(object sender, EventArgs e)
        {
            //(this.DataContext as CalendarVM).Appointments = provider.AddNewAppointment((this.DataContext as CalendarVM).Appointments, (AppointmentVM)sender);   
            ((AppointmentVM)sender).AppointmentValueViewModel = _appointmentValueVM;
            (this.DataContext as CalendarVM).Appointments.Add((AppointmentVM)sender);
            UpdateView();
        }
        #endregion

        #region Appointments_Uploaded
        private void Appointments_Uploaded(object sender, EventArgs e)
        {

        }
        #endregion
        #endregion
    }
}
