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

namespace SageLightApplication.Controls.SchedulerView
{
    public class ucAppointmentItem : Control
    {
        #region Variables
        private Button btnSubmit = null;
        #endregion

        #region Event Variables
        public event EventHandler Created;
        public event EventHandler Updated;
        #endregion

        #region Constructor
        public ucAppointmentItem()
        {
            DefaultStyleKey = typeof(ucAppointmentItem);
        }
        #endregion

        #region Methodws
        #region OnApplyTemplate
        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();

            btnSubmit = (Button)base.GetTemplateChild("btnSubmit");
            btnSubmit.Click += new RoutedEventHandler(btnSubmit_Click);
        }
        #endregion

        #region btnSubmit_Click
        private void btnSubmit_Click(object sender, RoutedEventArgs e)
        {
            if ((this.DataContext as AppointmentVM).ID > 0 && Updated != null)
                Updated(this.DataContext, null);
            else if (Created != null)
                Created(this.DataContext, null);

        }
        #endregion
        #endregion
    }
}
