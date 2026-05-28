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
    public class WeekV
    {
        #region Properties
        public Brush CurrentDateBorderBrush = null;
        public Thickness CurrentDateBorderThickness = new Thickness(0);
        public DayV DayView = null;
        #endregion

        #region Constructor
        public WeekV()
        {
            LoadView();
        }
        #endregion

        #region Methods
        #region LoadView
        private void LoadView()
        {
            DayView = new DayV();
            DayView.LoadView();

            ResourceDictionary rd = FunctionExtensions.LoadResourceDictionary("Week");

            CurrentDateBorderBrush = rd["CurrentDateBorderBrush"] as Brush;
            CurrentDateBorderThickness = (Thickness)rd["CurrentDateBorderThickness"];
            DayView.ContentBorderThickness = (Thickness)rd["ContentBorderThickness"];
            DayView.ContentBorderBrush = rd["ContentBorderBrush"] as Brush;
        }
        #endregion
        #endregion
    }
}
