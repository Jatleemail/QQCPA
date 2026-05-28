using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using SageLightApplication.Helpers;
using SageLightApplication.Web.Services;
using SageLightApplication.Lib.Helper;
using SageLightApplication.Web.Models;
using System.ServiceModel.DomainServices.Client;
using SageLightApplication.Assets.Resources;

namespace SageLightApplication.Views.SystemManagement
{
    public partial class WorkFlowFormTypeWindow : ChildWindow
    {
        #region 属性
        private string _moduleID = string.Empty;
        public string ModuleID
        {
            get { return _moduleID; }
            set { _moduleID = value; }
        }

        private FlowDomainContext _fdc;
        public FlowDomainContext Fdc
        {
            get { return _fdc; }
            set { _fdc = value; }
        }

        private DataForm _myDataForm;
        #endregion

        #region 构造函数
        public WorkFlowFormTypeWindow()
        {
            InitializeComponent();
            myToolbar.ToolbarAction += new Controls.Toolbar.ToolbarClick(myToolbar_ToolbarAction);
        }

        public WorkFlowFormTypeWindow(DataForm dataform)
        {
            InitializeComponent();
            _myDataForm = dataform;
            LayoutRoot.Children.Insert(0, _myDataForm);
            Grid.SetRow(_myDataForm, 1);
            _myDataForm.Visibility = Visibility.Visible;
            myToolbar.ToolbarAction += new Controls.Toolbar.ToolbarClick(myToolbar_ToolbarAction);
        }
        #endregion

        #region 内容代码
        /// <summary>
        /// 控制菜单控件
        /// </summary>
        private void SetToobar()
        {
            bool[] _userPermissions = GetUserPermission.GetModulePermission(_moduleID);
            myToolbar.CollapsedAllButton();
            if (_userPermissions[1])
            {
                //无新增权限
                myToolbar.CreateButton.Visibility = System.Windows.Visibility.Visible;
                myToolbar.SaveButton.Visibility = System.Windows.Visibility.Visible;
            }
            if (_userPermissions[2])
            {
                //无修改权限
                myToolbar.ModifyButton.Visibility = System.Windows.Visibility.Visible;
                myToolbar.SaveButton.Visibility = System.Windows.Visibility.Visible;
            }
            if (_userPermissions[3])
            {
                //无删除权限
                myToolbar.DeleteButton.Visibility = System.Windows.Visibility.Visible;
            }           
            //初始化操作按钮状态
            SetButtonStatus();
        }


        /// <summary>
        /// 初始化操作按钮状态
        /// </summary>
        private void SetButtonStatus()
        {
            myToolbar.SaveButton.IsEnabled = true;
            myToolbar.CancelButton.IsEnabled = false;
            if (this._fdc.HasChanges) myToolbar.CancelButton.IsEnabled = true;
            myBusyIndicator.IsBusy = false;
        }

        /// <summary>
        /// 保存流程信息
        /// </summary>
        /// <param name="currentFB"></param>
        private void SaveData(Flow_FormType currentFB)
        {
            try
            {
                Flow_FormType fb;
                this._myDataForm.CommitEdit();
                if (currentFB.FormTypeID == -1)
                {
                    //生成用户代码
                    fb = currentFB;

                    this._fdc.Flow_FormTypes.Add(fb);
                    this._fdc.SubmitChanges(SubmitCallback, null);
                }
                else
                {
                    //修改用户信息
                    this._fdc.SubmitChanges(SubmitCallback, null);
                }
            }
            catch (Exception ex)
            {
                this._myDataForm.CancelEdit();
                ErrorWindow.CreateNew(ex.ToString());
            }
        }

        /// <summary>
        /// 提交返回操作
        /// </summary>
        /// <param name="submitOperation"></param>
        private void SubmitCallback(SubmitOperation submitOperation)
        {
            myBusyIndicator.IsBusy = false;
            if (submitOperation != null)
            {
                if (submitOperation.IsComplete)
                {
                    if (submitOperation.HasError)
                    {
                        MessageBox.Show(submitOperation.Error.Message, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                    }
                    else
                    {
                        MessageBox.Show(PageStrings.WorkflowPage_FormTypeSaveCompleted, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        SetButtonStatus();
                    }
                }
            }
        }
        #endregion

        #region 页面事件处理
        /// <summary>
        /// 触发Toolbar事件
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void myToolbar_ToolbarAction(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Save)
            {
                //判断保存表单还是流程
                if (_myDataForm.ValidateItem())
                {
                    myBusyIndicator.IsBusy = true;
                    SaveData(_myDataForm.CurrentItem as Flow_FormType);
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Cancel)
            {
                _myDataForm.CancelEdit();
                SetButtonStatus();
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Back)
            {
                _myDataForm.CancelEdit();
                this.DialogResult = false;
            }
        }

        private void ChildWindow_Loaded(object sender, RoutedEventArgs e)
        {
            SetToobar();
        }
        #endregion

    }
}

