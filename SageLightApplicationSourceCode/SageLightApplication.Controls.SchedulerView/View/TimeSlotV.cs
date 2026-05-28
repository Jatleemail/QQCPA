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
using SageLightApplication.Controls.SchedulerView.Utility;

namespace SageLightApplication.Controls.SchedulerView.View
{
    public class TimeSlotV
    {
        #region Properties
        public Brush ContentBackground { get; set; }
        public Brush ContentBorderBrush { get; set; }
        public Thickness ContentBorderThickness { get; set; }
        public Brush CurrentBackground { get; set; }
        public Brush CurrentBorderBrush { get; set; }
        public Thickness CurrentBorderThickness { get; set; }
        public Brush DayTimeSlotBorderBrush { get; set; }
        public Thickness DayTimeSlotBorderThickness { get; set; }
        public Brush ContentForeground { get; set; }
        #endregion

        #region Constructor
        public TimeSlotV(string DayWeek)
        {
            LoadView(DayWeek);
        }
        #endregion

        #region Methods
        #region LoadView
        private void LoadView(string DayWeek)
        {
            ResourceDictionary rd = FunctionExtensions.LoadResourceDictionary(DayWeek + "_TimeSlot");

            ContentBackground = rd["ContentBackground"] as Brush;
            ContentBorderBrush = rd["ContentBorderBrush"] as Brush;
            ContentBorderThickness = (Thickness)rd["ContentBorderThickness"];
            CurrentBackground = rd["CurrentBackground"] as Brush;
            CurrentBorderBrush = rd["CurrentBorderBrush"] as Brush;
            CurrentBorderThickness = (Thickness)rd["CurrentBorderThickness"];
            DayTimeSlotBorderBrush = rd["DayTimeSlotBorderBrush"] as Brush;
            DayTimeSlotBorderThickness = (Thickness)rd["DayTimeSlotBorderThickness"];
            ContentForeground = rd["ContentForeground"] as Brush;
        }
        #endregion
        #endregion
    }
}
