using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;
using System.Collections.ObjectModel;
using SageLightApplication.Web.Services;
using SageLightApplication.Web.Models;
using System.ServiceModel.DomainServices.Client;
using System.Collections;
using SageLightApplication.Models;
using System.Windows.Data;
using SageLightApplication.Lib.Definitions;
using SageLightApplication.Assets.Resources;
using SageLightApplication.Helpers;
using System.IO;

namespace SageLightApplication.Views.FinanceManagement
{
    public partial class RealCollectionInfoPage : Page,IFinanceControl
    {
        #region 属性
        public string ModuleID = string.Empty;
        private string _receivedModulePath = string.Empty;
        private bool _allowOpen = false;
        private string _moduleName;
        private FinanceDomainContext _financeDomainService = new FinanceDomainContext();
        List<ComboBox> temp = new List<ComboBox>();
        List<ComboBox> temps = new List<ComboBox>();
        List<Fina_HasReceived> tempHasReceived = new List<Fina_HasReceived>();
        ComboBox contractComboBox;
        ComboBox projectComboBox;
        //临时存储金额textBox
        List<TextBox> txtAmmout=new List<TextBox>();
        //临时存储付款标题
        List<TextBox> txtTitle=new List<TextBox>();
        //临时存储付款描述
        List<TextBox> txtDescription = new List<TextBox>();
        //临时存储合同名称
        List<ComboBox> comContract = new List<ComboBox>();
        //临时存储的项目Combox
        List<ComboBox> projectsComboBox = new List<ComboBox>();
        //全局变量实付金额付款
        public decimal? _realRevicedAmmout = 0;

        private double _errorDataFormRHight;

        private int _realCollectionID;

        private AmountError _ammountError = new AmountError();

        public int RealCollectionID
        {
            get { return _realCollectionID; }
            set { _realCollectionID = value; }
        }

        private decimal _hasAmount;

        public decimal HasAmount
        {
            get { return _hasAmount; }
            set { _hasAmount = value; }
        }
        private decimal _allAmount;

        public decimal AllAmount
        {
            get { return _allAmount; }
            set { _allAmount = value; }
        }

        private int _newRealCollectionID;

        public int NewRealCollectionID
        {
            get { return _newRealCollectionID; }
            set { _newRealCollectionID = value; }
        }

        private int _contractID;

        public int ContractID
        {
            get { return _contractID; }
            set { _contractID = value; }
        }

        //项目名称
        public ObservableCollection<viewProjectInfo> _projectNameList;
        //已收信息
        public ObservableCollection<Fina_HasReceived> _hasReivedList = new ObservableCollection<Fina_HasReceived>();
        //实收信息
        public ObservableCollection<Fina_RealCollection> _realCollectionList =
            new ObservableCollection<Fina_RealCollection>();
        private PagedCollectionView _realCollectionView;
        /// <summary>
        /// 实收列表信息
        /// </summary>
        public PagedCollectionView RealCollectionView
        {
            get
            {
                if (_realCollectionView == null)
                {
                    this._realCollectionView = new PagedCollectionView(this._realCollectionList);
                    this._realCollectionView.PageSize = 20;
                }
                return _realCollectionView;
            }
        }
        #endregion

        #region 设置数据初始化
        public RealCollectionInfoPage()
        {
            InitializeComponent();
            this.DataContext = this;
        }

        // 当用户导航到此页面时执行。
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
                    this.ModuleID = this.NavigationContext.QueryString["ID"];

                if (this.NavigationContext.QueryString.ContainsKey("Name"))
                    this.Title = this.NavigationContext.QueryString["Name"];

                if (this.NavigationContext.QueryString.ContainsKey("Path"))
                    this._receivedModulePath = this.NavigationContext.QueryString["Path"];

                if (this.NavigationContext.QueryString.ContainsKey("Open"))
                    this._allowOpen = this.NavigationContext.QueryString["Open"].ToLower() == "true" ? true : false;

                if (this.NavigationContext.QueryString.ContainsKey("RealCollectionID"))
                    int.TryParse(this.NavigationContext.QueryString["RealCollectionID"], out this._realCollectionID);
            }
        }

        private void SetToolbar()
        {
            //todo： 超级用户权限控制
            if (WebContext.Current.User.isSupperUser)
            {
                InitButtonStatus();
            }
            else 
            {
                RealCollectionToolbar.CollapsedAllButton();
                RealCollectionToolbar.RefreshButton.Visibility = Visibility.Visible;
                bool[] _userPermissions = GetUserPermission.GetModulePermission(ModuleID);
                if (_userPermissions[1])
                {
                    //有新增权限
                    RealCollectionToolbar.CreateButton.Visibility = Visibility.Visible;
                    RealCollectionToolbar.SaveButton.Visibility = Visibility.Visible;
                }
                if (_userPermissions[2])
                {
                    //有修改权限
                    RealCollectionToolbar.ModifyButton.Visibility = Visibility.Visible;
                    RealCollectionToolbar.SaveButton.Visibility = Visibility.Visible;
                }
                if (_userPermissions[3])
                {
                    //有删除权限
                    RealCollectionToolbar.DeleteButton.Visibility = Visibility.Visible;
                }
            }
            RealCollectionToolbar.CancelButton.Visibility = Visibility.Visible;
            RealCollectionToolbar.RefreshButton.Visibility = Visibility.Visible;
            RealCollectionToolbar.BackButton.Visibility = Visibility.Visible;
        }

        private void InitButtonStatus() 
        {
            this.RealCollectionToolbar.CollapsedAllButton();
            this.RealCollectionToolbar.CreateButton.Visibility = Visibility.Visible;
            this.RealCollectionToolbar.CreateButton.IsEnabled = true;
            this.RealCollectionToolbar.CancelButton.Visibility = Visibility.Visible;
            this.RealCollectionToolbar.CancelButton.IsEnabled = false;
            this.RealCollectionToolbar.BackButton.Visibility = Visibility.Visible;
            this.RealCollectionToolbar.BackButton.IsEnabled = true;
            this.RealCollectionToolbar.DeleteButton.Visibility = Visibility.Visible;
            this.RealCollectionToolbar.DeleteButton.IsEnabled = true;
            this.RealCollectionToolbar.ModifyButton.Visibility = Visibility.Visible;
            this.RealCollectionToolbar.ModifyButton.IsEnabled=true;
            this.RealCollectionToolbar.SaveButton.Visibility = Visibility.Visible;
            this.RealCollectionToolbar.SaveButton.IsEnabled = false;
        }

        //校验金额
        private void ReceiveableValidate()
        {
            DataGrid tempDataGrid = this.ListDataGrid;
            decimal totalMoney = 0;
            foreach (Fina_HasReceived temp in tempDataGrid.ItemsSource)
            {
                TextBox tt = (TextBox)tempDataGrid.Columns[1].GetCellContent(temp).FindName("Amount");
                decimal money=0;
                if (decimal.TryParse(tt.Text, out money))
                {
                    totalMoney = money + totalMoney;
                }
                
            }
            if (this.RealCollectionInfoDataForm.CurrentItem != null)
            {
                Fina_RealCollection tempFR = (Fina_RealCollection)this.RealCollectionInfoDataForm.CurrentItem;
                _realRevicedAmmout =tempFR.Amount;
            }
            if (totalMoney != _realRevicedAmmout)
            {
                TextBlock tbWarning = (TextBlock)WarningDataform.FindNameInContent("tbWarning");
                tbWarning.Text =PageStrings.ReceiveablePage_RealCollectionAmountWaring;
            }
            else
            {
                TextBlock tbWarning = (TextBlock)WarningDataform.FindNameInContent("tbWarning");
                tbWarning.Text = null;
            }
        }

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            SetToolbar();
            SetInitRealCollection();
            this.ListDataGrid.CancelEdit();
            this.RealCollectionInfoDataForm.IsReadOnly = true ;
           this.WarningDataform.CurrentItem = _ammountError;
            SetFileBox();
            this.DataContext = this;
            if (_realCollectionID < 0)
            {
                this.RealCollectionToolbar.ModifyButton.IsEnabled = false;
                this.RealCollectionToolbar.SaveButton.IsEnabled = true;
                this.RealCollectionToolbar.CancelButton.IsEnabled = false;
                this.RealCollectionToolbar.DeleteButton.IsEnabled = false;
            }
        }

        //设置DataGrid初始化状态
        private void SetGridControlData()
        {
            LoadOperation<Fina_HasReceived> lo = _financeDomainService.Load(this._financeDomainService.GetFina_HasReceiveByRealCollectionIDQuery(_realCollectionID));
            lo.Completed += (s, ev) =>
            {
                IEnumerator<Fina_HasReceived> ie = lo.Entities.GetEnumerator();
                _hasReivedList.Clear();
                if (lo.Entities.Count() > 0)
                {
                    while (ie.MoveNext())
                    {
                        _hasReivedList.Add(ie.Current);
                    }
                    this.ListDataGrid.ItemsSource = _hasReivedList;
                    _errorDataFormRHight = this.WarningDataform.ActualHeight;
                }
            };
        }

        private void SetInitRealCollection() 
        {
            var load = this._financeDomainService.Load(this._financeDomainService.GetFina_RealCollectionByRealCollectionByIDQuery(_realCollectionID));
            load.Completed += new EventHandler(load_Completed);
        }

        #endregion

        /// <summary>
        /// 对实收信息进行处理
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void load_Completed(object sender, EventArgs e)
        {
            try
            {
                LoadOperation<Fina_RealCollection> result = (LoadOperation<Fina_RealCollection>)sender;
                this._realCollectionList.Clear();
                if (result.TotalEntityCount >= 1)
                {
                    _realCollectionList.Clear();
                    foreach(Fina_RealCollection realCollection in result.Entities)
                    {
                        this._realCollectionList.Add(realCollection);
                        _hasAmount =(decimal) realCollection.Amount;
                    }
                    this.RealCollectionInfoDataForm.ItemsSource = _realCollectionList;
                    //todo：myFileBox权限控制
                    if (RealCollectionInfoDataForm.CurrentItem != null && _receivedModulePath != null)
                        myFileBox.Directory = Path.Combine(this._receivedModulePath, (RealCollectionInfoDataForm.CurrentItem as Fina_RealCollection).RealCollectionID.ToString()).Replace("\\","/");
                    this.RealCollectionView.Refresh();
                }
                else
                {
                    this._realCollectionList.Clear();
                }
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.Message);
            }
        }

        public string ModuleSubID
        {
            get { throw new NotImplementedException(); }
        }

        public void CreateData()
        {
            Fina_HasReceived fina = new Fina_HasReceived();
            fina.RealCollectionID = _realCollectionID;
            fina.CreateTime = DateTime.Now;
            fina.CreateUserID = WebContext.Current.User.UserID;
            fina.BalanceAmount = 0;
            _hasReivedList.Add(fina);
            ListDataGrid.BeginEdit();
            tempHasReceived.Add(fina);
            SetComboBoxStatus(true);
        }

        public void ModifyData()
        {
            //this.ListDataGrid.IsReadOnly = false;
            this.ListDataGrid.BeginEdit();
            SetComboBoxStatus(true);
        }

        private void SetComboBoxStatus(bool isrn)
        {
            foreach (ComboBox cbo in temp)
            {
                cbo.IsEnabled = isrn;
            }
            foreach (ComboBox cbb in temps)
            {
                cbb.IsEnabled = isrn;
            }
            foreach (TextBox txt in txtAmmout)
            {
                txt.IsEnabled = isrn;
            }
            foreach (TextBox txtTtl in txtTitle)
            {
                txtTtl.IsEnabled = isrn;
            }
            foreach (TextBox txtDes in txtDescription)
            {
                txtDes.IsEnabled = isrn;
            } 
        }

       public void SaveData()
        {
                foreach (Fina_HasReceived fh in tempHasReceived)
                {
                    if (fh.ContractID == null || fh.ProjectID == null || fh.Amount==null || fh.Title ==null)
                    {
                        this.WarningDataform.Visibility = Visibility.Visible;
                        TextBlock tbWarning = (TextBlock)WarningDataform.FindNameInContent("tbCompleteWarning");
                        tbWarning.Text =PageStrings.RealCollectionInfoPage_SaveWaring;
                        SetComboBoxStatus(true);
                        this.ListDataGrid.IsReadOnly = false;
                    }
                    else 
                    {
                        TextBlock tbWarning = (TextBlock)WarningDataform.FindNameInContent("tbCompleteWarning");
                        tbWarning.Text = null;
                        
                    }
                }
            ReceiveableValidate();
            if (RealCollectionInfoDataForm.ValidateItem() && ListDataGrid.IsValid && WarningDataform.ValidateItem())
            {
                //提交更改
                this.RealCollectionInfoDataForm.CommitEdit();
                this.ListDataGrid.CommitEdit();
                SetComboBoxStatus(false);
                //如果是新建实付
                if ((RealCollectionInfoDataForm.CurrentItem as Fina_RealCollection).RealCollectionID == 0)
                {
                    (RealCollectionInfoDataForm.CurrentItem as Fina_RealCollection).CreateTime = DateTime.Now;
                    (RealCollectionInfoDataForm.CurrentItem as Fina_RealCollection).CreateUserID = WebContext.Current.User.UserID;
                    _financeDomainService.Fina_RealCollections.Add(RealCollectionInfoDataForm.CurrentItem as Fina_RealCollection);

                    _financeDomainService.SubmitChanges(c =>
                    {
                        if (c.HasError)
                        {
                            ErrorWindow.CreateNew(c.Error);
                        }
                        else
                        {
                            if (c.IsComplete)
                            {
                                _newRealCollectionID = (RealCollectionInfoDataForm.CurrentItem as Fina_RealCollection).RealCollectionID;
                                RealCollectionID = _newRealCollectionID;
                                //将ID号
                                if (tempHasReceived.Count() >= 1)
                                {
                                    foreach (Fina_HasReceived fh in tempHasReceived)
                                    {
                                        fh.RealCollectionID = _newRealCollectionID;
                                        _financeDomainService.Fina_HasReceiveds.Add(fh);
                                    }
                                }
                                //提交
                                _financeDomainService.SubmitChanges(x =>
                                {
                                    if (x.HasError)
                                    {
                                        ErrorWindow.CreateNew(x.Error);
                                        RealCollectionToolbar.SaveButton.IsEnabled = false;
                                    }
                                    else if (x.IsComplete)
                                    {
                                        MessageBox.Show(PageStrings.RealCollectionInfoPageSaveCompleted, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                                        tempHasReceived.Clear();
                                    }

                                }, null);
                            }
                        }
                    }, null);
                    SetComboBoxStatus(false);
                    this.ListDataGrid.IsReadOnly = true;
                }
                else
                {
                    //如果添加了新的已付信息
                    if (tempHasReceived.Count() >= 1)
                    {
                        foreach (Fina_HasReceived fh in tempHasReceived)
                        {
                            _financeDomainService.Fina_HasReceiveds.Add(fh);
                        }
                    }
                    _financeDomainService.SubmitChanges(c =>
                    {
                        if (c.HasError)
                        {
                            ErrorWindow.CreateNew(c.Error);
                            RealCollectionToolbar.SaveButton.IsEnabled = true;
                            RealCollectionToolbar.CancelButton.IsEnabled = true;
                        }
                        else
                        {
                            MessageBox.Show(PageStrings.RealCollectionInfoPageSaveCompleted, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                            RealCollectionID = (this.RealCollectionInfoDataForm.CurrentItem as Fina_RealCollection).RealCollectionID;
                            this.RealCollectionToolbar.SaveButton.IsEnabled = false;
                            tempHasReceived.Clear();
                        }
                    }, null);
                    SetComboBoxStatus(false);
                    this.ListDataGrid.IsReadOnly = true;
                }
            }
        }

       //校验金额
       private void PayableValidates()
       {
           DataGrid tempDataGrid = this.ListDataGrid;
           decimal? contractTotalMoney = 0;
           //合同ID
           int cid = 0;
           int pid = 0;
           int hid = 0;
           //校验项目（已付款项金额+录入付款金额）是否等于（项目应付金额）
           Fina_HasReceived selected = tempDataGrid.SelectedItem as Fina_HasReceived;
           if (selected != null)
           {
               cid = Convert.ToInt32(selected.ContractID);
               pid = Convert.ToInt32(selected.ProjectID);
               hid = Convert.ToInt32(selected.HasReceivedID);
               if (selected.ContractID != 0 && pid != 0)
               {
                   _financeDomainService.Get_ContractTotalReceiveableMoney(pid,hid, c =>
                   {
                       if (c.IsComplete)
                       {
                           //c[0]应付c[1]已付
                           decimal[] _projectPayableAndHasReceiveable = c.Value;
                           //如果是新建
                           if (RealCollectionID == -1)
                           {
                               foreach (Fina_HasReceived myTemp in tempDataGrid.ItemsSource)
                               {
                                   if (myTemp.ProjectID == pid)
                                   {
                                       contractTotalMoney += myTemp.Amount.GetValueOrDefault();
                                   }
                               }
                               if (contractTotalMoney > +_projectPayableAndHasReceiveable[1])
                               {
                                   TextBlock tbTotalWarning = (TextBlock)WarningDataform.FindNameInContent("tbTotalWarning");
                                   tbTotalWarning.Text = string.Format(PageStrings.ReceiveableInfoPage_OverPayableMoney, selected.Title);
                               }
                               else
                               {
                                   TextBlock tbTotalWarning = (TextBlock)WarningDataform.FindNameInContent("tbTotalWarning");
                                   tbTotalWarning.Text = null;
                               }
                           }
                           //如果是修改
                           if(RealCollectionID > 0)
                           {
                               foreach (Fina_HasReceived myTemp in tempDataGrid.ItemsSource)
                               {
                                   if (myTemp.HasReceivedID == hid)
                                   {
                                       contractTotalMoney += myTemp.Amount;
                                       if (_projectPayableAndHasReceiveable[0] == 0)
                                       {
                                           TextBlock tbTotalWarning = (TextBlock)WarningDataform.FindNameInContent("tbTotalWarning");
                                           tbTotalWarning.Text = string.Format(PageStrings.PayableInfoPage_NoPayableInfo, selected.Title);
                                       }
                                       else
                                       {
                                           if (_projectPayableAndHasReceiveable[1] < contractTotalMoney)
                                           {
                                               TextBlock tbTotalWarning = (TextBlock)WarningDataform.FindNameInContent("tbTotalWarning");
                                               tbTotalWarning.Text = string.Format(PageStrings.ReceiveableInfoPage_OverPayableMoney, selected.Title);
                                           }
                                           else
                                           {
                                               TextBlock tbTotalWarning = (TextBlock)WarningDataform.FindNameInContent("tbTotalWarning");
                                               tbTotalWarning.Text = null;
                                           }
                                       }
                                   }
                               }
                           }
                       }
                   }, null);
               }
           }

       }

        public bool DeleteData()
        {
            bool isDeleted = false;
            if ((ListDataGrid.SelectedItem as Fina_HasReceived) != null)
            {
                if ((ListDataGrid.SelectedItem as Fina_HasReceived).HasReceivedID != 0)
                {
                    Fina_HasReceived select = ListDataGrid.SelectedItem as Fina_HasReceived;
                    _financeDomainService.Fina_HasReceiveds.Remove(ListDataGrid.SelectedItem as Fina_HasReceived);
                    _financeDomainService.SubmitChanges(c =>
                    {
                        if (c.IsComplete)
                        {
                            isDeleted = true;
                            RealCollectionView.Remove(select);
                            MessageBox.Show(PageStrings.RealCollectionInfoPage_DeleteSuccess);
                            RefreshData();
                        }
                    }, null);
                }
            }
            return isDeleted;

        }

        public void RefreshData()
        {
            SetGridControlData();
        }

        public void Release()
        {
            throw new NotImplementedException();
        }

        public void Cancel()
        {          
            this.ListDataGrid.CancelEdit();
            this.RealCollectionInfoDataForm.CancelEdit();
            SetComboBoxStatus(false);
            RealCollectionToolbar.CancelButton.IsEnabled = false;
            this.RealCollectionToolbar.SaveButton.IsEnabled = false;
            this.RealCollectionToolbar.ModifyButton.IsEnabled = true;
            this.RealCollectionToolbar.DeleteButton.IsEnabled = true;
            this.RealCollectionToolbar.CreateButton.IsEnabled = true;
            this.WarningDataform.Visibility = Visibility.Collapsed;
            SetGridControlData();
        }

        

        private void ListDataGrid_Loaded(object sender, RoutedEventArgs e)
        {
            if (_realCollectionID > 0)
            {
                SetGridControlData();
            }
            else 
            {
                _realCollectionList.Clear();
                _hasReivedList.Clear();
                this.RealCollectionInfoDataForm.CurrentItem = new Fina_RealCollection();
                this.RealCollectionInfoDataForm.IsReadOnly = false;
                this.ListDataGrid.IsReadOnly = false;
                Fina_HasReceived has = new Fina_HasReceived();
                has.CreateTime = DateTime.Now;
                has.CreateUserID = WebContext.Current.User.UserID;
                has.BalanceAmount = 0;
                _hasReivedList.Add(has);
                tempHasReceived.Add(has);                
                this.ListDataGrid.ItemsSource = _hasReivedList;
                this.ListDataGrid.BeginEdit();
                this.RealCollectionInfoDataForm.BeginEdit();
            }
        }

        private void SetInitComboBoxs() 
        {
            Binding tempBinding;
            //收款方式
            ComboBox PayableTypeComboBox = (ComboBox)this.RealCollectionInfoDataForm.FindNameInContent("RealCollectionWayComboBox");
            PayableTypeComboBox.ItemsSource = DictionaryModel.Instance.PaymentType;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("RealCollectionWay");
            tempBinding.Mode = BindingMode.TwoWay;
            PayableTypeComboBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
        }

        private void ListDataGrid_LoadingRow(object sender, DataGridRowEventArgs e)
        {
            Binding tempBinding;

            //项目编号
            ComboBox cbo = this.ListDataGrid.Columns[3].GetCellContent(e.Row).FindName("ProjectComboBox") as ComboBox;
            temps.Add(cbo);

            ListDataGrid.Columns[1].GetCellContent(e.Row).HorizontalAlignment = HorizontalAlignment.Right;

            //获得金额列信息
            TextBox txtAmt = this.ListDataGrid.Columns[1].GetCellContent(e.Row).FindName("Amount") as TextBox;
            txtAmmout.Add(txtAmt);
            //获得标题列信息
            TextBox titleTxt = this.ListDataGrid.Columns[0].GetCellContent(e.Row).FindName("HasRevicedAmount") as TextBox;
            txtTitle.Add(titleTxt);
            //获得描述信息
            TextBox desTxt = this.ListDataGrid.Columns[4].GetCellContent(e.Row).FindName("Description") as TextBox;
            txtDescription.Add(desTxt);
            //获得合同信息
            ComboBox contractComBoBox = this.ListDataGrid.Columns[2].GetCellContent(e.Row).FindName("ContractComboBox") as ComboBox;
            comContract.Add(contractComboBox);

            if (_realCollectionID < 0)
            {
                contractComboBox.IsEnabled = true;
                cbo.IsEnabled = true;
                txtAmt.IsEnabled = true;
                titleTxt.IsEnabled = true;
                desTxt.IsEnabled = true;
            }
        }



        //Toolbar 点击事件
        void RealCollectionToolbar_ToolbarAction(object sender, Lib.Helper.ToolbarEventArgs e)
        {
                if (e.ToolbarAction == Constants.ToolbarAction.Create)
                {
                    CreateData();
                    this.RealCollectionToolbar.ModifyButton.IsEnabled = false;
                    this.RealCollectionToolbar.DeleteButton.IsEnabled = false;
                    this.RealCollectionToolbar.SaveButton.IsEnabled = true;
                    this.RealCollectionToolbar.CancelButton.IsEnabled = true;
                }
                else if (e.ToolbarAction == Constants.ToolbarAction.Save)
                {
                    SaveData();
                    this.RealCollectionToolbar.ModifyButton.IsEnabled = true;
                    this.RealCollectionToolbar.CreateButton.IsEnabled = true;
                    this.RealCollectionToolbar.CancelButton.IsEnabled = true ;
                }
                else if (e.ToolbarAction == Constants.ToolbarAction.Modify)
                {
                    ModifyData();
                    this.RealCollectionToolbar.CreateButton.IsEnabled = false;
                    this.RealCollectionToolbar.DeleteButton.IsEnabled = false;
                    this.RealCollectionToolbar.SaveButton.IsEnabled = true;
                    this.RealCollectionToolbar.CancelButton.IsEnabled = true;
                }
                else if (e.ToolbarAction == Constants.ToolbarAction.Delete)
                {
                    DeleteData();
                }
                else if (e.ToolbarAction == Constants.ToolbarAction.Back)
                {
                    this.NavigationService.GoBack();
                }else if (e.ToolbarAction == Constants.ToolbarAction.Cancel)
                {
                    Cancel();
                    this.RealCollectionToolbar.SaveButton.IsEnabled = false;
                    this.RealCollectionToolbar.ModifyButton.IsEnabled = true;
                    this.RealCollectionToolbar.DeleteButton.IsEnabled = true;
                    this.RealCollectionToolbar.CreateButton.IsEnabled = true;
                    TextBlock tbWarning = (TextBlock)WarningDataform.FindNameInContent("tbWarning");
                    tbWarning.Text = null;
                }
          }

        //改变已付DataGrid表格Margin
        private void ParentDataform_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            this.ListDataGrid.Margin = new Thickness(0, 5, 0, 5 + e.NewSize.Height - _errorDataFormRHight);
        }

        private void RealCollectionInfoDataForm_ContentLoaded(object sender, DataFormContentLoadEventArgs e)
        {
            SetInitComboBoxs();
        }

        /// <summary>
        /// 设置文件管理控件
        /// </summary>
        private void SetFileBox()
        {
            myFileBox.ModuleID = this.ModuleID;
            myFileBox.AllowFileOpen = this._allowOpen;
        }

        private void ContractComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            Binding tempBinding;
            ComboBox ContractComboBox = (ComboBox)sender;
            ComboBox cboProjectComboBox = (ComboBox)ContractComboBox.Tag;
            if (ContractComboBox.SelectedValue != null)
            {
                //初始化项目Combox信息
                var load = this._financeDomainService.Load(this._financeDomainService.getProNumber_byContractIDQuery(Convert.ToInt32(ContractComboBox.SelectedValue)));
                load.Completed += (s, ev) =>
                {
                    _projectNameList = new ObservableCollection<viewProjectInfo>();
                    _projectNameList.Clear();
                    IEnumerator<viewProjectInfo> ie = load.Entities.GetEnumerator();
                    if (load.Entities.Count() > 0)
                    {
                        while (ie.MoveNext())
                        {
                            _projectNameList.Add(ie.Current);
                        }
                        cboProjectComboBox.ItemsSource = _projectNameList;
                        tempBinding = new Binding();
                        tempBinding.Path = new PropertyPath("ProjectID");
                        tempBinding.Mode = BindingMode.TwoWay;
                        cboProjectComboBox.SelectedValuePath = "ProjectID";
                        cboProjectComboBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
                    }
                    else
                    {
                        _projectNameList.Clear();
                        cboProjectComboBox.ItemsSource = _projectNameList;
                    }
                };
            }
        }

        private void ProjectComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            PayableValidates();
        }

        
     }

}
                

