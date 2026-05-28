using System;
using System.Collections.Generic;
using System.Net;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using SageLightApplication.Assets.Resources;
using SageLightApplication.Controls.Data;
using SageLightApplication.Web.Models;
using SageLightApplication.Web.Services;
using SageLightApplication.Windows;

namespace SageLightApplication.Helpers
{
    public class SGComboBoxBinding
    {
        private SGComboBox SgComboBox { get; set; }
        private WindowSourceType SGComboBoxType { get; set; }
        private bool IsShowFristItem { get; set; }
        private CustomerDomainContext _cdc = new CustomerDomainContext();
        private ProjectDomainContext _pdc = new ProjectDomainContext();
        public SGComboBoxBinding() { }
        public SGComboBoxBinding(SGComboBox sgComboBox,WindowSourceType type,bool isShowFristItem) 
        {
            this.SgComboBox = sgComboBox;
            this.SGComboBoxType = type;
            this.IsShowFristItem = isShowFristItem;
        }
        #region 绑定客户下拉列表
        public void SetCustomerComboBoxData()
        {
            BindComboxPager("Cust_Organization", "CustID", SgComboBox);
            SgComboBox.SGSearchClicked = new Controls.Data.SGSearchClicked(CustomerComboBox_ImgButtonClicked);
            BindCustomerComboBox();
        }
        void BindCustomerComboBox()
        {
            List<string> filter = new List<string>();
            if (!string.IsNullOrEmpty(SgComboBox.ComboBoxTextBox.Text.Trim()))
            {
                filter.Add("Name:" + SgComboBox.ComboBoxTextBox.Text.Trim());
            }
            int current = 0;
            if (SgComboBox.ComboBoxPager.PageIndex > 0)
            {
                current = SgComboBox.ComboBoxPager.PageIndex;
            }
            _cdc.spGetCust_OrganizationByCondition(0, true, SgComboBox.PageSize, current + 1, true, filter, lo =>
            {
                if (lo.IsComplete)
                {
                    SgComboBox.SGItemsSource.Clear();
                    if (IsShowFristItem)
                    {
                        spGetCust_OrganizationByCondition_Result first = new spGetCust_OrganizationByCondition_Result();
                        first.Name = PageStrings.ComboBoxFirstItem;
                        first.CustID = 0;
                        SgComboBox.SGItemsSource.Add(first);
                    }
                    foreach (spGetCust_OrganizationByCondition_Result r in lo.Value)
                    {
                        SgComboBox.SGItemsSource.Add(r);
                    }
                    if (IsShowFristItem)
                    {
                        SgComboBox.SelectedIndex = 0;
                    }
                }
            }, null);
        }
        void CustomerComboBox_ImgButtonClicked(object sender, MouseButtonEventArgs e)
        {
            BindCustomerComboBox();
        }
        void CustomerComboBox_PageIndexChanged(object sender, EventArgs e)
        {
            BindCustomerComboBox();
        }
        #endregion
        #region 绑定合同下拉列表
        public void SetContractComboBoxData()
        {
            BindComboxPager("Contract_BaseInfo", "ContractID", SgComboBox);
            SgComboBox.SGSearchClicked = new Controls.Data.SGSearchClicked(ContractComboBox_ImgButtonClicked);
            BindContractComboBox();
        }
        void BindContractComboBox()
        {
            List<string> filter = new List<string>();
            if (!string.IsNullOrEmpty(SgComboBox.ComboBoxTextBox.Text.Trim()))
            {
                filter.Add("Name:" + SgComboBox.ComboBoxTextBox.Text.Trim());
            }
            int current = 0;
            if (SgComboBox.ComboBoxPager.PageIndex > 0)
            {
                current = SgComboBox.ComboBoxPager.PageIndex;
            }
            _cdc.MainGetContractByUserID(0, true, SgComboBox.PageSize, current + 1, true, filter, lo =>
            {
                if (lo.IsComplete)
                {
                    SgComboBox.SGItemsSource.Clear();
                    if (IsShowFristItem)
                    {
                        spGetContract_BaseInfoByCondition_Result first = new spGetContract_BaseInfoByCondition_Result();
                        first.Name = PageStrings.ComboBoxFirstItem;
                        first.ContractID = 0;
                        SgComboBox.SGItemsSource.Add(first);
                    }
                    foreach (spGetContract_BaseInfoByCondition_Result r in lo.Value)
                    {
                        SgComboBox.SGItemsSource.Add(r);
                    } 
                    if (IsShowFristItem)
                    {
                        SgComboBox.SelectedIndex = 0;
                    }
                }
            }, null);
        }
        void ContractComboBox_ImgButtonClicked(object sender, MouseButtonEventArgs e)
        {
            BindContractComboBox();
        }
        void ContractComboBox_PageIndexChanged(object sender, EventArgs e)
        {
            BindContractComboBox();
        }
        #endregion

        #region 绑定项目下拉列表
        public void SetProjectComboBoxData()
        {
            BindComboxPager("Proj_BaseInfo", "ProjectID", SgComboBox);
            SgComboBox.SGSearchClicked = new Controls.Data.SGSearchClicked(ContractComboBox_ImgButtonClicked);
            BindProjectComboBox();
        }
        void BindProjectComboBox()
        {
            List<string> filter = new List<string>();
            if (!string.IsNullOrEmpty(SgComboBox.ComboBoxTextBox.Text.Trim()))
            {
                filter.Add("Name:" + SgComboBox.ComboBoxTextBox.Text.Trim());
            }
            int current = 0;
            if (SgComboBox.ComboBoxPager.PageIndex > 0)
            {
                current = SgComboBox.ComboBoxPager.PageIndex;
            }
            _pdc.GetProjectsByCondition(0, true, true, SgComboBox.PageSize, current + 1, filter, lo =>
            {
                if (lo.IsComplete)
                {
                    SgComboBox.SGItemsSource.Clear();
                    if (IsShowFristItem)
                    {
                        spGetProjectListByCondition_Result first = new spGetProjectListByCondition_Result();
                        first.Name = PageStrings.ComboBoxFirstItem;
                        first.ProjectID = 0;
                        SgComboBox.SGItemsSource.Add(first);
                    }
                    foreach (spGetProjectListByCondition_Result r in lo.Value)
                    {
                        SgComboBox.SGItemsSource.Add(r);
                    }
                    if (IsShowFristItem)
                    {
                        SgComboBox.SelectedIndex = 0;
                    }
                }
            }, null);
        }
        void ProjectComboBox_ImgButtonClicked(object sender, MouseButtonEventArgs e)
        {
            BindProjectComboBox();
        }
        void ProjectComboBox_PageIndexChanged(object sender, EventArgs e)
        {
            BindProjectComboBox();
        }
        #endregion

        #region 绑定渠道下拉列表
        public void SetChannelComboBoxData()
        {
            BindComboxPager("Cust_Channel", "ChannelID", SgComboBox);
            SgComboBox.SGSearchClicked = new Controls.Data.SGSearchClicked(ChannelComboBox_ImgButtonClicked);
            BindChannelComboBox();
        }
        void BindChannelComboBox()
        {
            List<string> filter = new List<string>();
            if (!string.IsNullOrEmpty(SgComboBox.ComboBoxTextBox.Text.Trim()))
            {
                filter.Add("Name:" + SgComboBox.ComboBoxTextBox.Text.Trim());
            }
            int current = 0;
            if (SgComboBox.ComboBoxPager.PageIndex > 0)
            {
                current = SgComboBox.ComboBoxPager.PageIndex;
            }
            _cdc.GetChannelByUserID(0, true, SgComboBox.PageSize, current + 1, true, filter, lo =>
            {
                if (lo.IsComplete)
                {
                    SgComboBox.SGItemsSource.Clear();
                    if (IsShowFristItem)
                    {
                        spGetCust_ChannelByCondition_Result first = new spGetCust_ChannelByCondition_Result();
                        first.Name = PageStrings.ComboBoxFirstItem;
                        first.ChannelID = 0;
                        SgComboBox.SGItemsSource.Add(first);
                    }
                    foreach (spGetCust_ChannelByCondition_Result r in lo.Value)
                    {
                        SgComboBox.SGItemsSource.Add(r);
                    }
                    if (IsShowFristItem)
                    {
                        SgComboBox.SelectedIndex = 0;
                    }
                }
            }, null);
        }
        void ChannelComboBox_ImgButtonClicked(object sender, MouseButtonEventArgs e)
        {
            BindChannelComboBox();
        }
        void ChannelComboBox_PageIndexChanged(object sender, EventArgs e)
        {
            BindChannelComboBox();
        }
        #endregion

        void BindComboxPager(string tableName, string keyName, SageLightApplication.Controls.Data.SGComboBox sgcmb)
        {
            List<string> filters = new List<string>();
            if (sgcmb != null && !string.IsNullOrEmpty(sgcmb.ComboBoxTextBox.Text.Trim()))
            {
                filters.Add("Name:" + sgcmb.ComboBoxTextBox.Text.Trim());
            }
            _cdc.GetPagerItemsCountByFilter(true, 0, filters, tableName, keyName, lo =>
            {
                if (lo.IsComplete)
                {
                    if (lo.Value > sgcmb.ComboBoxPager.PageSize)
                    {
                        List<int> _pageTotalList = new List<int>();
                        for (int i = 0; i < lo.Value; i++)
                        {
                            _pageTotalList.Add(i);
                        }
                        sgcmb.ComboBoxPager.Source = new PagedCollectionView(_pageTotalList);
                        switch (SGComboBoxType)
                        {
                            case WindowSourceType.channel:
                                sgcmb.SGPagerIndexChanged = new Controls.Data.SGPagerIndexChanged(ChannelComboBox_PageIndexChanged);
                                break;
                            case WindowSourceType.contract:
                                sgcmb.SGPagerIndexChanged = new Controls.Data.SGPagerIndexChanged(ContractComboBox_PageIndexChanged);
                                break;
                            case WindowSourceType.customer:
                                sgcmb.SGPagerIndexChanged = new Controls.Data.SGPagerIndexChanged(CustomerComboBox_PageIndexChanged);
                                break;
                            case WindowSourceType.project:
                                sgcmb.SGPagerIndexChanged = new Controls.Data.SGPagerIndexChanged(ProjectComboBox_PageIndexChanged);
                                break;
                        }
                        sgcmb.PagerCanvasVisibility = System.Windows.Visibility.Visible;
                    }
                    else
                    {
                        sgcmb.PagerCanvasVisibility = System.Windows.Visibility.Collapsed;
                    }
                }
            }, null);
        }
    }
}
