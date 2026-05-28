using System;
using System.Collections.Generic;
using SageLightApplication.Controls.SchedulerView.Utility;

namespace SageLightApplication.Controls.SchedulerView.ViewModel
{
    public class CalendarVM : BaseViewModel
    {
        #region Variables
        private DateView _CurrentDateView = DateView.Day;
        private DateTime _CurrentDate = DateTime.Now;
        private Utility.MinutesPerHour _MinutesPerHour = Utility.MinutesPerHour.Fifteen;
        private Utility.HoursPerDay _HoursPerDay = Utility.HoursPerDay.TwentyFour;
        private double _DayItemWidth = 0;
        private double _DayItemHeight = 30;
        private double _TimeSlotWidth = 52;
        private double _DaysOfWeekItemHeight = 19;
        private List<AppointmentVM> _Appointments = new List<AppointmentVM>();
        private List<AppointmentValueVM> _AppointmentValues = new List<AppointmentValueVM>();
        #endregion

        #region Properties
        public DateView CurrentDateView
        {
            get { return _CurrentDateView; }
            set
            {
                if (_CurrentDateView == value)
                    return;

                _CurrentDateView = value;
                base.RaisePropertyChanged("CurrentDateView");
            }
        }
        public DateTime CurrentDate
        {
            get { return _CurrentDate; }
            set
            {
                if (_CurrentDate == value)
                    return;

                _CurrentDate = value;
                base.RaisePropertyChanged("CurrentDate");
            }
        }
        public Utility.MinutesPerHour MinutesPerHour
        {
            get { return _MinutesPerHour; }
            set
            {
                if (_MinutesPerHour == value)
                    return;

                _MinutesPerHour = value;
                base.RaisePropertyChanged("MinutesPerHour");
            }
        }
        public Utility.HoursPerDay HoursPerDay
        {
            get { return _HoursPerDay; }
            set
            {
                if (_HoursPerDay == value)
                    return;

                _HoursPerDay = value;
                base.RaisePropertyChanged("HoursPerDay");
            }
        }
        public double DayItemHeight
        {
            get { return _DayItemHeight; }
            set
            {
                if (_DayItemHeight == value)
                    return;

                _DayItemHeight = value;
                base.RaisePropertyChanged("DayItemHeight");
            }
        }
        public double DayItemWidth
        {
            get { return _DayItemWidth; }
            set
            {
                if (_DayItemWidth == value)
                    return;

                _DayItemWidth = value;
                base.RaisePropertyChanged("DayItemWidth");
            }
        }
        public double TimeSlotWidth
        {
            get { return _TimeSlotWidth; }
            set 
            {
                if (_TimeSlotWidth == value)
                    return;

                _TimeSlotWidth = value;
                base.RaisePropertyChanged("TimeSlotWidth");
            }
        }
        public int TimeSlotsPerHour
        {
            get
            {
                return 60 / (int)this.MinutesPerHour;
            }
        }
        public int TimeSlotsPerDay
        {
            get
            {
                return this.TimeSlotsPerHour * (int)this.HoursPerDay;
            }
        }
        public double DaysOfWeekItemHeight
        {
            get { return _DaysOfWeekItemHeight; }
            set
            {
                if (_DaysOfWeekItemHeight == value)
                    return;

                _DaysOfWeekItemHeight = value;
                base.RaisePropertyChanged("DaysOfWeekItemHeight");
            }
        }
        public List<AppointmentVM> Appointments
        {
            get { return _Appointments; }
            set 
            {
                if (_Appointments == value)
                    return;

                _Appointments = value;
                base.RaisePropertyChanged("Appointments");
            }
        }
        public List<AppointmentValueVM> AppointmentValues
        {
            get { return _AppointmentValues; }
            set
            {
                if (_AppointmentValues == value)
                    return;

                _AppointmentValues = value;
                base.RaisePropertyChanged("AppointmentValues");
            }
        }
        #endregion

        #region Methods
        #region Copy
        public CalendarVM Copy()
        {
            CalendarVM newVm = new CalendarVM();
            newVm.CurrentDate = CurrentDate;
            newVm.CurrentDateView = CurrentDateView;
            newVm.MinutesPerHour = MinutesPerHour;
            newVm.HoursPerDay = HoursPerDay;
            newVm.DayItemWidth = DayItemWidth;
            newVm.DayItemHeight = DayItemHeight;
            newVm.Appointments = Appointments;
            newVm.AppointmentValues = AppointmentValues;

            return newVm;
        }
        #endregion
        #endregion
    }
}
