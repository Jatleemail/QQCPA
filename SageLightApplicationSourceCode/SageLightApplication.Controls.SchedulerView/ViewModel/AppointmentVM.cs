using System;
using System.Windows;
using System.Windows.Shapes;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using SageLightApplication.Controls.SchedulerView.Utility;

namespace SageLightApplication.Controls.SchedulerView.ViewModel
{
    public class AppointmentVM : BaseViewModel
    {
        #region Variables
        private AppointmentValueVM _AppointmentValueViewModel = null;
        private int _ID = 0;
        private DateTime _StartDate;
        private DateTime _EndDate;
        private TimeSpan _StartTime;
        private TimeSpan _EndTime;
        private string _Desc= "";
        private bool _IsNewAppointment = false;
        #endregion

        #region Properties
        public AppointmentValueVM AppointmentValueViewModel
        {
            get { return _AppointmentValueViewModel; }
            set
            {
                if (_AppointmentValueViewModel == value)
                    return;

                _AppointmentValueViewModel = value;
                base.RaisePropertyChanged("AppointmentValueViewModel");
            }
        }
        public int ID
        {
            get { return _ID; }
            set
            {
                if (_ID == value)
                    return;

                _ID = value;
                base.RaisePropertyChanged("ID");
            }
        }
        public DateTime StartDate
        {
            get { return _StartDate; }
            set
            {
                if (_StartDate == value)
                    return;

                _StartDate = value;
                base.RaisePropertyChanged("StartDate");
            }
        }
        public DateTime EndDate
        {
            get { return _EndDate; }
            set
            {
                if (_EndDate == value)
                    return;

                _EndDate = value;
                base.RaisePropertyChanged("EndDate");
            }
        }
        public TimeSpan StartTime
        {
            get { return _StartTime; }
            set
            {
                if (_StartTime == value)
                    return;

                _StartTime = value;
                base.RaisePropertyChanged("StartTime");
            }
        }
        public TimeSpan EndTime
        {
            get { return _EndTime; }
            set
            {
                if (_EndTime == value)
                    return;

                _EndTime = value;
                base.RaisePropertyChanged("EndTime");
            }
        }
        public string Desc
        {
            get { return _Desc; }
            set
            {
                if (_Desc == value)
                    return;

                _Desc = value;
                base.RaisePropertyChanged("Desc");
            }
        }
        public bool IsNewAppointment
        {
            get { return _IsNewAppointment; }
            set
            {
                if (_IsNewAppointment == value)
                    return;

                _IsNewAppointment = value;
                base.RaisePropertyChanged("IsNewAppointment");
            }
        }
        public long Length
        {
            get { return FunctionExtensions.DateDiff(DateInterval.Day, StartDate.Date, EndDate.Date); }
        }
        #endregion

        #region Constructor
        public AppointmentVM()
        {
            this._AppointmentValueViewModel = new AppointmentValueVM();
        }
        #endregion
    }

    public class AppointmentValueVM
    {
        #region Properties
        public int ID { get; set; }
        public AppointmentValueOptions Value { get; set; }
        public Brush Color { get; set; }
        #endregion

        #region Constructor
        public AppointmentValueVM()
        {
        }

        public AppointmentValueVM(int ID, AppointmentValueOptions Value, Brush Color)
        {
            this.ID = ID;
            this.Value = Value;
            this.Color = Color;
        }
        #endregion
    }
}
