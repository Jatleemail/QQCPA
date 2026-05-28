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
using System.Collections.ObjectModel;
using SageLightApplication.Controls.SchedulerView.Utility;
using SageLightApplication.Controls.SchedulerView.ViewModel;

namespace SageLightApplication.Controls.SchedulerView
{
    public class ucMonth : ItemsControl
    {
        #region Variables
        private Grid grdMonthLegend = null;
        #endregion

        #region Event Variables
        public event EventHandler Week_Clicked;
        public event EventHandler Day_Clicked;
        #endregion

        #region Constructor
        public ucMonth()
        {
            DefaultStyleKey = typeof(ucMonth);
            this.Loaded += new RoutedEventHandler(ucMonthContent_Loaded);
        }
        #endregion

        #region Mehtods
        #region OnApplyTemplate
        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();

            grdMonthLegend = (Grid)base.GetTemplateChild("grdMonthLegend");
        }
        #endregion

        #region PopulateContent
        private void PopulateContent()
        {
            MonthVM vm = (MonthVM)this.DataContext;
            ObservableCollection<UIElement> _List = new ObservableCollection<UIElement>();
            DateTime tempDate = new DateTime(vm.CalendarViewModel.CurrentDate.Year, vm.CalendarViewModel.CurrentDate.Month, 1);
            int _DayOffSet = 0;

            if (tempDate.DayOfWeek != System.DayOfWeek.Sunday)
                _DayOffSet = (int)tempDate.DayOfWeek;

            if (!vm.IsInYearView)
            {
                for (int i = 0; i < _DayOffSet; i++)
                {
                    DateTime FirstMonthOffSetDate = new DateTime();

                    if (tempDate.Month == 1)
                        FirstMonthOffSetDate = new DateTime(tempDate.Year - 1, 12, DateTime.DaysInMonth(tempDate.Year - 1, 12) - (_DayOffSet - i));
                    else
                        FirstMonthOffSetDate = new DateTime(tempDate.Year, (tempDate.Month - 1), DateTime.DaysInMonth(tempDate.Year, (tempDate.Month - 1)) - (_DayOffSet - i));

                    MonthVM mvm = new MonthVM(vm.CalendarViewModel);
                    mvm.CalendarViewModel.CurrentDate = FirstMonthOffSetDate;

                    if (i + 1 == _DayOffSet)
                        mvm.DisplayText = Utility.FunctionExtensions.FormatDate(Utility.DateFormat.ShortMonth, FirstMonthOffSetDate) + " " + FirstMonthOffSetDate.Day.ToString();
                    else
                        mvm.DisplayText = FirstMonthOffSetDate.Day.ToString();

                    ucMonthItem mc = new ucMonthItem();
                    mc.DataContext = mvm;
                    mc.Day_Clicked += new EventHandler(Day_Clicked);
                    _List.Add(mc);
                }
            }
            else
            {
                for (int i = 0; i < _DayOffSet; i++)
                {
                    Grid grd = new Grid();
                    grd.Height = vm.MonthItemHeight;
                    grd.Width = vm.MonthItemWidth;
                    _List.Add(grd);
                }
            }

            for (int _DayValue = 1; _DayValue <= DateTime.DaysInMonth(tempDate.Year, tempDate.Month); _DayValue++)
            {
                MonthVM mvm = new MonthVM(vm.CalendarViewModel); 

                tempDate = new DateTime(vm.CalendarViewModel.CurrentDate.Year, vm.CalendarViewModel.CurrentDate.Month, _DayValue);

                mvm.CalendarViewModel.CurrentDate = tempDate;

                if (tempDate.Date == DateTime.Now.Date)
                {
                    mvm.Active_ContentHeaderBackground = vm.MonthView.CurrentDateHeaderBackground;
                    mvm.Active_ContentHeaderBorderBrush = vm.MonthView.CurrentDateHeaderBorderBrush;
                    mvm.Active_ContentHeaderBorderThickness = vm.MonthView.CurrentDateHeaderBorderThickness;
                    mvm.Active_ContentHeaderForeground = vm.MonthView.CurrentDateHeaderForeground;
                    mvm.Active_ContentBackground = vm.MonthView.CurrentDateContentBackground;
                    mvm.Active_ContentBorderBrush = vm.MonthView.CurrentDateContentBorderBrush;
                    mvm.Active_ContentBorderThickness = vm.MonthView.CurrentDateContentBorderThickness;
                }
                else
                {
                    mvm.Active_ContentHeaderBackground = vm.MonthView.HeaderBackground;
                    mvm.Active_ContentHeaderBorderBrush = vm.MonthView.HeaderBorderBrush;
                    mvm.Active_ContentHeaderBorderThickness = vm.MonthView.HeaderBorderThickness;
                    mvm.Active_ContentHeaderForeground = vm.MonthView.HeaderForeground;
                    mvm.Active_ContentBackground = vm.MonthView.ContentBackground;
                    mvm.Active_ContentBorderBrush = vm.MonthView.ContentBorderBrush;
                    mvm.Active_ContentBorderThickness = vm.MonthView.ContentBorderThickness;
                }

                if (_DayValue == 1 && !vm.IsInYearView)
                    mvm.DisplayText = Utility.FunctionExtensions.FormatDate(Utility.DateFormat.ShortMonth, tempDate) + " " + _DayValue.ToString();
                else
                    mvm.DisplayText = _DayValue.ToString();

                ucMonthItem mc = new ucMonthItem();
                mc.DataContext = mvm;
                mc.Day_Clicked += new EventHandler(Day_Clicked);
                _List.Add(mc);
            }

            if (!vm.IsInYearView)
            {
                tempDate = new DateTime(vm.CalendarViewModel.CurrentDate.Year, vm.CalendarViewModel.CurrentDate.Month, DateTime.DaysInMonth(vm.CalendarViewModel.CurrentDate.Year, vm.CalendarViewModel.CurrentDate.Month));
                _DayOffSet = 0;

                if (tempDate.DayOfWeek != System.DayOfWeek.Saturday)
                    _DayOffSet = (int)System.DayOfWeek.Saturday - (int)tempDate.DayOfWeek;

                for (int i = 0; i < _DayOffSet; i++)
                {
                    DateTime LastMonthOffSetDate = new DateTime();

                    if (tempDate.Month == 12)
                        LastMonthOffSetDate = new DateTime(tempDate.Year + 1, 1, i + 1);
                    else
                        LastMonthOffSetDate = new DateTime(tempDate.Year, (tempDate.Month + 1), i + 1);


                    MonthVM mvm = new MonthVM(vm.CalendarViewModel);
                    mvm.CalendarViewModel.CurrentDate = LastMonthOffSetDate;

                    if (i == 0)
                        mvm.DisplayText = Utility.FunctionExtensions.FormatDate(Utility.DateFormat.ShortMonth, LastMonthOffSetDate) + " " + LastMonthOffSetDate.Day.ToString();
                    else
                        mvm.DisplayText = LastMonthOffSetDate.Day.ToString();

                    ucMonthItem mc = new ucMonthItem();
                    mc.DataContext = mvm;
                    mc.Day_Clicked += new EventHandler(Day_Clicked);

                    _List.Add(mc);
                }
            }
            else
            {
                for (int i = 0; i < _DayOffSet; i++)
                {
                    Grid grd = new Grid();
                    grd.Height = vm.MonthItemHeight;
                    grd.Width = vm.MonthItemWidth;
                    _List.Add(grd);
                }
            }

            this.ItemsSource = _List;

            PopulateMonthLegend();
        }
        #endregion

        #region PopulateMonthLegend
        private void PopulateMonthLegend()
        {
            MonthVM vm = (MonthVM)this.DataContext;

            DateTime tempDate = new DateTime(vm.CalendarViewModel.CurrentDate.Year, vm.CalendarViewModel.CurrentDate.Month, 1);
            System.DayOfWeek _FirstDayOfMonth = tempDate.DayOfWeek;
            int _DaysInMonth = DateTime.DaysInMonth(vm.CalendarViewModel.CurrentDate.Year, vm.CalendarViewModel.CurrentDate.Month);

            int _RowCount = 0;
            int _RowsInMonth = 5;

            if (_DaysInMonth == 30 && _FirstDayOfMonth >= System.DayOfWeek.Friday)
                _RowsInMonth++;

            if (_DaysInMonth == 31 && _FirstDayOfMonth >= System.DayOfWeek.Thursday)
                _RowsInMonth++;

            for (int i = 0; i < _RowsInMonth; i++)
            {
                RowDefinition rdm1 = new RowDefinition();
                rdm1.Height = new GridLength(vm.MonthItemWidth);
                grdMonthLegend.RowDefinitions.Add(rdm1);
            }

            for (int _DayValue = 1; _DayValue <= _DaysInMonth; _DayValue++)
            {
                tempDate = new DateTime(vm.CalendarViewModel.CurrentDate.Year, vm.CalendarViewModel.CurrentDate.Month, _DayValue);

                if (tempDate.DayOfWeek == System.DayOfWeek.Sunday || tempDate.Day == 1)
                {
                    Canvas cnv = new Canvas();
                    cnv.Background = vm.MonthView.LegendBackground;
                    cnv.RenderTransformOrigin = new Point(0.5, 0.5);
                    cnv.Width = vm.MonthItemWidth - 20;
                    cnv.Height = 15;
                    cnv.Margin = new Thickness(-33, 18, 0, 0);

                    RotateTransform rt = new RotateTransform();
                    rt.Angle = -90;
                    cnv.RenderTransform = rt;

                    Border brd = new Border();
                    brd.BorderBrush = vm.MonthView.LegendBorderBrush;
                    brd.BorderThickness = vm.MonthView.LegendBorderThickness;
                    brd.Cursor = Cursors.Hand;
                    brd.MouseLeftButtonUp += new MouseButtonEventHandler(Legend_MouseLeftButtonUp);
                    brd.Tag = tempDate;

                    TextBlock tbWeekSpan = new TextBlock();

                    if (tempDate.Day == 1)
                    {
                        int WeekEndDay = (int)System.DayOfWeek.Saturday - (int)tempDate.DayOfWeek;

                        if (WeekEndDay == 0)
                            tbWeekSpan.Text = FunctionExtensions.FormatDate(DateFormat.ShortMonth, tempDate) + " " + tempDate.Day;
                        else
                            tbWeekSpan.Text = FunctionExtensions.FormatDate(DateFormat.ShortMonth, tempDate) + " " + tempDate.Day + " - " + tempDate.AddDays(WeekEndDay).Day;
                    }
                    else
                    {
                        if (tempDate.AddDays(6).Month > vm.CalendarViewModel.CurrentDate.Month || tempDate.AddDays(6).Year > vm.CalendarViewModel.CurrentDate.Year)
                        {
                            int DaysLeftInMonth = DateTime.DaysInMonth(tempDate.Year, tempDate.Month) - tempDate.Day;

                            if (DaysLeftInMonth > 0)
                                tbWeekSpan.Text = FunctionExtensions.FormatDate(DateFormat.ShortMonth, tempDate) + " " + tempDate.Day + " - " + tempDate.AddDays(DaysLeftInMonth).Day;
                            else
                                tbWeekSpan.Text = FunctionExtensions.FormatDate(DateFormat.ShortMonth, tempDate) + " " + tempDate.Day;
                        }
                        else
                            tbWeekSpan.Text = FunctionExtensions.FormatDate(DateFormat.ShortMonth, tempDate) + " " + tempDate.Day + " - " + tempDate.AddDays(6).Day;
                    }

                    tbWeekSpan.HorizontalAlignment = HorizontalAlignment.Center;
                    tbWeekSpan.VerticalAlignment = VerticalAlignment.Bottom;
                    tbWeekSpan.TextAlignment = TextAlignment.Center;
                    tbWeekSpan.Width = vm.MonthItemWidth - 20;
                    tbWeekSpan.Foreground = vm.MonthView.LegendForeground;

                    brd.Tag = tempDate;
                    brd.Child = tbWeekSpan;

                    cnv.Children.Add(brd);

                    Grid.SetRow(cnv, _RowCount);

                    grdMonthLegend.Children.Add(cnv);

                    _RowCount++;
                }
            }
        }
        #endregion
        #endregion

        #region Events
        #region ucMonthContent_Loaded
        private void ucMonthContent_Loaded(object sender, RoutedEventArgs e)
        {
            PopulateContent();
        }
        #endregion

        #region Legend_MouseLeftButtonUp
        private void Legend_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (Week_Clicked != null)
                Week_Clicked((sender as Border).Tag, null);
        }
        #endregion
        #endregion
    }
}
