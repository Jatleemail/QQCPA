using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using SageLightApplication.Controls.SchedulerView.Utility;
using SageLightApplication.Controls.SchedulerView.View;

namespace SageLightApplication.Controls.SchedulerView.ViewModel
{
    public class DaysOfWeekVM : BaseViewModel
    {
        #region Variables
        private CalendarVM _CalendarViewModel = null;
        private DaysOfWeekV _DaysOfWeekView = null;
        private Brush _ActiveBackground = null;
        private Brush _ActiveBorderBrush = null;
        private Thickness _ActiveBorderThickness = new Thickness();
        private bool _DisplayShortDay = false;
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
        public DaysOfWeekV DaysOfWeekView
        {
            get { return _DaysOfWeekView; }
            set
            {
                if (_DaysOfWeekView == value)
                    return;

                _DaysOfWeekView = value;
                base.RaisePropertyChanged("DaysOfWeekView");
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
        public bool DisplayShortDay
        {
            get { return _DisplayShortDay; }
            set
            {
                if (_DisplayShortDay == value)
                    return;

                _DisplayShortDay = value;
                base.RaisePropertyChanged("DisplayShortDay");
            }
        }
        #endregion

        #region Constructor
        public DaysOfWeekVM()
        {
            this._CalendarViewModel = new CalendarVM();
            this._DaysOfWeekView = new DaysOfWeekV();
        }

        public DaysOfWeekVM(CalendarVM vm)
        {
            this._CalendarViewModel = vm.Copy();
            this._DaysOfWeekView = new DaysOfWeekV();
        }
        #endregion
    }
}
