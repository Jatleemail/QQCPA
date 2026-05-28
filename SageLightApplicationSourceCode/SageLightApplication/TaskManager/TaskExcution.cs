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
using System.Threading;

namespace SageLightApplication.TaskManager
{
    public class TaskExcution : BaseTaskMgr
    {
        public TaskExcution()
        {
            //启动任务管理器
            StartTaskMgrService();
        }
        public override void StartTaskMgrService()
        {
            base.StartTaskMgrService();
        }
        public override TaskInfo OnCreateTask(Guid taskid, TaskType tasktype, TimeSpan tasktimespan, DateTime start, List<TaskParams> listp)
        {
            return base.OnCreateTask(taskid,tasktype, tasktimespan, start,listp);
        }
        public override void OnAddToTaskPool(TaskInfo info)
        {
            base.OnAddToTaskPool(info);
        }
    }
}
