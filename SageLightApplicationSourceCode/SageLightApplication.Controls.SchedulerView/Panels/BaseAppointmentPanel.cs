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
using SageLightApplication.Controls.SchedulerView.ViewModel;

namespace SageLightApplication.Controls.SchedulerView.Panels
{
    public class BaseAppointmentPanel : Panel
    {
        #region Dependency Variables
        private static readonly DependencyProperty CalendarViewModelProperty = DependencyProperty.RegisterAttached("CalendarViewModel", typeof(CalendarVM), typeof(AppointmentItemsExtPanel), null);
        #endregion

        #region Dependency Properties
        public CalendarVM CalendarViewModel
        {
            get { return (CalendarVM)base.GetValue(CalendarViewModelProperty); }
            set { base.SetValue(CalendarViewModelProperty, value); }
        }
        #endregion
    }
}
