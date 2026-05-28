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
using SageLightApplication.Controls.SchedulerView.View;

namespace SageLightApplication.Controls.SchedulerView.ViewModel
{
    public class TimeSlotVM : BaseViewModel
    {
        #region Variables
        private CalendarVM _CalendarViewModel = null;
        private TimeSlotV _TimeSlotView = null;
        private string _Hour = "";
        private string _Minute = "";
        private Brush _ActiveBackground = null;
        private Brush _ActiveBorderBrush = null;
        private Thickness _ActiveBorderThickness = new Thickness(0);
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
        public TimeSlotV TimeSlotView
        {
            get { return _TimeSlotView; }
            set
            {
                if (_TimeSlotView == value)
                    return;

                _TimeSlotView = value;
                base.RaisePropertyChanged("TimeSlotView");
            }
        }
        public string Hour
        {
            get { return _Hour; }
            set
            {
                if (_Hour == value)
                    return;

                _Hour = value;
                base.RaisePropertyChanged("Hour");
            }
        }
        public string Minute
        {
            get { return _Minute; }
            set
            {
                if (_Minute == value)
                    return;

                _Minute = value;
                base.RaisePropertyChanged("Minute");
            }
        }
        public Brush ActiveBackground
        {
            get { return _ActiveBackground; }
            set
            {
                if (_ActiveBackground == value)
                    return;

                _ActiveBackground = value;
                base.RaisePropertyChanged("ActiveBackground");
            }
        }
        public Brush ActiveBorderBrush
        {
            get { return _ActiveBorderBrush; }
            set
            {
                if (_ActiveBorderBrush == value)
                    return;

                _ActiveBorderBrush = value;
                base.RaisePropertyChanged("ActiveBorderBrush");
            }
        }
        public Thickness ActiveBorderThickness
        {
            get { return _ActiveBorderThickness; }
            set
            {
                if (_ActiveBorderThickness == value)
                    return;

                _ActiveBorderThickness = value;
                base.RaisePropertyChanged("ActiveBorderThickness");
            }
        }
        #endregion

        #region Constructor
        public TimeSlotVM()
        {
        }

        public TimeSlotVM(CalendarVM vm, string DayWeek)
        {
            this._CalendarViewModel = vm.Copy();
            this._TimeSlotView = new TimeSlotV(DayWeek);
        }
        #endregion

        #region Methods
        #region Copy
        public TimeSlotVM Copy()
        {
            TimeSlotVM vm = new TimeSlotVM();
            vm.CalendarViewModel = CalendarViewModel.Copy();
            vm.TimeSlotView = TimeSlotView;
            vm.Minute = Minute;
            vm.Hour = Hour;
            vm.ActiveBackground = ActiveBackground;
            vm.ActiveBorderBrush = ActiveBorderBrush;
            vm.ActiveBorderThickness = ActiveBorderThickness;

            return vm;
        }
        #endregion
        #endregion
    }
}
