using System;
using System.Windows.Data;
using SageLightApplication.Models;
using SageLightApplication.Web.Models;
using SageLightApplication.Lib.Helper;
using System.Linq;
using System.Collections.Generic;
using SageLightApplication.Web.Services;

namespace SageLightApplication.Views.ProjectManagement
{
    public class ProjectDataConverter : IValueConverter
    {
        CustomerDomainContext _cdc = new CustomerDomainContext();
        public object Convert(object value, System.Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            object obj = null;
            if (value == null)
            {
                return obj;
            }
            switch(parameter.ToString())
            {
                case "SmallFontSize":
                    if (value != null)
                    {
                        obj = (double)value - 2;
                    }
                    break;   
                case "ServiceCampanyID":
                    List<string> filters = new List<string>();
                    string filter = "CustID:" + value;
                    filters.Add(filter);
                    _cdc.spGetCust_OrganizationByCondition(0, true, 0, 0, false, filters, lo =>
                    {
                        if (lo.IsComplete)
                        {
                            spGetCust_OrganizationByCondition_Result result = lo.Value.SingleOrDefault();
                            if (result != null)
                            {
                                obj = result.Name;
                            }
                        }
                    }, null);
                    break;                
                case "ReportType":
                 foreach (Sys_ProjectDictionary sys in DictionaryModel.Instance.ReportType)
                 {
                     if (sys.ProjectDictionaryID == ((short)value))
                     {
                         obj = sys.Name;
                         break;
                     }
                 }  
                 break;                
                case "TakenType":
                    foreach (Sys_ProjectDictionary sys in DictionaryModel.Instance.ReportTakenType)
                    {
                        if (sys.ProjectDictionaryID == ((short)value))
                        {
                            obj = sys.Name;
                            break;
                        }
                    }  
                    break;
                case "ProjectStatus":
                    foreach (Sys_ProjectDictionary sys in DictionaryModel.Instance.ProjectStatus)
                    {
                        if (sys.ProjectDictionaryID == ((short)value))
                        {
                            obj = sys.Name;
                            break;
                        }
                    }
                    break;
                case "ChannelID":
                    filters = new List<string>();
                    filter = "ChannelID:" + value;
                    filters.Add(filter);
                    _cdc.GetChannelByUserID(0,true,0,0,false,filters, lo => {
                        if (lo.IsComplete)
                        {
                            spGetCust_ChannelByCondition_Result result = lo.Value.SingleOrDefault();
                            if (result != null)
                            {
                                obj = result.Name;
                            }
                        }
                    }, null);
                    break;
                case "SalesUserID":
                    foreach (Sys_User user in CommonDataModel.Instance.SalesUser)
                    {
                        if (user.UserID == ((int)value))
                        {
                            obj = user.Name;
                            break;
                        }
                    }
                    break;
                case "PMUserID":
                    foreach (Sys_User user in CommonDataModel.Instance.PmUser)
                    {
                        if (user.UserID == ((int)value))
                        {
                            obj = user.Name;
                            break;
                        }
                    }
                    break;
                case "AssistantUserIDs":
                    string[] ids = (value as string).Split(',');
                    foreach (string str in ids)
                    {
                        foreach (Sys_User user in CommonDataModel.Instance.AllUser)
                        {
                            int id = 0;
                            int.TryParse(str, out id);
                            if (user.UserID == id)
                            {
                                obj = obj + user.Name + "，";
                                break;
                            }
                        }
                    }
                    if (obj != null && ((string)obj).Length > 0)
                    {
                        obj = ((string)obj).Remove(((string)obj).Length - 1);
                    }
                    break;
                case "ServiceTypeID":
                    foreach (Sys_FileDictionary type in DictionaryModel.Instance.ServiceSystemLevel2)
                    {
                        if (type.FileDictionaryID == ((int)value))
                        {
                            obj = type.Name;
                            break;
                        }
                    }
                    break;
                case "AllUserID":
                    foreach (Sys_User user in CommonDataModel.Instance.AllUser)
                    {
                        if (user.UserID == ((int)value))
                        {
                            obj = user.Name;
                            break;
                        }
                    }
                    break;
                case "StatusIsEnable":
                    if ((short)value != DataConfigModel.Instance.ProjectStatus["NotStart"].DatabaseValue)
                    {
                        obj = false;
                    }
                    else
                    {
                        obj = true;
                    }                   
                    break;
                case "BBSFormID":
                    if (value != null)
                    {
                        obj = string.Format(AppConfigModel.Instance.BbsForumURL, value);
                    }
                    break;
                case "WorkMethod":
                    obj = DictionaryModel.Instance.WorkingMode.Where(c => c.ProjectDictionaryID == (Int16)value);
                    break;
                case "ReferenceID":
                    foreach(Sys_ReferenceNumber reference in CommonDataModel.Instance.Region)
                    {
                        if (reference.ReferenceID == ((Int16)value))
                        {
                            obj = reference.Name;
                            break;
                        }
                    }
                    break;
                case "InstitutionID":
                    foreach (Sys_Institution insts in CommonDataModel.Instance.Institution)
                    {
                        if (insts.InstitutionID == (byte)value)
                        {
                            obj = insts.Name;
                            break;
                        }
                    }
                    break;
                case "SunServiceTypeID":
                    foreach (Sys_FileDictionary insts in DictionaryModel.Instance.ServiceSystemLevel3)
                    {
                        if (insts.FileDictionaryID == (int)value)
                        {
                            obj = insts.Name;
                            break;
                        }
                    }
                    break;
             }
            return obj;
        }


        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            return null;
        }
    }

    public class ProjectStatusConvert : IValueConverter
    {
        public object Convert(object value, System.Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            object obj = null;
            if (value == null)
            {
                return null;
            }
            foreach (Sys_ProjectDictionary sys in DictionaryModel.Instance.ProjectStatus)
            {
                if (sys.ProjectDictionaryID == ((short)value))
                {
                    obj = sys.Name;
                    break;
                }
            }
            return obj;
        }

        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
}
