using System;
using System.Windows.Data;
using SageLightApplication.Models;
using SageLightApplication.Web.Models;
using SageLightApplication.Lib.Helper;
using System.Linq;
using System.Collections.Generic;
using SageLightApplication.Web.Services;

namespace SageLightApplication.Views.FinanceManagement
{
    public class FinanceDataConverter : IValueConverter
    {
        CustomerDomainContext _cdc = new CustomerDomainContext();
        ProjectDomainContext _pdc = new ProjectDomainContext();
        public object Convert(object value, System.Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            object obj = null;
            if (value == null)
            {
                return obj;
            }
            switch (parameter.ToString())
            {
                case "CollectionID":                 
                    foreach (Sys_Institution inst in CommonDataModel.Instance.Institution)
                    {
                        if (inst.InstitutionID == ((byte)value))
                        {
                            obj = inst.Name;
                            break;
                        }
                    }
                    break;
                case "AllUserID":
                    foreach(Sys_User insts in CommonDataModel.Instance.AllUser)
                    {
                        if(insts.UserID==(int)value)
                        {
                            obj = insts.Name;
                            break;
                        }
                    }
                    break;
                case "PayMoneyType":
                    if (value != null)
                    {
                        short tempsh = (short)value;
                        Sys_Dictionary tempsd= DictionaryModel.Instance.PaymentType.FirstOrDefault(c => c.DictionaryID == tempsh);
                        if (tempsd!=null)
                        {
                            obj =tempsd.Name;
                        }
                        else
                        {
                            obj=string.Empty;
                        }
                    }
                    break;
                case "InstitutionID":
                    foreach(Sys_Institution insts in CommonDataModel.Instance.Institution)
                    {
                        if(insts.InstitutionID==(byte)value)
                        {
                            obj = insts.Name;
                            break;
                        }
                    }
                    break;
                case "HasPayableType":
                    foreach (Sys_Dictionary d in DictionaryModel.Instance.HasPayableType)
                    {
                        if (d.DictionaryID == (short)value)
                        {
                            obj = d.Name;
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
                case "ContractID":
                    filters = new List<string>();
                    filter = "ContractID:" + value;
                    filters.Add(filter);
                    _cdc.MainGetContractByUserID(0, true, 0, 0, false, filters, lo =>
                    {
                        if (lo.IsComplete)
                        {
                            spGetContract_BaseInfoByCondition_Result result = lo.Value.SingleOrDefault();
                            if (result != null)
                            {
                                obj = result.Name;
                            }
                        }
                    }, null);
                    break;
                case "RealPayableTitle":
                    foreach (Fina_RealPayable rel in CommonDataModel.Instance.RrealPayable)
                    {
                        if (rel.RealPayableID == ((int)value))
                        {
                            obj = rel.Title;
                            break;
                        }
                    }
                    break;
                case "InvoiceStatus":
                    foreach (Sys_Dictionary rel in DictionaryModel.Instance.InvoiceState)
                    {
                        if (rel.DictionaryID == ((Int16)value))
                        {
                            obj = rel.Name;
                            break;
                        }
                    }
                    break;
                case "BoolReversion":
                    if ((bool)value)
                    {
                        obj = false;
                    }
                    else
                    {
                        obj = true;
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
}
