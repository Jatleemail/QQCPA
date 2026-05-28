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
using System.Collections.Generic;

namespace SageLightApplication.TaskManager
{
    #region 公布的委托
    public delegate void SageTasksHandler(List<TaskParams> p);
    #endregion
    public class TaskInfo
    {
        private Guid taskId;
        /// <summary>
        /// 任务ID
        /// </summary>
        public Guid TaskId
        {
            get { return taskId; }
            set { taskId = value; }
        }
        private TaskType taskType;
        /// <summary>
        /// 任务类型
        /// </summary>
        public TaskType TaskType
        {
            get { return taskType; }
            set { taskType = value; }
        }
        private TimeSpan taskTimeSpan;
        /// <summary>
        /// 当TaskType为Cycle时，设置的时间间隔；
        /// 当TaskType为ScheduleCycle时，设置定期执行中的时间间隔
        /// </summary>
        public TimeSpan TaskTimeSpan
        {
            get { return taskTimeSpan; }
            set { taskTimeSpan = value; }
        }
        private DateTime _startDateTime;
        /// <summary>
        /// 当TaskType为ScheduleOnce时，设置的开始时间
        /// </summary>
        public DateTime StartDateTime
        {
            get { return _startDateTime; }
            set { _startDateTime = value; }
        }
        /// <summary>
        /// 执行的委托
        /// </summary>
        public SageTasksHandler Handler
        {
            get;
            set;
        }
        private List<TaskParams> _myTaskParams = new List<TaskParams>();
        /// <summary>
        /// 实现方法的参数
        /// </summary>
        public List<TaskParams> MyTaskParams
        {
            get { return _myTaskParams; }
            set { _myTaskParams = value; }
        }
    }
}
