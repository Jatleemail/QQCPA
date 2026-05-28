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
using System.Windows.Navigation;
using SageLightApplication.Web.Services;
using SageLightApplication.Lib.Helper;
using SageLightApplication.Lib.Definitions;
using System.Windows.Data;
using System.Collections.ObjectModel;
using SageLightApplication.Web.Models;
using System.ServiceModel.DomainServices.Client;
using SageLightApplication.Models;
using SageLightApplication.Assets.Resources;

namespace SageLightApplication.Views.SystemManagement
{
    public partial class ProjectNumberPage : Page,IProjectControl
    {
        #region 属性
        private string _moduleID = string.Empty;
        private string _modulePath = string.Empty;
        private bool _allowOpen = false;
        private ProjectDomainContext _projectContext = new ProjectDomainContext();
        private ObservableCollection<Proj_NumberRule> _projectCollection = new ObservableCollection<Proj_NumberRule>();
        private ObservableCollection<Proj_NumberRule> _projectList = new ObservableCollection<Proj_NumberRule>();

        private PagedCollectionView _projectCollectionView;
        public PagedCollectionView ProjectCollectionView
        {
            get
            {
                if (_projectCollectionView == null)
                {
                    this._projectCollectionView = new PagedCollectionView(this._projectCollection);
                    this._projectCollectionView.PageSize = 20;
                }
                return _projectCollectionView;
            }
        }
        #endregion
        public ProjectNumberPage()
        {
            InitializeComponent();
            this.DataContext = this;
        }

        // Executes when the user navigates to this page.
        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            if (!WebContext.Current.User.IsAuthenticated)
            {
                //未经验证用户身份
                this.NavigationService.Navigate(new Uri("/Views/DefaultPage.xaml", UriKind.Relative));
            }
            else
            {
                //已验证用户身份
                if (this.NavigationContext.QueryString.ContainsKey("ID"))
                    this._moduleID = this.NavigationContext.QueryString["ID"];

                if (this.NavigationContext.QueryString.ContainsKey("Name"))
                    this.Title = this.NavigationContext.QueryString["Name"];

                if (this.NavigationContext.QueryString.ContainsKey("Path"))
                    this._modulePath = this.NavigationContext.QueryString["Path"];

                if (this.NavigationContext.QueryString.ContainsKey("Open"))
                    this._allowOpen = this.NavigationContext.QueryString["Open"].ToLower() == "true" ? true : false;
            }
        }

        private void Page_Loaded(object sender, RoutedEventArgs e)
        { 
            this.DataContext = this;
            SetButtownStatus();
            SearchProject();
        }

        private void SetButtownStatus() 
        {
            this.ProjectToolbar.CollapsedAllButton();
            this.ProjectToolbar.CreateButton.Visibility = Visibility.Visible;
            this.ProjectToolbar.DeleteButton.Visibility = Visibility.Visible;
            this.ProjectToolbar.ModifyButton.Visibility = Visibility.Visible;
            this.ProjectToolbar.RefreshButton.Visibility = Visibility.Visible;
            this.ProjectToolbar.CancelButton.Visibility = Visibility.Visible;
            this.ProjectToolbar.SaveButton.Visibility = Visibility.Visible;
            this.ProjectToolbar.CreateButton.IsEnabled = true;
            this.ProjectToolbar.DeleteButton.IsEnabled = true;
            this.ProjectToolbar.ModifyButton.IsEnabled = true;
            this.ProjectToolbar.RefreshButton.IsEnabled = true;
            this.ProjectToolbar.CancelButton.IsEnabled = false;
            this.ProjectToolbar.SaveButton.IsEnabled = false;
        }

        private void SetComboBoxData() 
        {

            Binding tempBinding;
            //机构
            ComboBox institutionComboBox = (ComboBox)ProjectDataForm.FindNameInContent("InstitutionIDTextBox");
            institutionComboBox.ItemsSource = CommonDataModel.Instance.Institution;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("InstitutionID");
            tempBinding.Mode = BindingMode.TwoWay;
            institutionComboBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);

            //初始化服务类型列表
            ComboBox serviceTypeComboBox = (ComboBox)ProjectDataForm.FindNameInContent("ServiceTypeIDComboBox");
            serviceTypeComboBox.ItemsSource = DictionaryModel.Instance.ServiceSystemLevel2;

            //初始化文号列表
            ComboBox regionComboBox = (ComboBox)ProjectDataForm.FindNameInContent("RegionComboBox");
            regionComboBox.ItemsSource = CommonDataModel.Instance.Region;
        }

        private void ProjectToolbar_ToolbarAction(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Create)
            {
                CreateData();
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Modify)
            {
                ModifyData();
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Save)
            {
                SaveData();
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Delete)
            {
                if (ProjectGrid.SelectedItem != null)
                {
                    Proj_NumberRule selectItem = ProjectGrid.SelectedItem as Proj_NumberRule;
                    LoadOperation<Proj_NumberRule> lo = _projectContext.Load(this._projectContext.GetFina_NumberRulefoByNumberIDQuery(selectItem.NumberRoleID));
                    lo.Completed += (s, ev) =>
                    {
                        if (lo.Entities.Count() > 0)
                        {
                                MessageBoxResult result = MessageBox.Show(string.Format(PageStrings.ProjectPageNumberRulePage_Deleteing), OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
                                if (result == MessageBoxResult.OK)
                                {
                                    //调用存储过程删除一个项目,如果成功删除，则从数据集合中移除该项目
                                    _projectContext.Proj_NumberRules.Remove(selectItem);

                                    _projectContext.SubmitChanges(c =>
                                    {
                                        if (c.IsComplete)
                                        {
                                            _projectCollectionView.Remove(selectItem);
                                            MessageBox.Show(string.Format(PageStrings.ProjectPageNumberRulePage_DeleteSuccess));
                                        }
                                  }, null);
                                 }
                            else 
                            {
                                MessageBox.Show(string.Format(PageStrings.ProjectPageNumberRulePage_DeleteWaring));
                            }
                        }
                    };
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Refresh)
            {
                RefreshData();
                sampleExpander.IsExpanded = false;
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Cancel)
            {
                CancelEdit();
                sampleExpander.IsExpanded = false;
            }
        }

        private void SearchProject() 
        {
            var load = this._projectContext.Load(this._projectContext.GetProj_NumberRuleQuery());
            load.Completed += new EventHandler(ProListQuery_Completed);   
        }

        private void ProListQuery_Completed(object sender, EventArgs e)
        {
            try
            {
                LoadOperation<Proj_NumberRule> result = (LoadOperation<Proj_NumberRule>)sender;
                this._projectCollection.Clear();
                if (result.TotalEntityCount >= 1)
                {
                    _projectCollection.Clear();
                    IEnumerator<Proj_NumberRule> ie = result.Entities.GetEnumerator();
                    while (ie.MoveNext())
                    {
                        this._projectCollection.Add(ie.Current);
                    }
                    this.ProjectGrid.ItemsSource = ProjectCollectionView;
                    this.ProjectDataForm.CurrentItem = ProjectCollectionView;
                    this.ProjectCollectionView.Refresh();
                }
                else
                {
                    this._projectCollection.Clear();
                }
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.Message);
            }
            myBusyIndicator.IsBusy = false;
        }

        #region 实现IProjectControl接口

        public string ModuleSubID
        {
            get { throw new NotImplementedException(); }
        }

        public int ProjectID
        {
            get
            {
                throw new NotImplementedException();
            }
            set
            {
                throw new NotImplementedException();
            }
        }

        public void CreateData()
        {
                Proj_NumberRule tempccd = new Proj_NumberRule();
                tempccd.CreateUserID = WebContext.Current.User.UserID;
                tempccd.CreateTime = DateTime.Now;
                tempccd.Expression = OtherStrings.Project_NumberRule;
                ProjectDataForm.CurrentItem = tempccd;
                ProjectDataForm.BeginEdit();
                sampleExpander.IsExpanded = true;
                ProjectToolbar.SaveButton.IsEnabled = true;
                ProjectToolbar.CancelButton.IsEnabled = true;
                ProjectToolbar.ModifyButton.IsEnabled = false;
                ProjectToolbar.DeleteButton.IsEnabled = false;
                
        }

        public void ModifyData()
        {
            if (ProjectDataForm.CurrentItem != null)
            {
                ProjectDataForm.BeginEdit();
                sampleExpander.IsExpanded = true;
                ProjectToolbar.SaveButton.IsEnabled = true;
                ProjectToolbar.CreateButton.IsEnabled = false;
                ProjectToolbar.CancelButton.IsEnabled = true;
                ProjectToolbar.DeleteButton.IsEnabled = false;
            }
        }

        public void SaveData()
        {
            this.ProjectDataForm.CommitEdit();
                    if (ProjectDataForm.CurrentItem as Proj_NumberRule != null)
                    {
                        (ProjectDataForm.CurrentItem as Proj_NumberRule).CreateTime = DateTime.Now;
                        (ProjectDataForm.CurrentItem as Proj_NumberRule).CreateUserID = WebContext.Current.User.UserID;
                        (ProjectDataForm.CurrentItem as Proj_NumberRule).Expression = OtherStrings.Project_NumberRule;
                        _projectContext.Proj_NumberRules.Add(ProjectDataForm.CurrentItem as Proj_NumberRule);
                        _projectContext.SubmitChanges(c =>
                        {
                            if (c.HasError)
                            {
                                ErrorWindow.CreateNew(c.Error.InnerException);
                                ProjectToolbar.SaveButton.IsEnabled = true;
                            }
                            else
                            {
                                if (c.IsComplete)
                                {
                                    MessageBox.Show(PageStrings.ProjectPageNumberRulePage_Create, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                                    ProjectToolbar.ModifyButton.IsEnabled = true;
                                    ProjectToolbar.SaveButton.IsEnabled = false;
                                    ProjectToolbar.CancelButton.IsEnabled = false;
                                    ProjectToolbar.DeleteButton.IsEnabled = true;
                                    ProjectToolbar.CreateButton.IsEnabled = true;
                                    ProjectDataForm.CurrentItem = ProjectCollectionView;
                                    sampleExpander.IsExpanded = false;
                                }
                            }
                        }, null);
                    }
                    else
                    {
                        this.ProjectDataForm.CommitEdit();
                        _projectContext.SubmitChanges(c =>
                        {
                            if (c.HasError)
                            {
                                ErrorWindow.CreateNew(c.Error);
                                ProjectToolbar.SaveButton.IsEnabled = true;
                            }
                            else
                            {
                                MessageBox.Show(PageStrings.ProjectPageNumberRulePage_Save, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                                ProjectToolbar.ModifyButton.IsEnabled = true;
                                ProjectToolbar.SaveButton.IsEnabled = false;
                                ProjectToolbar.CancelButton.IsEnabled = false;
                                ProjectToolbar.DeleteButton.IsEnabled = true;
                                ProjectToolbar.CreateButton.IsEnabled = true;
                                sampleExpander.IsExpanded = false;
                            }
                        }, null);
                    }    
        }


        //private void SetControlData()
        //{
        //    ComboBox cbb=ProjectDataForm.FindNameInContent("ServiceTypeIDComboBox") as ComboBox;
        //    ComboBox cbo=ProjectDataForm.FindNameInContent("InstitutionIDTextBox") as ComboBox;
        //    int  lo = this._projectContext.Load(this._projectContext.GetSequenceNumberByServiceTypeIDandInstitutionID(Convert.ToInt32(cbb.SelectedItem),Convert.ToInt32(cbo.SelectedItem));

        //    lo.Completed += (s, ev) =>
        //    {
        //        IEnumerator<Fina_RealPayable> ie = lo.Entities.GetEnumerator();
        //        if (lo.Entities.Count() > 0)
        //        {
        //            RealPayableDataForm.CurrentItem = lo.Entities.FirstOrDefault();
        //            _realPayableAmmout = lo.Entities.FirstOrDefault().Amount;
        //            if (RealPayableDataForm.CurrentItem != null && _financeModulePath != null)
        //                myFileBox.Directory = Path.Combine(this._financeModulePath, (RealPayableDataForm.CurrentItem as Fina_RealPayable).RealPayableID.ToString());
        //        }
        //    };
        //}

        public bool DeleteData()
        {
            return true;
        }

        public void RefreshData()
        {
            SearchProject();
        }

        public void Release()
        {
            throw new NotImplementedException();
        }

        public void StartProject()
        {
            throw new NotImplementedException();
        }

        public void SetFlowProject()
        {
            throw new NotImplementedException();
        }

        public void CancelEdit()
        {
            ProjectDataForm.CancelEdit();
            this.ProjectToolbar.CreateButton.IsEnabled = true;
            this.ProjectToolbar.ModifyButton.IsEnabled = true;
            this.ProjectToolbar.CancelButton.IsEnabled = false;
            this.ProjectToolbar.DeleteButton.IsEnabled = true;
            this.ProjectToolbar.SaveButton.IsEnabled = false;
            ProjectDataForm.CurrentItem = ProjectCollectionView;
        }

        #endregion

        private void ProjectDataForm_ContentLoaded(object sender, DataFormContentLoadEventArgs e)
        {
            SetComboBoxData();
        }

        private void ProjectGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            sampleExpander.IsExpanded = true;
        }
    }
}
