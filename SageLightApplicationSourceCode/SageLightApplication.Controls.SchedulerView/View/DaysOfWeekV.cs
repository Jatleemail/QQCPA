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
    public class DaysOfWeekV
    {
        #region Properties
        public Brush CurrentDateBorderBrush { get; set; }
        public Brush CurrentDateBackground { get; set; }
        public Thickness CurrentDateBorderThickness { get; set; }
        public Brush ContentBackground { get; set; }
        public Brush ContentBorderBrush { get; set; }        
        public Thickness ContentBorderThickness { get; set; }
        #endregion

        #region Constructor
        public DaysOfWeekV()
        {
            LoadView();
        }
        #endregion

        #region Methods
        #region LoadView
        private void LoadView()
        {
            ResourceDictionary rd = FunctionExtensions.LoadResourceDictionary("DaysOfWeek");

            CurrentDateBorderBrush = rd["CurrentDateBorderBrush"] as Brush;
            CurrentDateBackground = rd["CurrentDateBackground"] as Brush;
            CurrentDateBorderThickness = (Thickness)rd["CurrentDateBorderThickness"];
            ContentBackground = rd["ContentBackground"] as Brush;
            ContentBorderBrush = rd["ContentBorderBrush"] as Brush;
            ContentBorderThickness = (Thickness)rd["ContentBorderThickness"];
        }
        #endregion
        #endregion
    }
}
