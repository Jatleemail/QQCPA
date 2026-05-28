using System;
using System.Linq;
using System.Windows.Data;
using System.Collections.ObjectModel;
using SageLightApplication.Models;
using SageLightApplication.Web.Models;

namespace SageLightApplication.Helpers
{
    public class ModelDataConverter:IValueConverter
    {
        /// <summary>
        /// 将编号转为名称
        /// </summary>
        /// <param name="value"></param>
        /// <param name="targetType"></param>
        /// <param name="parameter"></param>
        /// <param name="culture"></param>
        /// <returns></returns>
        public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            if (value != null)
            {
                if (!string.IsNullOrEmpty(parameter.ToString().Trim()))
                {
                    switch ((string)parameter)
                    {
                        //case "User"://系统用户（多选）
                        //    ObservableCollection<Sys_User> oc = new ObservableCollection<Sys_User>();
                        //    if (!string.IsNullOrEmpty(value.ToString()))
                        //    {
                        //        var query = from c in DictionaryModel.Instance.
                        //                    select new ListItemData { ID = c.BH, Name = c.MC };
                        //        string valueString = value.ToString() + ",";
                        //        foreach (object o in query.ToList())
                        //        {
                        //            if (valueString.IndexOf((o as ListItemData).ID.ToString() + ",") >= 0)
                        //            {
                        //                oc.Add(o as ListItemData);
                        //            }
                        //        }
                        //    }
                        //    return oc;
                        case "Institution"://机构                            
                            byte _institutionID = byte.Parse(value.ToString());
                            Sys_Institution _si = CommonDataModel.Instance.Institution.SingleOrDefault(c => c.InstitutionID == _institutionID);
                            if (_si != null) return _si.Name;
                            break;
                        default:
                            break;
                    }
                }
            }
            return null;
        }

        /// <summary>
        /// 将名称转为编号
        /// </summary>
        /// <param name="value"></param>
        /// <param name="targetType"></param>
        /// <param name="parameter"></param>
        /// <param name="culture"></param>
        /// <returns></returns>
        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            if (value != null)
            {
                if (!string.IsNullOrEmpty(parameter.ToString().Trim()))
                {
                    switch ((string)parameter)
                    {                        
                        //case "UserQualification"://执业资格（多选）
                        //    string returnValue = string.Empty;
                        //    foreach (ListItemData lid in value as ObservableCollection<ListItemData>)
                        //    {
                        //        returnValue += lid.ID.ToString() + ",";
                        //    }
                        //    return returnValue.TrimEnd(new char[] {','});
                        case "Institution"://机构
                            Sys_Institution _si = value as Sys_Institution;
                            if (_si != null) return _si.InstitutionID;
                            break;
                        default:
                            break;
                    }
                }
            }
            return null;
        }
    }
}
