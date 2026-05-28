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
    public partial class HasReceivedWindow : ChildWindow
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
        private int _realCollectionID;
        public int RealCollectionID
        {
            get { return _realCollectionID; }
            set { _realCollectionID = value; }
        }
        private Fina_HasReceived returnReceived;
        /// <summary>
        /// 返回操作的实体
        /// </summary>
        public Fina_HasReceived ReturnReceived
        {
            get { return returnReceived; }
            set { returnReceived = value; }
        }
        public decimal? _hasCollectionAmmout = 0;
        //全局变量实付金额付款
        public decimal? _realCollectionAmmout = 0;
        private INinanceControl _currentTabControl;
        private FinanceDomainContext _financeContext=new FinanceDomainContext();
        private ProjectDomainContext _pdc = new ProjectDomainContext();
        private CustomerDomainContext _cdc = new CustomerDomainContext();
        private List<Fina_HasReceived> _hasReceivedList = new List<Fina_HasReceived>();

        public List<Fina_HasReceived> HasReceivedList
        {
            get { return _hasReceivedList; }
            set { _hasReceivedList = value; }
        }
        private int _contractID;
        public int ContractID
        {
            get { return _contractID; }
            set { _contractID = value; }
        }

        private string _relationID;
        public string RelationID
        {
            get { return _relationID; }
            set { _relationID = value; }
        }
        private AmountError _ammountError = new AmountError();
        #endregion 
        public HasReceivedWindow()
        {
            InitializeComponent();
        }
        public HasReceivedWindow(string moduleID, string name, string path, bool isOpen, Fina_HasReceived hasReceived, int realCollectionID, decimal RealCollectionAmmout, List<Fina_HasReceived> hasReceiveds,int contractID, string relationid)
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
                ReturnReceived = hasReceived;
                this.RealCollectionID = realCollectionID; 
                this._realCollectionAmmout = RealCollectionAmmout;
                if (hasReceiveds != null)
                {
                    this.HasReceivedList.AddRange(hasReceiveds);
                }
                this.ContractID = contractID;
                this.RelationID = relationid;
            }
        }
        private void ChildWindow_Loaded(object sender, RoutedEventArgs e)
        {
            this.WarningDataform.CurrentItem = _ammountError;
            _hasCollectionAmmout = ReturnReceived.Amount ?? 0;
            if (this.ContractID != 0)
            {
                ReturnReceived.ContractID = this.ContractID;
                Button contractBtn = (Button)this.HasReceivedDataForm.FindNameInContent("ModifyContractButton");
                if (contractBtn != null)
                    contractBtn.IsEnabled = false;
            }
            HasReceivedDataForm.CurrentItem = ReturnReceived;
            HasReceivedDataForm.BeginEdit();
        }

        private void HasReceivedDataForm_ContentLoaded(object sender, DataFormContentLoadEventArgs e)
        {
            Fina_HasReceived fh = HasReceivedDataForm.CurrentItem as Fina_HasReceived;
            TextBox contractText = (TextBox)this.HasReceivedDataForm.FindNameInContent("ContractTextBox");
            ComboBox projectComboBox = (ComboBox)this.HasReceivedDataForm.FindNameInContent("ProjectComboBox");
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
                BindProjectComboBox(fh.ContractID??0);
                projectComboBox.SelectedValue = fh.ProjectID;
            }
        }
        private void ModifyContractButton_Click(object sender, RoutedEventArgs e)
        {
            ContractSelectedItem();
        }
        private void ContractSelectedItem()
        {
            string[] idArray = new string[] { };
            if ((HasReceivedDataForm.CurrentItem as Fina_HasReceived).ContractID != null && (HasReceivedDataForm.CurrentItem as Fina_HasReceived).ContractID != 0)
            {
                idArray = (HasReceivedDataForm.CurrentItem as Fina_HasReceived).ContractID.ToString().Split(',');
            }
            ListBoxWithCheckBoxWindow ContractWindow = new ListBoxWithCheckBoxWindow(WindowSourceType.contract, idArray, true, false);
            ContractWindow.Unloaded += ContractWindow_Unloaded;
            ContractWindow.Show();
        }
        void ContractWindow_Unloaded(object sender, RoutedEventArgs e)
        {
            ListBoxWithCheckBoxWindow lbcb = sender as ListBoxWithCheckBoxWindow;
            List<object> list = lbcb.ReturnList;
            TextBox text = HasReceivedDataForm.FindNameInContent("ContractTextBox") as TextBox;
            if (text != null && list.Count > 0)
            {
                foreach (spGetContract_BaseInfoByCondition_Result result in list)
                {
                    //todo
                    text.Tag = result.ContractID;
                    text.Text = result.NameWithNumber??string.Empty;
                }
                BindProjectComboBox(int.Parse(text.Tag.ToString()));
            }
        }

        private void BindProjectComboBox(int ContractID)
        {
            Binding tempBinding;
            ComboBox ProjectCombox = (ComboBox)HasReceivedDataForm.FindNameInContent("ProjectComboBox");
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
            SavaHasReceived();
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            this.DialogResult = false;
        }
        //校验金额
        private void ReceiveableValidate()
        {
            Fina_HasReceived fh = HasReceivedDataForm.CurrentItem as Fina_HasReceived;
            decimal amount = fh.Amount ?? 0;
            decimal result = 0;
            foreach (Fina_HasReceived r in HasReceivedList)
            {
                if (r.HasReceivedID != fh.HasReceivedID)
                {
                    result = result + r.Amount ?? 0;
                }
            }
            if (_realCollectionAmmout >= amount + result)
            {
                TextBlock tbTotalWarning = (TextBlock)WarningDataform.FindNameInContent("tbTotalWarning");
                tbTotalWarning.Text = null;
            }
            else
            {
                TextBlock tbTotalWarning = (TextBlock)WarningDataform.FindNameInContent("tbTotalWarning");
                tbTotalWarning.Text = PageStrings.RealCollectionAmountWaring;
            }
        }

        private void SavaHasReceived()
        {
            if (HasReceivedDataForm.ValidateItem())
            {
                ReceivedValidateWithSave(true);
            }
        }

        //校验项目金额
        private void ReceivedValidateWithSave(bool isSaved)
        {
            decimal? contractTotalMoney = 0;
            //校验项目（已付款项金额+录入付款金额）是否等于（项目应付金额）
            Fina_HasReceived selected = HasReceivedDataForm.CurrentItem as Fina_HasReceived;
            if (selected != null)
            {
                if (selected.ContractID != 0 && selected.ProjectID != 0)
                {
                    _financeContext.Get_ContractTotalReceiveableMoney(selected.ProjectID ?? 0, RealCollectionID, c =>
                    {
                        //c[0]应付c[1]已付
                        if (c.IsComplete)
                        {
                            decimal[] _projectReceicedAndHasReceiced = c.Value;
                            //如果是修改
                            if (RealCollectionID != 0)
                            {
                                foreach (Fina_HasReceived myTemp in HasReceivedList)
                                {
                                    //获取除此之外的所有项目已收金额总和
                                    if (myTemp.ProjectID == selected.ProjectID && myTemp.HasReceivedID != selected.HasReceivedID)
                                    {
                                        contractTotalMoney += myTemp.Amount.GetValueOrDefault();
                                    }
                                }
                            }
                            //需校验的项目已收金额总和
                            contractTotalMoney += selected.Amount ?? 0;
                            if (_projectReceicedAndHasReceiced[0] == 0)
                            {
                                TextBlock tbTotalWarning = (TextBlock)WarningDataform.FindNameInContent("tbTotalWarning");
                                tbTotalWarning.Text = string.Format(PageStrings.ReceivedInfoPage_NoPayableInfo, selected.Title);
                            }
                            else if (_projectReceicedAndHasReceiced[1] <= 0)
                            {
                                TextBlock tbTotalWarning = (TextBlock)WarningDataform.FindNameInContent("tbTotalWarning");
                                tbTotalWarning.Text = "已收金额必须小于应收金额！";
                            }
                            else
                            {
                                //_projectReceicedAndHasReceiced[0] 应收 > 当前填写的金额和列表中其他金额之和
                                if (_projectReceicedAndHasReceiced[0] < contractTotalMoney)
                                {
                                    TextBlock tbTotalWarning = (TextBlock)WarningDataform.FindNameInContent("tbTotalWarning");
                                    tbTotalWarning.Text = string.Format(PageStrings.ReceiveableInfoPage_OverPayableMoney, selected.Title);
                                }
                                else
                                {
                                    TextBlock tbTotalWarning = (TextBlock)WarningDataform.FindNameInContent("tbTotalWarning");
                                    tbTotalWarning.Text = null;
                                    if (isSaved)
                                    {
                                        //通过验证保存
                                        if (WarningDataform.ValidateItem())
                                        {
                                            HasReceivedDataForm.CommitEdit();
                                            ReturnReceived = HasReceivedDataForm.CurrentItem as Fina_HasReceived;
                                            if (ReturnReceived.HasReceivedID == 0)
                                            {
                                                _financeContext.Fina_HasReceiveds.Add(ReturnReceived);
                                            }
                                            _financeContext.SubmitChanges();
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
            ReceiveableValidate();
        }

        private void ProjectComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if ((sender as ComboBox).SelectedItem == null || ((sender as ComboBox).SelectedItem as viewProjectInfo).ProjectID == null)
            {
                return;
            }

            int? projectid = ((sender as ComboBox).SelectedItem as viewProjectInfo).ProjectID;
            _financeContext.Get_ContractTotalReceiveableMoney(projectid ?? 0, RealCollectionID, c =>
            {
                //c[0]应付c[1]已付
                if (c.IsComplete)
                {
                    decimal[] HasReceiced = c.Value;
                    ProjectRe.Text = "项目应收：" + HasReceiced[0].ToString() + ", 已收：" + (HasReceiced[0] - HasReceiced[1]).ToString() + ", 还需接收：" + HasReceiced[1].ToString();
                }
            }, null);
        }
    }
}

