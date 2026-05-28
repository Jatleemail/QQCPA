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
using System.Threading;
using System.ComponentModel;
using System.Collections.Generic;
using SageLightApplication.Lib.Helper;
using SageLightApplication.Lib.Definitions;
using SageLightApplication.Web.Services;

namespace SageLightApplication.TaskManager
{

    public class BaseTaskMgr
    {
        #region 任务池
        private ObservableCollection<TaskInfo> _myTaskPool = new ObservableCollection<TaskInfo>();
        /// <summary>
        /// 任务池，是被动的，被监控的。
        /// </summary>
        public ObservableCollection<TaskInfo> MyTaskPool
        {
            get { return _myTaskPool; }
            set
            {
                _myTaskPool = value;
            }
        }
        /// <summary>
        /// 任务池监控方法
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        void TaskPool_MonitoringMethod()
        {
            if (MyTaskPool != null && MyTaskPool.Count > 0)
            {
                foreach (TaskInfo info in MyTaskPool)
                {
                    if (info != null)
                    {
                        switch (info.TaskType)
                        {
                            case TaskType.Once:
                                ParameterizedThreadStart OncePts = new ParameterizedThreadStart(ExceOnceMethod);
                                Thread OnceT = new Thread(OncePts);
                                OnceT.Start(info);
                                break;
                            case TaskType.Cycle:
                                ParameterizedThreadStart CyclePts = new ParameterizedThreadStart(ExceCycleMethod);
                                Thread CycleT = new Thread(CyclePts);
                                CycleT.Start(info);
                                break;
                            case TaskType.ScheduleOnce:
                                //配置文件中读取
                                TimeSpan CanDelayTimeSpan = new TimeSpan(AppConfigModel.Instance.CanDelayTimeSpan);
                                if (info.StartDateTime - DateTime.Now <= CanDelayTimeSpan)
                                {
                                    ParameterizedThreadStart ScheduleOncePts = new ParameterizedThreadStart(ExceOnceMethod);
                                    Thread ScheduleOnceT = new Thread(ScheduleOncePts);
                                    ScheduleOnceT.Start(info);
                                }
                                break;
                        }
                    }
                }
            }
        }
        
        public void ExceOnceMethod(object obj)
        {
            TaskInfo taskinfo = obj as TaskInfo;
            try
            {
                taskinfo.Handler.Invoke(taskinfo.MyTaskParams);//执行委托
                if (MyTaskPool.Contains(taskinfo))
                {
                    MyTaskPool.Remove(taskinfo);
                }
            }
            catch (Exception ex)
            {
                //线程出现异常，记录日志，结束线程
                ErrorLogWrite("任务编号:" + taskinfo.TaskId + ",线程出现异常，结束线程已经结束：“" + ex.Message + "”。启动用户：" + WebContext.Current.User.UserID);
                Thread.CurrentThread.Abort();
            }
        }
        public void ExceCycleMethod(object obj)
        {
            TaskInfo taskinfo = obj as TaskInfo;
            if (taskinfo != null)
            {
                while (true)
                {
                    try
                    {
                        taskinfo.Handler.Invoke(taskinfo.MyTaskParams);//执行委托
                        Thread.Sleep(taskinfo.TaskTimeSpan);
                        if (MyTaskPool.Contains(taskinfo))
                        {
                            MyTaskPool.Remove(taskinfo);
                        }
                    }
                    catch (Exception ex)
                    {
                        //线程出现异常，记录日志，结束线程
                        ErrorLogWrite("任务编号:" + taskinfo.TaskId + ",线程出现异常，结束线程已经结束：“" + ex.Message + "”。启动用户：" + WebContext.Current.User.UserID);
                        Thread.CurrentThread.Abort();
                        break;
                    }
                }
            }
        }
        
        #endregion
        #region 构建虚方法

        public virtual void StartTaskMgrService()
        {
            try
            {
                Thread t = new Thread(new ThreadStart(Start));
                t.Start();
            }
            catch (Exception ex)
            {
                //任务管理器启动失败，记录日志
                ErrorLogWrite("任务管理器启动失败。启动用户：" + WebContext.Current.User.UserID);
            }
        }
        public void Start()
        {
            while (true)
            {
                try
                {
                    TaskPool_MonitoringMethod();
                }
                catch
                {
                    //任务管理器出现异常关闭，记录日志
                    ErrorLogWrite("任务管理器出现异常关闭。启动用户：" + WebContext.Current.User.UserID);
                    break;
                }
                Thread.Sleep(5000);
            }
        }
        void ErrorLogWrite(object msg)
        {
            if (msg != null)
            {
                //ErrorLogServiceReference.ErrorLogServiceSoapClient client = new ErrorLogServiceReference.ErrorLogServiceSoapClient();
                //client.WriteErrorLogAsync(msg);
            }
        }
        /// <summary>
        /// 创建任务
        /// </summary>
        public virtual TaskInfo OnCreateTask(Guid taskid,TaskType tasktype, TimeSpan tasktimespan, DateTime start, List<TaskParams> listp)
        {
            TaskInfo info = new TaskInfo();
            info.TaskId = taskid;
            info.TaskType = tasktype;
            info.TaskTimeSpan = tasktimespan;
            info.StartDateTime = start;
            if (listp != null)
            {
                info.MyTaskParams.Clear();
                info.MyTaskParams.AddRange(listp);
            }
            return info;
        }
        /// <summary>
        /// 向任务池中添加任务
        /// </summary>
        /// <param name="info">任务实体</param>
        public virtual void OnAddToTaskPool(TaskInfo info)
        {
            MyTaskPool.Add(info);
        }
        #endregion


        public event PropertyChangedEventHandler PropertyChanged;

        public void OnPropertyChanged(string propertyName)
        {
            if (PropertyChanged != null)
            {
                PropertyChanged(this, new PropertyChangedEventArgs(propertyName));
            }
        }
    }
}
