using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using SageLightApplication.Controls.SchedulerView.Utility;
using SageLightApplication.Controls.SchedulerView.View;

namespace SageLightApplication.Controls.SchedulerView.ViewModel
{
    public class WeekVM : BaseViewModel
    {
        #region Variables
        private CalendarVM _CalendarViewModel = null;
        private WeekV _WeekView = null;
        private TimeSlotVM _TimeSlotViewModel = null;
        #endregion

        #region Properties
        public CalendarVM CalendarViewModel
        {
            get { return _CalendarViewModel; }
            set
            {
                if (_CalendarViewModel == value)
                    return;

                _CalendarViewModel = value;
                base.RaisePropertyChanged("CalendarViewModel");
            }
        }
        public WeekV WeekView
        {
            get { return _WeekView; }
            set 
            {
                if (_WeekView == value)
                    return;

                _WeekView = value;
                base.RaisePropertyChanged("WeekView");
            }
        }
        public TimeSlotVM TimeSlotViewModel
        {
            get { return _TimeSlotViewModel; }
            set
            {
                if (_TimeSlotViewModel == value)
                    return;

                _TimeSlotViewModel = value;
                base.RaisePropertyChanged("TimeSlotViewModel");
            }
        }
        #endregion

        #region Constructor
        public WeekVM()
        {
        }

        public WeekVM(CalendarVM vm)
        {
            this._CalendarViewModel = vm.Copy();
            this._WeekView = new WeekV();
            this._TimeSlotViewModel = new TimeSlotVM(this._CalendarViewModel,"Week");
        }
        #endregion
    }
}
