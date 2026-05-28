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
using System.Windows.Data;
using SageLightApplication.Models;
using System.Collections.Generic;
using System.ServiceModel.DomainServices.Client;
using SageLightApplication.Web.Services;
using SageLightApplication.Web.Models;

namespace SageLightApplication.Views.SystemManagement
{
    public class SystemDataConverter : IValueConverter
    {
        public object Convert(object value, System.Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            object obj = null;
            string[] ids;
            if (value == null)
            {
                return obj;
            }
            switch(parameter.ToString())
            {
                case "FlowNodes":
                    ids = (value as string).Split(',');
                    foreach (string str in ids)
                    {
                        int id = 0;
                        int.TryParse(str, out id);
                        foreach (Flow_Node role in WorkFlowNodePage.FlowNodes)
                        {

                            if (role.NodeID == id)
                            {
                                obj = obj + role.NodeName + "，";
                                break;
                            }
                        }
                    }
                    if (obj != null && ((string)obj).Length > 0)
                    {
                        obj = ((string)obj).Remove(((string)obj).Length - 1);
                    }
                    break;
                case "AllRoles":
                    ids = (value as string).Split(',');
                    foreach (string str in ids)
                    {
                        int id = 0;
                        int.TryParse(str, out id);
                        foreach (Sys_Role role in CommonDataModel.Instance.SysRole)
                        {

                            if (role.RoleID== id)
                            {
                                obj = obj + role.Name + "，";
                                break;
                            }
                        }
                    }
                    if (obj != null && ((string)obj).Length > 0)
                    {
                        obj = ((string)obj).Remove(((string)obj).Length - 1);
                    }
                    break;
                case "AllUserIDs":
                    ids = (value as string).Split(',');
                    foreach (string str in ids)
                    {
                        int id = 0;
                        int.TryParse(str, out id);
                        foreach (Sys_User user in CommonDataModel.Instance.AllUser)
                        {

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
                case "TitleLength":
                    if (value.ToString().Length > 30)
                    {
                        obj = value.ToString().Substring(0, 30)+"....";
                    }
                    else 
                    {
                        obj = value.ToString();
                    }
                    break;
                case "StatusDictury":
                    foreach(Sys_Dictionary status in DictionaryModel.Instance.UserStatus)
                    {
                        if(status.DictionaryID ==(short)value)
                        {
                            obj = status.Name;
                            break;
                        }
                    }
                    break;
                case "StatusIcon":
                    int Status = (int)value;
                    switch (Status)
                    {
                        case 0:
                            obj = "/Assets/Resources/Icons/StatusIcon/vv-xpincon_47.png";
                            break;
                        case 1:
                            obj = "/Assets/Resources/Icons/StatusIcon/vv-xpincon_01.png";
                            break;
                    }
                    break;
             }
            return obj;
        }


        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }

    public class SystemStatusConvert : IValueConverter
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
