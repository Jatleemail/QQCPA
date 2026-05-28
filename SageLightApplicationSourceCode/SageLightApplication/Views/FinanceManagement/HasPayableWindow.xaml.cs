using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Net;
using System.ServiceModel.DomainServices.Client;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using SageLightApplication.Assets.Resources;
using SageLightApplication.Models;
using SageLightApplication.Web.Models;
using SageLightApplication.Web.Services;
using SageLightApplication.Windows;

namespace SageLightApplication.Views.FinanceManagement
{
    public partial class HasPayableWindow : ChildWindow
    {
        #region 属性
        public string ModuleID = string.Empty;
        private string _financeModulePath = string.Empty;
        public string FinanceModulePath
        {
            get { return _financeModulePath; }
            set { _financeModulePath = value; }
        }
        private bool _allowOpen = false;
        public bool AllowOpen
        {
            get { return _allowOpen; }
            set { _allowOpen = value; }
        }
        private int _realPayableID;

        public int RealPayableID
        {
            get { return _realPayableID; }
            set { _realPayableID = value; }
        }
        public decimal? _hasPayableAmomout = 0;
        //全局变量实付金额付款
        public decimal? _realPayableAmmout = 0;
        private INinanceControl _currentTabControl;
        public FinanceDomainContext _financeContext = new FinanceDomainContext();
        private ProjectDomainContext _pdc = new ProjectDomainContext();
        private CustomerDomainContext _cdc = new CustomerDomainContext();
        private List<Fina_HasPayable> _hasPayableList = new List<Fina_HasPayable>();
        /// <summary>
        /// 已收列表
        /// </summary>
        public List<Fina_HasPayable> HasPayableList
        {
            get { return _hasPayableList; }
            set { _hasPayableList = value; }
        }

        private Fina_HasPayable returnPayable;
        /// <summary>
        /// 返回操作的实体
        /// </summary>
        public Fina_HasPayable ReturnPayable
        {
            get { return returnPayable; }
            set { returnPayable = value; }
        }
        private AmountError _ammountError = new AmountError();
        #endregion 
        public HasPayableWindow()
        {
            InitializeComponent();
        }

        public HasPayableWindow(string moduleID, string name, string path, bool isOpen, Fina_HasPayable hasPayable, int realPayableID, decimal realPayableAmmout, List<Fina_HasPayable> hasPayableList)
        {
            InitializeComponent();
            if (!WebContext.Current.User.IsAuthenticated)
            {
                MessageBox.Show("您没有权限进行修改");
                this.Close();
            }
            else
            {
                //已验证用户身份
                this.ModuleID = moduleID;
                this.FinanceModulePath = path;
                if (!string.IsNullOrEmpty(name))
                {
                    this.Title = name;
                }
                _allowOpen = isOpen;
                ReturnPayable = hasPayable;
                this.RealPayableID = realPayableID;
                this._realPayableAmmout = realPayableAmmout;
                if (hasPayableList!=null)
                {
                    this.HasPayableList.AddRange(hasPayableList);
                }
            }
        }
        private void ChildWindow_Loaded(object sender, RoutedEventArgs e)
        {
            //为自定义校验WarningDataForm添加当前项
            this.WarningDataform.CurrentItem = _ammountError;
            _hasPayableAmomout = ReturnPayable.Amount??0;
            HasPayableDataForm.CurrentItem = ReturnPayable;
            HasPayableDataForm.BeginEdit();
        }

        private void HasPayableDataForm_ContentLoaded(object sender, DataFormContentLoadEventArgs e)
        {
            Fina_HasPayable fh = HasPayableDataForm.CurrentItem as Fina_HasPayable;
            TextBox contractText = (TextBox)this.HasPayableDataForm.FindNameInContent("ContractTextBox");
            ComboBox projectComboBox = (ComboBox)this.HasPayableDataForm.FindNameInContent("ProjectComboBox");
            if (fh != null)
            {
                _cdc.GetSplitIDToName("Contract_BaseInfo", fh.ContractID.ToString(), lo =>
                {
                    if (lo.IsComplete)
                    {
                        if (lo.Value != null)
                        {
                            if (contractText != null)
                            {
                                contractText.Text = lo.Value;
                            }
                        }
                    }
                }, null);
                BindProjectComboBox(fh.ContractID ?? 0);
                projectComboBox.SelectedValue = fh.ProjectID;
            }
            //初始化付款类型
            ComboBox cboHasPayType = this.HasPayableDataForm.FindNameInContent("HasPayableTypeCombox") as ComboBox;
            cboHasPayType.ItemsSource = DictionaryModel.Instance.HasPayableType;
            Binding tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("HasPayableType");
            tempBinding.Mode = BindingMode.TwoWay;
            cboHasPayType.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
        }
        private void ModifyContractButton_Click(object sender, RoutedEventArgs e)
        {
            ContractSelectedItem();
        }
        private void ContractSelectedItem()
        {
            string[] idArray = new string[] { };
            if ((HasPayableDataForm.CurrentItem as Fina_HasPayable).ContractID != null && (HasPayableDataForm.CurrentItem as Fina_HasPayable).ContractID != 0)
            {
                idArray = (HasPayableDataForm.CurrentItem as Fina_HasPayable).ContractID.ToString().Split(',');
            }
            ListBoxWithCheckBoxWindow ContractWindow = new ListBoxWithCheckBoxWindow(WindowSourceType.contract, idArray, true, false);
            ContractWindow.Unloaded += ContractWindow_Unloaded;
            ContractWindow.Show();
        }
        void ContractWindow_Unloaded(object sender, RoutedEventArgs e)
        {
            ListBoxWithCheckBoxWindow lbcb = sender as ListBoxWithCheckBoxWindow;
            List<object> list = lbcb.ReturnList;
            TextBox text = HasPayableDataForm.FindNameInContent("ContractTextBox") as TextBox;
            if (text != null && list.Count > 0)
            {
                foreach (spGetContract_BaseInfoByCondition_Result result in list)
                {
                    //todo
                    text.Tag = result.ContractID;
                    text.Text = result.NameWithNumber;
                }
                BindProjectComboBox(int.Parse(text.Tag.ToString()));
            }
        }

        private void BindProjectComboBox(int ContractID)
        {
            Binding tempBinding;
            ComboBox ProjectCombox = (ComboBox)HasPayableDataForm.FindNameInContent("ProjectComboBox");
            if (ContractID != 0)
            {
                //初始化项目Combox信息
                var load = this._financeContext.Load(this._financeContext.getProNumber_byContractIDQuery(ContractID));
                load.Completed += (s, ev) =>
                {
                    ObservableCollection<viewProjectInfo> _projBaseInfolist = new ObservableCollection<viewProjectInfo>();
                    _projBaseInfolist.Clear();
                    IEnumerator<viewProjectInfo> ie = load.Entities.GetEnumerator();
                    if (load.Entities.Count() > 0)
                    {
                        while (ie.MoveNext())
                        {
                            _projBaseInfolist.Add(ie.Current);
                        }
                        ProjectCombox.ItemsSource = _projBaseInfolist;
                        tempBinding = new Binding();
                        tempBinding.Path = new PropertyPath("ProjectID");
                        tempBinding.Mode = BindingMode.TwoWay;
                        ProjectCombox.SelectedValuePath = "ProjectID";
                        ProjectCombox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
                    }
                    else
                    {
                        _projBaseInfolist.Clear();
                        ProjectCombox.ItemsSource = _projBaseInfolist;
                    }
                };
            }
        }


        private void OKButton_Click(object sender, RoutedEventArgs e)
        {
            SavaHasPayable();
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            this.DialogResult = false;
        }
        //校验金额
        private void PayabbleAmountValidate()
        {
            Fina_HasPayable fh = HasPayableDataForm.CurrentItem as Fina_HasPayable; 
            decimal amount = fh.Amount ?? 0;
            decimal result = 0;
            foreach (Fina_HasPayable r in HasPayableList)
            {
                if (r.HasPayableID != fh.HasPayableID)
                {
                    result = result + r.Amount ?? 0;
                }
            }
            TextBlock tbTotalWarning = (TextBlock)WarningDataform.FindNameInContent("tbTotalWarning");

            if (_realPayableAmmout >= amount + result)
            {
                tbTotalWarning.Text = null;
            }
            else
            {
                tbTotalWarning.Text = PageStrings.RealCollectionAmountWaring;
            }
        }
        private void SavaHasPayable()
        {
            if (HasPayableDataForm.ValidateItem())
            {
                PayableValidate(true);
            }
        }


        //校验项目金额
        private void PayableValidate(bool isSaved)
        {
            decimal? contractTotalMoney = 0;
            //校验项目（已付款项金额+录入付款金额）是否等于（项目应付金额）
            Fina_HasPayable selected = HasPayableDataForm.CurrentItem as Fina_HasPayable;
            if (selected != null)
            {
                if (selected.ContractID != 0 && selected.ProjectID != 0)
                {
                    _financeContext.Get_ContractTotalPayableMoney(selected.ProjectID ?? 0, RealPayableID, c =>
                    {
                        //c[0]应付c[1]已付
                        if (c.IsComplete)
                        {
                            decimal[] _projectPayableAndHasPayable = c.Value;
                            //如果是修改
                            if (RealPayableID != 0)
                            {
                                foreach (Fina_HasPayable myTemp in HasPayableList)
                                {
                                    //获取除此之外的所有项目已付金额总和
                                    if (myTemp.ProjectID == selected.ProjectID && myTemp.HasPayableID != selected.HasPayableID)
                                    {
                                        contractTotalMoney += myTemp.Amount??0;
                                    }
                                }
                            }
                            //需校验的项目已付金额总和
                            contractTotalMoney += selected.Amount??0;//当前填写的金额
                            if (_projectPayableAndHasPayable[0] == 0)
                            {
                                TextBlock tbTotalWarning = (TextBlock)WarningDataform.FindNameInContent("tbWarning");
                                tbTotalWarning.Text = string.Format(PageStrings.PayableInfoPage_NoPayableInfo, selected.Title);
                            }
                            else
                            {
                                if (_projectPayableAndHasPayable[0] < contractTotalMoney)
                                {
                                    TextBlock tbTotalWarning = (TextBlock)WarningDataform.FindNameInContent("tbWarning");
                                    tbTotalWarning.Text = string.Format(PageStrings.PayableInfoPage_OverPayableMoney, selected.Title);
                                }
                                else
                                {
                                    TextBlock tbTotalWarning = (TextBlock)WarningDataform.FindNameInContent("tbWarning");
                                    tbTotalWarning.Text = null;
                                    if (isSaved)
                                    {
                                        //通过验证保存
                                        if (WarningDataform.ValidateItem())
                                        {
                                            HasPayableDataForm.CommitEdit();
                                            ReturnPayable = HasPayableDataForm.CurrentItem as Fina_HasPayable;
                                            //if (ReturnPayable.HasPayableID != 0)
                                            //{
                                            //    //提交新建的数据
                                            //    _financeContext.SubmitChanges(x =>
                                            //    {
                                            //        if (x.HasError)
                                            //        {
                                            //            ErrorWindow.CreateNew(x.Error);
                                            //        }
                                            //        else
                                            //        {
                                            //            if (x.IsComplete)
                                            //            {
                                            //                HasPayableDataForm.CancelEdit();
                                            //                MessageBox.Show("该已付信息已保存", OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                                            //            }
                                            //        }
                                            //    }, null);
                                            //}
                                            //else
                                            //{
                                            //    MessageBox.Show("该已付信息未进行保存，将于保存实付信息时进行保存", OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                                            //}
                                            this.DialogResult = false;
                                        }
                                    }
                                }
                            }
                        }
                    }, null);
                }
            }
        }

        private void Amount_LostFocus(object sender, RoutedEventArgs e)
        {
            PayabbleAmountValidate();
        }
    }
}
