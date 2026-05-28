using System;
using System.Windows;
using System.Windows.Media;
using SageLightApplication.Controls.SchedulerView.Utility;
using SageLightApplication.Controls.SchedulerView.View;

namespace SageLightApplication.Controls.SchedulerView.ViewModel
{
    public class MonthVM : BaseViewModel
    {
        #region Variables
        private CalendarVM _CalendarViewModel = null;
        private MonthV _MonthView = null;
        private Brush _Active_ContentHeaderBackground = null;
        private Brush _Active_ContentHeaderBorderBrush = null;
        private Thickness _Active_ContentHeaderBorderThickness = new Thickness(0);
        private Brush _Active_ContentHeaderForeground = null;
        private Brush _Active_ContentBackground = null;
        private Brush _Active_ContentBorderBrush = null;
        private Thickness _Active_ContentBorderThickness = new Thickness(0);
        private double _MonthItemHeight = 0;
        private double _MonthItemWidth = 0;
        private string _DisplayText = "";
        private bool _IsInYearView = false;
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
        public MonthV MonthView
        {
            get { return _MonthView; }
            set
            {
                if (_MonthView == value)
                    return;

                _MonthView = value;
                base.RaisePropertyChanged("MonthView");
            }
        }
        public Brush Active_ContentHeaderBackground
        {
            get { return _Active_ContentHeaderBackground; }
            set
            {
                if (_Active_ContentHeaderBackground == value)
                    return;

                _Active_ContentHeaderBackground = value;
                base.RaisePropertyChanged("Active_ContentHeaderBackground");
            }
        }
        public Brush Active_ContentHeaderBorderBrush
        {
            get { return _Active_ContentHeaderBorderBrush; }
            set
            {
                if (_Active_ContentHeaderBorderBrush == value)
                    return;

                _Active_ContentHeaderBorderBrush = value;
                base.RaisePropertyChanged("Active_ContentHeaderBorderBrush");
            }
        }
        public Thickness Active_ContentHeaderBorderThickness
        {
            get { return _Active_ContentHeaderBorderThickness; }
            set
            {
                if (_Active_ContentHeaderBorderThickness == value)
                    return;

                _Active_ContentHeaderBorderThickness = value;
                base.RaisePropertyChanged("Active_ContentHeaderBorderThickness");
            }
        }
        public Brush Active_ContentHeaderForeground
        {
            get { return _Active_ContentHeaderForeground; }
            set
            {
                if (_Active_ContentHeaderForeground == value)
                    return;

                _Active_ContentHeaderForeground = value;
                base.RaisePropertyChanged("Active_ContentHeaderForeground");
            }
        }
        public Brush Active_ContentBackground
        {
            get { return _Active_ContentBackground; }
            set
            {
                if (_Active_ContentBackground == value)
                    return;

                _Active_ContentBackground = value;
                base.RaisePropertyChanged("Active_ContentBackground");
            }
        }
        public Brush Active_ContentBorderBrush
        {
            get { return _Active_ContentHeaderBackground; }
            set
            {
                if (_Active_ContentBorderBrush == value)
                    return;

                _Active_ContentBorderBrush = value;
                base.RaisePropertyChanged("Active_ContentBorderBrush");
            }
        }
        public Thickness Active_ContentBorderThickness
        {
            get { return _Active_ContentBorderThickness; }
            set
            {
                if (_Active_ContentBorderThickness == value)
                    return;

                _Active_ContentBorderThickness = value;
                base.RaisePropertyChanged("Active_ContentBorderThickness");
            }
        }
        public double MonthItemHeight
        {
            get { return _MonthItemHeight; }
            set
            {
                if (_MonthItemHeight == value)
                    return;

                _MonthItemHeight = value;
                base.RaisePropertyChanged("MonthItemHeight");
            }
        }
        public double MonthItemWidth
        {
            get { return _MonthItemWidth; }
            set
            {
                if (_MonthItemWidth == value)
                    return;

                _MonthItemWidth = value;
                base.RaisePropertyChanged("MonthItemWidth");
            }
        }
        public string DisplayText
        {
            get { return _DisplayText; }
            set
            {
                if (_DisplayText == value)
                    return;

                _DisplayText = value;
                base.RaisePropertyChanged("DisplayText");
            }
        }
        public bool IsInYearView
        {
            get { return _IsInYearView; }
            set
            {
                if (_IsInYearView == value)
                    return;

                _IsInYearView = value;
                base.RaisePropertyChanged("IsInYearView");
            }
        }
        #endregion

        #region Constructor
        public MonthVM()
        {
        }

        public MonthVM(CalendarVM vm)
        {
            this._CalendarViewModel = vm.Copy();
            this._MonthItemHeight = vm.DayItemWidth;
            this._MonthItemWidth = vm.DayItemWidth;
            this._MonthView = new MonthV("Month");
        }

        public MonthVM(CalendarVM vm, String MonthYear)
        {
            this._CalendarViewModel = vm.Copy();
            this._MonthItemHeight = vm.DayItemWidth;
            this._MonthItemWidth = vm.DayItemWidth;
            this._MonthView = new MonthV(MonthYear);
        }
        #endregion

        #region Methods
        #region Copy
        public MonthVM Copy()
        {
            MonthVM vm = new MonthVM();
            vm.CalendarViewModel = CalendarViewModel.Copy();
            vm.MonthView = MonthView;
            vm.Active_ContentHeaderBackground = Active_ContentHeaderBackground;
            vm.Active_ContentHeaderBorderBrush = Active_ContentHeaderBorderBrush;
            vm.Active_ContentHeaderBorderThickness = Active_ContentHeaderBorderThickness;
            vm.Active_ContentHeaderForeground = Active_ContentHeaderForeground;
            vm.Active_ContentBackground = Active_ContentBackground;
            vm.Active_ContentBorderBrush = Active_ContentBorderBrush;
            vm.Active_ContentBorderThickness = Active_ContentBorderThickness;
            vm.MonthItemHeight = MonthItemHeight;
            vm.MonthItemWidth = MonthItemWidth;
            vm.DisplayText = DisplayText;
            vm.IsInYearView = IsInYearView;

            return vm;
        }
        #endregion
        #endregion
    }
}
