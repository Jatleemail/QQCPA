using System;
using System.Windows;
using System.Windows.Media;
using SageLightApplication.Controls.SchedulerView.Utility;

namespace SageLightApplication.Controls.SchedulerView.ViewModel
{
    public class YearVM : BaseViewModel
    {
        #region Variables
        private CalendarVM _CalendarViewModel = null;
        private MonthVM _MonthViewModel = null;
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
        public MonthVM MonthViewModel
        {
            get { return _MonthViewModel; }
            set
            {
                if (_MonthViewModel == value)
                    return;

                _MonthViewModel = value;
                base.RaisePropertyChanged("MonthViewModel");
            }
        }
        #endregion

        #region Constructor
        public YearVM()
        {
        }

        public YearVM(CalendarVM vm)
        {
            this._CalendarViewModel = vm.Copy();
            this._MonthViewModel = new MonthVM(this._CalendarViewModel, "Year");
            this._MonthViewModel.CalendarViewModel = vm.Copy();
        }
        #endregion
    }
}
