using System;
using System.Net;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using SageLightApplication.Controls.SchedulerView.Utility;
using SageLightApplication.Controls.SchedulerView.View;

namespace SageLightApplication.Controls.SchedulerView.ViewModel
{
    public class DayVM : BaseViewModel
    {
        #region Variables
        private CalendarVM _CalendarViewModel = null;
        private DayV _DayView = null;
        private TimeSlotVM _TimeSlotViewModel = null;
        private bool _IsInWeekView = false;
        private double _MouseOverOpacity = 0D;
        private Brush _ActiveContentBackground = null;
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
        public DayV DayView
        {
            get { return _DayView; }
            set 
            {
                if (_DayView == value)
                    return;

                _DayView = value;
                base.RaisePropertyChanged("DayView");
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
        public bool IsInWeekView
        {
            get { return _IsInWeekView; }
            set
            {
                if (_IsInWeekView == value)
                    return;

                _IsInWeekView = value;
                base.RaisePropertyChanged("IsInWeekView");
            }
        }
        public double MouseOverOpacity
        {
            get { return _MouseOverOpacity; }
            set
            {
                if (_MouseOverOpacity != value)
                {
                    _MouseOverOpacity = value;
                    base.RaisePropertyChanged("MouseOverOpacity");
                }
            }
        }
        public Brush ActiveContentBackground
        {
            get { return _ActiveContentBackground; }
            set
            {
                if (_ActiveContentBackground != value)
                {
                    _ActiveContentBackground = value;
                    base.RaisePropertyChanged("ActiveContentBackground");
                }
            }
        }
        #endregion

        #region Constructor
        public DayVM()
        {
        }

        public DayVM(CalendarVM vm)
        {
            this._CalendarViewModel = vm.Copy();
            this._DayView = new DayV();
            this._TimeSlotViewModel = new TimeSlotVM(this._CalendarViewModel, "Day");
        }
        #endregion

        #region Methods
        #region Copy
        public DayVM Copy()
        {
            DayVM nvm = new DayVM();
            nvm.CalendarViewModel = CalendarViewModel;
            nvm.TimeSlotViewModel = TimeSlotViewModel;
            nvm.DayView = DayView;
            nvm.TimeSlotViewModel = TimeSlotViewModel;
            nvm.IsInWeekView = IsInWeekView;
            nvm.MouseOverOpacity = MouseOverOpacity;
            nvm.ActiveContentBackground = ActiveContentBackground;

            return nvm;
        }
        #endregion
        #endregion
    }
}
