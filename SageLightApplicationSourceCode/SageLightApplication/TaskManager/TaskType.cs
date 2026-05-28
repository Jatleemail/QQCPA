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

namespace SageLightApplication.TaskManager
{
    public enum TaskType
    {
        /// <summary>
        /// 只执行一次
        /// </summary>
        Once = 0,
        /// <summary>
        /// 轮循执行，设置时间间隔
        /// </summary>
        Cycle = 1,
        /// <summary>
        /// 定期执行
        /// </summary>
        ScheduleOnce = 2
    }
}
