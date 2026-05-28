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
using System.Linq;
using SageLightApplication.Controls.SchedulerView.ViewModel;
using SageLightApplication.Controls.SchedulerView.Panels;

namespace SageLightApplication.Controls.SchedulerView
{
    public class ucAppointment : ucBaseContentControl
    {
        #region Variables
        private bool Tracking = false;
        private Point LastDragXY = new Point();
        private bool ResizeTopReady = false;
        private bool ResizeBottomReady = false;
        private bool Resizing = false;
        private bool Dragging = false;
        private BaseAppointmentPanel Owner = null;
        private CalendarVM cvm = null;
        private bool IsDblClick = false;
        private ChildWindow cw = null;
        private bool AppointmentDirty = false;
        #endregion

        #region Event Variables
        public event EventHandler AppointmentItem_Updated;
        #endregion

        #region Constructor
        public ucAppointment(CalendarVM cvm, BaseAppointmentPanel Owner)
        {
            DefaultStyleKey = typeof(ucAppointment);
            this.cvm = cvm;
            this.Owner = Owner;
            base.MouseLeftButtonDown += new MouseButtonEventHandler(ucAppointment_MouseLeftButtonDown);
            base.MouseLeftButtonUp += new MouseButtonEventHandler(ucAppointment_MouseLeftButtonUp);
            base.MouseMove += new MouseEventHandler(ucAppointment_MouseMove);
            base.MouseDoubleClick += new MouseDblClickHandler(ucAppointment_MouseDoubleClick);
        }
        #endregion

        #region Events
        #region ucAppointment_MouseLeftButtonDown
        private void ucAppointment_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (!IsDblClick)
            {
                this.Opacity = .8;
                Tracking = true;
                LastDragXY = e.GetPosition(this);
                this.Cursor = Cursors.Hand;
                this.CaptureMouse();
            }
        }
        #endregion

        #region ucAppointment_MouseLeftButtonUp
        private void ucAppointment_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            Tracking = false;
            Resizing = false;
            Dragging = false;
            this.Opacity = 1;
            this.Cursor = Cursors.Arrow;
            base.ReleaseMouseCapture();

            if (AppointmentDirty && AppointmentItem_Updated != null)
                AppointmentItem_Updated(this.DataContext, null);

            AppointmentDirty = false;
        }
        #endregion

        #region ucAppointment_MouseMove
        private void ucAppointment_MouseMove(object sender, MouseEventArgs e)
        {
            Point DragXY = e.GetPosition(this);
            AppointmentVM vm = (AppointmentVM)this.DataContext;

            if (this.ActualHeight > cvm.DayItemHeight && !Resizing && !Dragging)
            {
                if (DragXY.Y <= 5 || DragXY.Y >= (this.ActualHeight * .98))
                {
                    this.Cursor = Cursors.SizeNS;

                    if (DragXY.Y <= 5)
                        ResizeTopReady = true;
                    else if (DragXY.Y >= (this.ActualHeight * .98))
                        ResizeBottomReady = true;
                }
                else
                {
                    ResizeTopReady = false;
                    ResizeBottomReady = false;
                    this.Cursor = Cursors.Arrow;
                }
            }

            if (Tracking)
            {
                Resizing = true;

                if (ResizeTopReady)
                {
                    if (DragXY.Y > (LastDragXY.Y + cvm.DayItemHeight) && (this.ActualHeight - cvm.DayItemHeight) > cvm.DayItemHeight)
                    {
                        if ((this.DataContext as AppointmentVM).StartTime + new TimeSpan(0, (60 / (int)cvm.TimeSlotsPerHour), 0) < (this.DataContext as AppointmentVM).EndTime)
                        {
                            (this.DataContext as AppointmentVM).StartTime += new TimeSpan(0, (60 / (int)cvm.TimeSlotsPerHour), 0);
                            LastDragXY = DragXY;
                            Owner.InvalidateMeasure();
                            AppointmentDirty = true;
                        }
                    }
                    else if (DragXY.Y < (LastDragXY.Y - cvm.DayItemHeight))
                    {
                        (this.DataContext as AppointmentVM).StartTime -= new TimeSpan(0, (60 / (int)cvm.TimeSlotsPerHour), 0);
                        LastDragXY = DragXY;
                        Owner.InvalidateMeasure();
                        AppointmentDirty = true;
                    }
                }
                else if (ResizeBottomReady)
                {
                    if (DragXY.Y > (LastDragXY.Y + cvm.DayItemHeight))
                    {
                        (this.DataContext as AppointmentVM).EndTime += new TimeSpan(0, (60 / (int)cvm.TimeSlotsPerHour), 0);
                        LastDragXY = DragXY;
                        Owner.InvalidateMeasure();
                        AppointmentDirty = true;
                    }
                    else if (DragXY.Y < (LastDragXY.Y - cvm.DayItemHeight) && (this.ActualHeight - cvm.DayItemHeight) > cvm.DayItemHeight)
                    {
                        if ((this.DataContext as AppointmentVM).StartTime - new TimeSpan(0, (60 / (int)cvm.TimeSlotsPerHour), 0) < (this.DataContext as AppointmentVM).EndTime)
                        {
                            (this.DataContext as AppointmentVM).EndTime -= new TimeSpan(0, (60 / (int)cvm.TimeSlotsPerHour), 0);
                            LastDragXY = DragXY;
                            Owner.InvalidateMeasure();
                            AppointmentDirty = true;
                        }
                    }
                }
                else
                {
                    Dragging = true;

                    if (DragXY.Y > (LastDragXY.Y + cvm.DayItemHeight))
                    {
                        (this.DataContext as AppointmentVM).StartTime += new TimeSpan(0, (int)(60 / (int)cvm.TimeSlotsPerHour), 0);
                        (this.DataContext as AppointmentVM).EndTime += new TimeSpan(0, (int)(60 / (int)cvm.TimeSlotsPerHour), 0);
                        LastDragXY = DragXY;
                        Owner.InvalidateArrange();
                        AppointmentDirty = true;
                    }
                    else if (DragXY.Y < (LastDragXY.Y - cvm.DayItemHeight))
                    {
                        (this.DataContext as AppointmentVM).StartTime -= new TimeSpan(0, (int)(60 / (int)cvm.TimeSlotsPerHour), 0);
                        (this.DataContext as AppointmentVM).EndTime -= new TimeSpan(0, (int)(60 / (int)cvm.TimeSlotsPerHour), 0);
                        LastDragXY = DragXY;
                        Owner.InvalidateArrange();
                        AppointmentDirty = true;
                    }
                }
            }

        }
        #endregion

        #region ucAppointment_MouseDoubleClick
        private void ucAppointment_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            IsDblClick = true;
            cw = new ChildWindow();
            cw.Unloaded += new RoutedEventHandler(AppointmentItem_Unloaded);
            ucAppointmentItem ai = new ucAppointmentItem();
            ai.Updated += new EventHandler(ai_Updated);
            ai.DataContext = this.DataContext;
            cw.Content = ai;
            cw.Show();
        }
        #endregion

        #region ai_Updated
        private void ai_Updated(object sender, EventArgs e)
        {
            cw.Close();

            if (AppointmentItem_Updated != null)
                AppointmentItem_Updated(sender, e);
        }
        #endregion

        #region AppointmentItem_Unloaded
        private void AppointmentItem_Unloaded(object sender, RoutedEventArgs e)
        {
            IsDblClick = false;
        }
        #endregion
        #endregion
    }
}
