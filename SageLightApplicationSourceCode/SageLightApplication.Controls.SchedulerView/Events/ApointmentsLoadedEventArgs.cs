using System;
using System.Net;
using System.Windows;
using System.Collections.Generic;
using SageLightApplication.Controls.SchedulerView.ViewModel;

namespace SageLightApplication.Controls.SchedulerView.Events
{
    public delegate void ApointmentsLoadedHandler(object sender, ApointmentsLoadedEventArgs e);

    public class ApointmentsLoadedEventArgs : EventArgs
    {
        #region Variables
        private List<AppointmentVM> _Appointments;
        private List<AppointmentValueVM> _AppointmentValues;
        #endregion

        #region Properties
        public List<AppointmentVM> Appointments { get { return _Appointments; } }
        public List<AppointmentValueVM> AppointmentValues { get { return _AppointmentValues; } }
        #endregion

        #region Constructor
        public ApointmentsLoadedEventArgs(List<AppointmentVM> _Appointments, List<AppointmentValueVM> _AppointmentValues)
        {
            this._Appointments = _Appointments;
            this._AppointmentValues = _AppointmentValues;
        }
        #endregion
    }
}
