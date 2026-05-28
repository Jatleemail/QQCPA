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

namespace SageLightApplication.Views.ProjectManagement
{
    /// <summary>
    /// 记录基本搜索和高级搜索条件
    /// </summary>
    public class ProjectSearchCondition
    {
        private int _institution;

        public int Institution
        {
            get { return _institution; }
            set { _institution = value; }
        }

        private int _serviceFistLevel;

        public int ServiceFistLevel
        {
            get { return _serviceFistLevel; }
            set { _serviceFistLevel = value; }
        }

        private int _serviceSecondLevel;

        public int ServiceSecondLevel
        {
            get { return _serviceSecondLevel; }
            set { _serviceSecondLevel = value; }
        }

        private string _status;

        public string Status
        {
            get { return _status; }
            set { _status = value; }
        }

        private string _projectNum;

        public string ProjectNum
        {
            get { return _projectNum; }
            set { _projectNum = value; }
        }

        private string _projectName;

        public string ProjectName
        {
            get { return _projectName; }
            set { _projectName = value; }
        }

        private DateTime _beginTime;

        public DateTime BeginTime
        {
            get { return _beginTime; }
            set { _beginTime = value; }
        }

        private DateTime _endTime;

        public DateTime EndTime
        {
            get { return _endTime; }
            set { _endTime = value; }
        }

        private string _projecManager;

        public string ProjecManager
        {
            get { return _projecManager; }
            set { _projecManager = value; }
        }

        private string _projectAssistant;

        public string ProjectAssistant
        {
            get { return _projectAssistant; }
            set { _projectAssistant = value; }
        }

        private string _sales;

        public string Sales
        {
            get { return _sales; }
            set { _sales = value; }
        }

        private string _workMethod;

        public string WorkMethod
        {
            get { return _workMethod; }
            set { _workMethod = value; }
        }

    }
}
