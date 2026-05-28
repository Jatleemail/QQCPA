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
using SageLightApplication.Controls.SchedulerView.ViewModel;

namespace SageLightApplication.Controls.SchedulerView
{
    public class ucTimeSlots : ItemsControl
    {
        #region Event Variables
        public event EventHandler Content_Loaded;
        #endregion

        #region Constructor
        public ucTimeSlots()
        {
            DefaultStyleKey = typeof(ucTimeSlots);
            this.Loaded += new RoutedEventHandler(ucTimeSlots_Loaded);
        }
        #endregion

        #region Methods
        #region PopulateTimeSlots
        private void PopulateTimeSlots()
        {
            ObservableCollection<ucTimeSlotItem> _List = new ObservableCollection<ucTimeSlotItem>();
            TimeSlotVM vm = (TimeSlotVM)this.DataContext;

            int LoopMinutes = vm.CalendarViewModel.TimeSlotsPerHour;
            int LoopHours = 24 / (int)vm.CalendarViewModel.HoursPerDay;

            TimeSpan tsStart = new TimeSpan(0, 0, 0);
            TimeSpan tsEnd = new TimeSpan(24, 0, 0);
            TimeSpan tsTimeScale = new TimeSpan(LoopHours, 0, 0);

            while (tsStart < tsEnd)
            {
                ucTimeSlotItem ucTs = new ucTimeSlotItem();
                TimeSlotVM nvm = vm.Copy();

                if (tsStart.Hours == DateTime.Now.Hour)
                {
                    nvm.ActiveBackground = vm.TimeSlotView.CurrentBackground;
                    nvm.ActiveBorderBrush = vm.TimeSlotView.CurrentBorderBrush;
                    nvm.ActiveBorderThickness = vm.TimeSlotView.CurrentBorderThickness;
                }
                else
                {
                    nvm.ActiveBackground = vm.TimeSlotView.ContentBackground;
                    nvm.ActiveBorderBrush = vm.TimeSlotView.ContentBorderBrush;
                    nvm.ActiveBorderThickness = vm.TimeSlotView.ContentBorderThickness;
                }

                switch (tsStart.Hours)
                {
                    case 0:
                        ucTs.BorderThickness = new Thickness(0);
                        nvm.Hour = "12";
                        nvm.Minute = "AM";
                        break;
                    case 12:
                        nvm.Hour = "12";
                        nvm.Minute = "PM";
                        break;
                    default:
                        if (tsStart.Hours > 12)
                        {
                            nvm.Hour = (tsStart.Hours - 12).ToString();
                            nvm.Minute = "00";
                        }
                        else
                        {
                            nvm.Hour = tsStart.Hours.ToString();
                            nvm.Minute = "00";
                        }
                        break;
                }

                ucTs.Height = (nvm.CalendarViewModel.DayItemHeight * LoopMinutes) * LoopHours;
                ucTs.DataContext = nvm;

                _List.Add(ucTs);
                tsStart += tsTimeScale;
            }

            this.ItemsSource = _List;

            Content_Loaded(this, null);
        }
        #endregion   
        #endregion   

        #region Events
        #region ucTimeSlots_Loaded
        private void ucTimeSlots_Loaded(object sender, RoutedEventArgs e)
        {
            PopulateTimeSlots();
        }
        #endregion
        #endregion
    }
}
