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

namespace SageLightApplication.Views.PersonnelManagement
{
    public class PersonnelDataConverter : IValueConverter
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
                case "ReviewFlag":
                    if (value != null)
                    {
                        if ((bool)value)
                        {
                            obj = "同意";
                        }
                        else
                        {
                            obj = "不同意";
                        }
                    }
                    else
                    {
                        obj = "无";
                    }
                    break;
                case "SysDictionary":
                    obj = ConvertSysDictionary(DictionaryModel.Instance.AllSys_Dictionary, value);
                    break;
                case "AllRoles":
                    obj = ConvertSysDictionary(DictionaryModel.Instance.RoleCategory, value);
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
                case "DepartmentID":
                    foreach (Sys_Organization organization in CommonDataModel.Instance.Organization)
                    {
                        if (organization.OrganizationID.Equals((string)value))
                        {
                            obj = organization.Name;
                            break;
                        }
                    }
                    break;
                case "PositionID":
                    foreach (Sys_Position position in DictionaryModel.Instance.Position)
                    {
                        if (position.PositionID == ((short)value))
                        {
                            obj = position.Name;
                            break;
                        }
                    }
                    break;
                case "PositionIDs":
                    ids = (value as string).Split(',');
                    foreach (string str in ids)
                    {
                        int id = 0;
                        int.TryParse(str, out id);
                        foreach (Sys_Position temp in DictionaryModel.Instance.Position)
                        {
                            if (temp.PositionID == id)
                            {
                                obj = obj + temp.Name + "，";
                                break;
                            }
                        }
                    }
                    if (obj != null && ((string)obj).Length > 0)
                    {
                        obj = ((string)obj).Remove(((string)obj).Length - 1);
                    }
                    break;
                case "OrganizationIDs":
                    ids = (value as string).Split(',');
                    foreach (string str in ids)
                    {
                        foreach (Sys_Organization temp in CommonDataModel.Instance.Organization)
                        {
                            if (temp.OrganizationID.Equals(str))
                            {
                                obj = obj + temp.Name + "，";
                                break;
                            }
                        }
                    }
                    if (obj != null && ((string)obj).Length > 0)
                    {
                        obj = ((string)obj).Remove(((string)obj).Length - 1);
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
             }
            return obj;
        }

        private object ConvertSysDictionary(List<Sys_Dictionary> dictionary, object value)
        {
            object obj = null;
            string[] ids;
            ids = (value as string).Split(',');
            foreach (string str in ids)
            {
                int id = 0;
                int.TryParse(str, out id);
                foreach (Sys_Dictionary temp in dictionary)
                {
                    if (temp.DictionaryID == id)
                    {
                        obj = obj + temp.Name + "，";
                        break;
                    }
                }
            }
            if (obj != null && ((string)obj).Length > 0)
            {
                obj = ((string)obj).Remove(((string)obj).Length - 1);
            }
            return obj;
        }

        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }

}
