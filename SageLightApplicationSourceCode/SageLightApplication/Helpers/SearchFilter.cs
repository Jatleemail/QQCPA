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
using SageLightApplication.Controls;
using SageLightApplication.Assets.Resources;
using SageLightApplication.Models;
using SageLightApplication.Web.Models;

namespace SageLightApplication.Helpers
{
    public class SearchFilter
    {
        public List<SearchConditions> AddSalesSearchConditions(string tempName,List<SearchConditions> _SCS, SearchConditions tempscs, SearchCondition tempsc)
        {
            tempscs = new SearchConditions();
            tempscs.Title = PageStrings.CustomerListPage_Sales;
            tempscs.Name = tempName;
            tempscs.CanSelectMultipleItems = true;
            _SCS.Add(tempscs);

            foreach (Sys_User tempCUser in CommonDataModel.Instance.SalesUser)
            {
                string tempStr = string.Empty;
                int tempint = 0;
                if (tempCUser != null)
                {
                    tempStr = tempCUser.Name;
                }
                else
                {
                    tempStr = OtherStrings.SearchWord_TempUser;
                }

                tempint = _SCS.Count - 1;
                int tempCindex = ConditionContains(_SCS[tempint].Conditions, tempStr, "");
                if (tempCindex == -1)
                {
                    int index = CommonDataModel.Instance.SalesUser.IndexOf(tempCUser);
                    tempsc = new SearchCondition();
                    tempsc.Value = tempCUser.UserID;
                    tempsc.ValueCaption = tempStr;
                    tempsc.Priority = index;
                   
                    _SCS[tempint].Conditions.Add(tempsc);
                }
                else
                {
                    _SCS[tempint].Conditions[tempCindex].Priority++;
                }
            }

            if (_SCS[_SCS.Count - 1].Conditions.Count <= 1)
            {
                _SCS.RemoveAt(_SCS.Count - 1);
            }
            return _SCS;
        }
        public List<SearchConditions> AddSourceSearchConditions(string tempName, List<SearchConditions> _SCS, SearchConditions tempscs, SearchCondition tempsc)
        {
            tempscs = new SearchConditions();
            tempscs.Title = PageStrings.SalesChannelListPage_Source;
            tempscs.Name = tempName;
            tempscs.CanSelectMultipleItems = true;
            _SCS.Add(tempscs);

            foreach (Sys_Dictionary sd in DictionaryModel.Instance.ChannelSource)
            {
                string tempStr = string.Empty;
                int tempint = 0;
                if (sd != null)
                {
                    tempStr = sd.Name;
                }
                else
                {
                    tempStr = OtherStrings.SearchWord_TempUser;
                }

                tempint = _SCS.Count - 1;
                int tempCindex = ConditionContains(_SCS[tempint].Conditions, tempStr, "");
                if (tempCindex == -1)
                {
                    int index = DictionaryModel.Instance.ChannelSource.IndexOf(sd);
                    tempsc = new SearchCondition();
                    tempsc.Value = sd.DictionaryID;
                    tempsc.ValueCaption = tempStr;
                    tempsc.Priority = index;

                    _SCS[tempint].Conditions.Add(tempsc);
                }
                else
                {
                    _SCS[tempint].Conditions[tempCindex].Priority++;
                }
            }

            if (_SCS[_SCS.Count - 1].Conditions.Count <= 1)
            {
                _SCS.RemoveAt(_SCS.Count - 1);
            }
            return _SCS;
        }
        public List<SearchConditions> AddOrganizationTypeSearchConditions(List<SearchConditions> _SCS, SearchConditions tempscs, SearchCondition tempsc)
        {
            tempscs = new SearchConditions();
            tempscs.Title = PageStrings.CustomerListPage_OrganizationType;
            tempscs.Name = "OrganizationType";
            tempscs.CanSelectMultipleItems = true;
            _SCS.Add(tempscs);
            foreach (Sys_Dictionary tempso in DictionaryModel.Instance.CustomerOrganizations)
            {
                string tempStr = string.Empty;
                int tempint = 0;

                if (tempso != null)
                {
                    tempStr = tempso.Name;
                }

                tempint = _SCS.Count - 1;
                //判断条件是否存在
                int tempCindex = ConditionContains(_SCS[tempint].Conditions, tempStr, "");
                if (tempCindex == -1)
                {
                    //添加条件
                    int index = DictionaryModel.Instance.CustomerOrganizations.IndexOf(tempso);
                    tempsc = new SearchCondition();
                    tempsc.Value = tempso.DictionaryID;
                    tempsc.ValueCaption = tempStr;
                    tempsc.Priority = index;
                    _SCS[tempint].Conditions.Add(tempsc);
                }
                else
                {
                    _SCS[tempint].Conditions[tempCindex].Priority++;
                }
            }
            if (_SCS[_SCS.Count - 1].Conditions.Count <= 1)
            {
                _SCS.RemoveAt(_SCS.Count - 1);
            }
            return _SCS;
        }
        public List<SearchConditions> AddChannelOrganizationTypeSearchConditions(List<SearchConditions> _SCS, SearchConditions tempscs, SearchCondition tempsc)
        {
            tempscs = new SearchConditions();
            tempscs.Title = PageStrings.CustomerListPage_OrganizationType;
            tempscs.Name = "OrganizationType";
            tempscs.CanSelectMultipleItems = true;
            _SCS.Add(tempscs);
            foreach (Sys_Dictionary tempso in DictionaryModel.Instance.ChannelOrganizationType)
            {
                string tempStr = string.Empty;
                int tempint = 0;

                if (tempso != null)
                {
                    tempStr = tempso.Name;
                }

                tempint = _SCS.Count - 1;
                //判断条件是否存在
                int tempCindex = ConditionContains(_SCS[tempint].Conditions, tempStr, "");
                if (tempCindex == -1)
                {
                    //添加条件
                    int index = DictionaryModel.Instance.CustomerOrganizations.IndexOf(tempso);
                    tempsc = new SearchCondition();
                    tempsc.Value = tempso.DictionaryID;
                    tempsc.ValueCaption = tempStr;
                    tempsc.Priority = index;
                    _SCS[tempint].Conditions.Add(tempsc);
                }
                else
                {
                    _SCS[tempint].Conditions[tempCindex].Priority++;
                }
            }
            if (_SCS[_SCS.Count - 1].Conditions.Count <= 1)
            {
                _SCS.RemoveAt(_SCS.Count - 1);
            }
            return _SCS;
        }
        public List<SearchConditions> AddTradeSearchConditions(List<SearchConditions> _SCS, SearchConditions tempscs, SearchCondition tempsc)
        {
            tempscs = new SearchConditions();
            tempscs.Title = PageStrings.CustomerListPage_Trade;
            tempscs.Name = "Trade";
            tempscs.CanSelectMultipleItems = true;
            _SCS.Add(tempscs);
            foreach (Sys_Dictionary tempso in DictionaryModel.Instance.CustomerIndustrys)
            {
                string tempStr = string.Empty;
                int tempint = 0;
                if (tempso != null)
                {
                    tempStr = tempso.Name;
                }
                tempint = _SCS.Count - 1;
                //判断条件是否存在
                int tempCindex = ConditionContains(_SCS[tempint].Conditions, tempStr, "");
                if (tempCindex == -1)
                {
                    //添加条件
                    int index = DictionaryModel.Instance.CustomerIndustrys.IndexOf(tempso);
                    tempsc = new SearchCondition();
                    tempsc.Value = tempso.DictionaryID;
                    tempsc.ValueCaption = tempStr;
                    tempsc.Priority = index;
                    _SCS[tempint].Conditions.Add(tempsc);
                }
                else
                {
                    _SCS[tempint].Conditions[tempCindex].Priority++;
                }
            }
            if (_SCS[_SCS.Count - 1].Conditions.Count <= 1)
            {
                _SCS.RemoveAt(_SCS.Count - 1);
            }
            return _SCS;
        }

        public List<SearchConditions> AddDateSearchConditions(string tempName, List<SearchConditions> _scs, SearchConditions tempscs, SearchCondition tempsc)
        {
            tempscs = new SearchConditions();
            if (tempName == "begindate")
            {
                tempscs.Title = PageStrings.ContractListPage_BeginTime;
            }
            else if (tempName == "enddate")
            {
                tempscs.Title = PageStrings.ContractListPage_EndTime;
            }

            tempscs.Name = tempName;
            tempscs.CanSelectMultipleItems = true;
            _scs.Add(tempscs);

            int tempint = 0;
            DateTime minDate = new DateTime();
            DateTime maxDate = new DateTime();
            DateTime? tempminDate = new DateTime?();
            DateTime? tempmaxDate = new DateTime?();
            List<DateTime> allDate = new List<DateTime>();
            tempminDate = DateTime.Parse(PageStrings.SearchFilter_BeginDate);
            tempmaxDate = DateTime.Parse(PageStrings.SearchFilter_EndDate);
            if (tempminDate != null && tempminDate != null)
            {
                minDate = (DateTime)tempminDate;
                maxDate = (DateTime)tempmaxDate;

                tempint = _scs.Count - 1;

                tempsc = new SearchCondition();
                tempsc.Value = minDate;
                tempsc.ValueCaption = minDate.ToShortDateString();
                tempsc.ToValue = maxDate;
                tempsc.ToValueCaption = maxDate.ToShortDateString();
                tempsc.AllowsModify = true;
                tempsc.Priority = 0;
                if (ConditionContains(_scs[tempint].Conditions, tempsc.ValueCaption, tempsc.ToValueCaption) == -1)
                {
                    _scs[tempint].Conditions.Add(tempsc);
                }
                //foreach (Cust_ContractBaseInfoWithOther tempco in tempCOs)
                //{
                //    if (tempco.CustContractBaseInfo.BeginDate != null)
                //    {
                //        string tempStr = ((DateTime)tempco.CustContractBaseInfo.BeginDate).Year.ToString();
                //        DateTime tempDate = new DateTime(((DateTime)tempco.CustContractBaseInfo.BeginDate).Year, 1, 1);

                //        tempStr = tempStr + PageStrings.FileSearchPage_WordYear;

                //        int tempCindex = ConditionContains(_scs[tempint].Conditions, tempStr, "");

                //        if (tempCindex == -1)
                //        {
                //            tempsc = new SearchCondition();
                //            tempsc.Value = tempDate;
                //            tempsc.ValueCaption = tempStr;
                //            tempsc.Priority = 0;
                //            _scs[tempint].Conditions.Add(tempsc);
                //        }
                //        else
                //        {
                //            _scs[tempint].Conditions[tempCindex].Priority++;
                //        }
                //    }
                //}
            }
            return _scs;
        }
        
        /// <summary>
        /// 判断分类是否在分类组里
        /// </summary>
        /// <param name="conditions"></param>
        /// <param name="name"></param>
        /// <returns></returns>
        public int ConditionsContains(List<SearchConditions> conditions, string name)
        {
            int result = -1;
            bool withName = false;
            foreach (SearchConditions tempscs in conditions)
            {
                result++;
                if (tempscs.Title.Equals(name, StringComparison.OrdinalIgnoreCase))
                {
                    withName = true;
                    break;
                }

            }
            if (withName == false)
            {
                result = -1;
            }
            return result;
        }

        /// <summary>
        ///判断条件是否在分类里
        /// </summary>
        /// <param name="conditions">条件集合</param>
        /// <param name="valueCaption">查找的条件值</param>
        /// <param name="toValueCaption">查找的条件第2值，若没有填""</param>
        /// <returns></returns>
        public int ConditionContains(List<SearchCondition> conditions, string valueCaption, string toValueCaption)
        {
            int result = -1;
            bool withName = false;
            foreach (SearchCondition tempscs in conditions)
            {
                result++;
                if (tempscs.ValueCaption.Equals(valueCaption, StringComparison.OrdinalIgnoreCase) &&
                    tempscs.ToValueCaption.Equals(toValueCaption, StringComparison.OrdinalIgnoreCase))
                {
                    withName = true;
                    break;
                }

            }
            if (withName == false)
            {
                result = -1;
            }
            return result;
        }

        //组合筛选条件
        public string FilterCombination(string colName, List<SearchCondition> list)
        {
            string values = "";
            foreach (SearchCondition temp in list)
            {
                int index = list.IndexOf(temp);
                if (index >= 0 && index < list.Count - 1)
                {
                    values += temp.Value.ToString() + ",";
                }
                else
                {
                    values += temp.Value.ToString();
                }
            }
            return colName + values;
        }
    }
}
