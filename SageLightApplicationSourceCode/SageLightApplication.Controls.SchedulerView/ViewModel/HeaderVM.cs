using System;
using System.Net;
using System.Windows;
using SageLightApplication.Controls.SchedulerView.Utility;
using SageLightApplication.Controls.SchedulerView.View;

namespace SageLightApplication.Controls.SchedulerView.ViewModel
{
    public class HeaderVM : BaseViewModel
    {
        #region Variables
        private CalendarVM _CalendarViewModel = null;
        private HeaderV _HeaderView = null;
        private bool _ShowDay = true;
        private bool _ShowWeek = true;
        private bool _ShowMonth = true;
        private bool _ShowYear = true;
        private bool _ShowWorkWeek = true;
        private bool _IsWorkWeekVisible = true;
        private string _DateInView = "";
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
        public HeaderV HeaderView
        {
            get { return _HeaderView; }
            set
            {
                if (_HeaderView == value)
                    return;

                _HeaderView = value;
                base.RaisePropertyChanged("HeaderView");
            }
        }
        public bool ShowDay
        {
            get { return _ShowDay; }
            set
            {
                if (_ShowDay == value)
                    return;

                _ShowDay = value;
                base.RaisePropertyChanged("ShowDay");
            }
        }
        public bool ShowWeek
        {
            get { return _ShowWeek; }
            set
            {
                if (_ShowWeek == value)
                    return;

                _ShowWeek = value;
                base.RaisePropertyChanged("ShowWeek");
            }
        }
        public bool ShowMonth
        {
            get { return _ShowMonth; }
            set
            {
                if (_ShowMonth == value)
                    return;

                _ShowMonth = value;
                base.RaisePropertyChanged("ShowMonth");
            }
        }
        public bool ShowYear
        {
            get { return _ShowYear; }
            set
            {
                if (_ShowYear == value)
                    return;

                _ShowYear = value;
                base.RaisePropertyChanged("ShowYear");
            }
        }
        public bool ShowWorkWeek
        {
            get { return _ShowWorkWeek; }
            set
            {
                if (_ShowWorkWeek == value)
                    return;

                _ShowWorkWeek = value;
                base.RaisePropertyChanged("ShowWorkWeek");
            }
        }
        public bool IsWorkWeekVisible
        {
            get { return _IsWorkWeekVisible; }
            set
            {
                if (_IsWorkWeekVisible == value)
                    return;

                _IsWorkWeekVisible = value;
                base.RaisePropertyChanged("IsWorkWeekVisible");
            }
        }
        public string DateInView
        {
            get { return _DateInView; }
            set
            {
                if (_DateInView == value)
                    return;

                _DateInView = value;
                base.RaisePropertyChanged("DateInView");
            }
        }
        #endregion

        #region Constructor
        public HeaderVM()
        {
            this._CalendarViewModel = new CalendarVM();
            this._HeaderView = new HeaderV();
        }

        public HeaderVM(CalendarVM vm)
        {
            this._CalendarViewModel = vm.Copy();
            this._HeaderView = new HeaderV();
        }
        #endregion        
    }
}
