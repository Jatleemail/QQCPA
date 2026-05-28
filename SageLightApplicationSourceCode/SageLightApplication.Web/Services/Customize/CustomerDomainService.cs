using System.Collections.Generic;
using System.Linq;
using SageLightApplication.Web.Models;
using System.ServiceModel.DomainServices.Server;
using System;
using OfficeOpenXml;
using System.Web;
using System.IO;
using System.Configuration;
using System.Data.Objects;

namespace SageLightApplication.Web.Services
{
    public partial class CustomerDomainService
    {

        /// <summary>
        /// 根据多个条件判断是否可执行操作
        /// </summary>
        /// <param name="Type">Contract</param>
        /// <param name="Name"></param>
        /// <param name="ExceptionID"></param>
        /// <returns></returns>
        [Invoke]
        public int HasSameConditionsItem(string Type, string[] Conditions, string ExceptionID)
        {
            int result = 0;
            int tempint;
            int tempIntExceptionID;
            string temp1;
            //string temp2;
            switch (Type.ToLower())
            {
                case "contract":
                    tempint = -1;
                    temp1 = Conditions[0];
                    int.TryParse(temp1, out tempint);
                    if (this.ObjectContext.Contract_Receiveable.Any(c => c.ContractID.Equals(tempint)))
                    {
                        result = 1;
                    }
                    break;
                case "contractdetailinfo":
                    tempint = -1;
                    temp1 = Conditions[0];
                    int.TryParse(temp1, out tempint);
                    //if (this.ObjectContext.Cust_ContractDetailInfo.Any(c => c.ContractID.Equals(tempint)))
                    //{
                    //    result = 1;
                    //}
                    break;
            }
            return result;
        }

        /// <summary>
        /// 取得渠道列表
        /// </summary>
        [Invoke]
        public List<Cust_Channel> GetChannelByUserIDTopx(int topNo)
        {
            return MainGetChannelByUserID(topNo);
        }

        [Invoke]
        public List<spGetCust_ChannelByCondition_Result> GetChannelByUserID(int userID, bool isSupperUser, int PageSize, int PageCurrent, bool isPager, List<string> filter)
        {
            string filterStr = c_Filter.GetFilterStr(filter);
            var result = this.ObjectContext.spGetCust_ChannelByCondition(PageSize, PageCurrent, isPager, userID, isSupperUser, filterStr).ToList();
            return result;
        }
        public List<Cust_Channel> MainGetChannelByUserID(int topNo)
        {
            var result = this.ObjectContext.Cust_Channel.ToList();

            result = result.OrderByDescending(c => c.CreateTime).ToList();
            if (topNo != 0)
            {
                List<Cust_Channel> tempResult = new List<Cust_Channel>();
                int inListItems = 0;
                foreach (Cust_Channel temp in result)
                {
                    inListItems++;
                    if (inListItems > topNo)
                    {
                        break;
                    }
                    tempResult.Add(temp);
                }
                result = tempResult;
            }

            return result;
        }

        /// <summary>
        /// 根据用户ID取得合同列表
        /// </summary>
        [Invoke]
        public List<spGetContract_BaseInfoByCondition_Result> MainGetContractByUserID(int userID,bool isSupperUser,int PageSize,int PageCurrent,bool isPager,List<string> filters)
        {
            string filterStr = c_Filter.GetFilterStr(filters);
            var result = this.ObjectContext.spGetContract_BaseInfoByCondition(PageSize, PageCurrent, isPager, userID, isSupperUser, filterStr).ToList();
            return result;
        }

        /// <summary>
        /// 根据channelIDs获取合同信息
        /// </summary>
        /// <param name="ChannelIDs"></param>
        /// <returns></returns>
        [Invoke]
        public List<Cust_Channel> GetChannelByChannelID(List<int> ChannelIDs)
        {
            List<Cust_Channel> result = new List<Cust_Channel>();
            foreach (int ChannelID in ChannelIDs)
            {

                var tempResult = this.ObjectContext.Cust_Channel.Where(c => c.ChannelID == ChannelID);
                result.AddRange(tempResult.ToList());

            }
            return result;
        }

        /// <summary>
        /// 根据contractIDs获取合同信息
        /// </summary>
        /// <param name="ContractIDs"></param>
        /// <returns></returns>
        public List<Contract_BaseInfo> GetContractBaseInfoByContractID(List<int> ContractIDs)
        {
            List<Contract_BaseInfo> result = new List<Contract_BaseInfo>();
            foreach (int ContractID in ContractIDs)
            {

                var tempResult = this.ObjectContext.Contract_BaseInfo.Where(c => c.ContractID == ContractID);
                result.AddRange(tempResult.ToList());

            }
            return result;
        }

        /// <summary>
        /// 根据contractIDs获取合同详细信息
        /// </summary>
        /// <param name="ContractIDs"></param>
        /// <returns></returns>
        public List<Contract_Receiveable> GetContractDetailInfoByContractID(List<int> ContractIDs)
        {
            List<Contract_Receiveable> result = new List<Contract_Receiveable>();
            foreach (int ContractID in ContractIDs)
            {

                var tempResult = this.ObjectContext.Contract_Receiveable.Where(c => c.ContractID == ContractID);
                result.AddRange(tempResult.ToList());

            }
            return result;
        }

        /// <summary>
        /// 根据CUSTID获取客户信息
        /// </summary>
        /// <param name="CustIDs"></param>
        /// <returns></returns>
        public List<Cust_Organization> GetCustomerByCustID(List<int> CustIDs)
        {
            List<Cust_Organization> result = new List<Cust_Organization>();
            foreach (int custID in CustIDs)
            {

                var tempResult = this.ObjectContext.Cust_Organization.Where(c => c.CustID == custID);
                result.AddRange(tempResult.ToList());

            }
            return result;
        }

        /// <summary>
        /// 根据CUSTID获取联系人信息
        /// </summary>
        /// <param name="CustIDs"></param>
        /// <returns></returns>
        [Invoke]
        public List<Cust_ConnectionPerson> GetConnectionPersonByCustID(List<int> CustIDs)
        {
            List<Cust_ConnectionPerson> result = new List<Cust_ConnectionPerson>();
            foreach (int custID in CustIDs)
            {

                var tempResult = this.ObjectContext.Cust_ConnectionPerson.Where(c => c.CustID == custID);
                result.AddRange(tempResult.ToList());

            }
            return result;
        }

        /// <summary>
        /// 判断是否存在关联项
        /// </summary>
        /// <param name="Type">Cust_Channel</param>
        /// <param name="ExceptionID"></param>
        /// <returns></returns>
        [Invoke]
        public bool HasSameNameItem(string Type, int ExceptionID)
        {
            bool result = false;
            switch (Type.ToLower())
            {
                case "cust_channel":
                    result = this.ObjectContext.Cust_Organization.Any(c => c.Channel == ExceptionID);
                    break;
            }
            return result;
        }

        /// <summary>
        /// 获取分页
        /// </summary>
        /// <param name="PageSize"></param>
        /// <returns></returns>
        [Invoke]
        public int GetCust_OrganizationByPageSize(int PageSize)
        {
            return Int32.Parse(Math.Ceiling(Convert.ToDouble(this.ObjectContext.Cust_Organization.Where(s => s.CustID > 1).Count()) / Convert.ToDouble(PageSize)).ToString());
        }

        /// <summary>
        /// 获得每一个分页的数据
        /// </summary>
        /// <param name="PageSize">分页数据量</param>
        /// <param name="CurrentPage">当前页面</param>
        /// <returns></returns>
        [Invoke]
        public List<Cust_Organization> GetCust_OrganizationByPageIndex(int PageSize, int CurrentPage)
        {
            if (CurrentPage <= 1)
                return this.ObjectContext.Cust_Organization.Where(s => s.CustID > 1).OrderByDescending(e => e.CreateTime).Take(PageSize).ToList();
            else
                return this.ObjectContext.Cust_Organization.Where(s => s.CustID > 1).OrderByDescending(e => e.CreateTime).Skip(PageSize * (CurrentPage - 1)).Take(PageSize).ToList();
        }
        /// <summary>
        /// 导出客户EXCEL
        /// </summary>
        /// <param name="userID">登陆的用户</param>
        /// <param name="isSupperUser">是否是超级用户</param>
        /// <param name="topNo">查询前多少条数据，0代表查询所有，如果isPager为false时，按照topNumber的数量查询</param>
        /// <param name="isPager">是否分页</param>
        /// <param name="filter">条件</param>
        /// <returns></returns>
        [Invoke]
        public string ExportCustExcelFile(int userID, bool isSupperUser, int topNo,bool isPager,List<string> filter)
        {
            string filterStr = c_Filter.GetFilterStr(filter);
            string pathString = string.Empty;
            string exportName = Guid.NewGuid().ToString();
            OfficeOpenXml.ExcelPackage ep = new OfficeOpenXml.ExcelPackage();
            OfficeOpenXml.ExcelWorkbook work = ep.Workbook;
            OfficeOpenXml.ExcelWorksheet ws = work.Worksheets.Add(exportName);
            List<spGetCust_OrganizationByCondition_Result> custList = this.ObjectContext.spGetCust_OrganizationByCondition(topNo, 0, isPager, userID, isSupperUser, filterStr).ToList();
            int irow = 1;
            foreach (spGetCust_OrganizationByCondition_Result cust in custList)
            {
                ws.Cells[irow, 1].Value = cust.Name;
                ws.Cells[irow, 2].Value = cust.CustomerTypeName;
                ws.Cells[irow, 3].Value = cust.CustomerCategoryName;
                ws.Cells[irow, 4].Value = cust.ChannelName;
                ws.Cells[irow, 5].Value = cust.SalesName;
                ws.Cells[irow, 6].Value = cust.TradeName;
                ws.Cells[irow, 7].Value = cust.StatusName;
                ws.Cells[irow, 8].Value = cust.CreateTime;
                irow++;
            }
            string ss = HttpContext.Current.Server.MapPath("~//Excel") + "\\" + exportName + ".xlsx";

            FileInfo file = new FileInfo(ss);
            if (file.Exists)
            {
                file.Create();
            }
            ep.SaveAs(file);
            ep.Dispose();
            pathString = ConfigurationManager.AppSettings["ExportAddress"].ToString() + exportName + ".xlsx";
            return pathString;
        }
        /// <summary>
        /// 导出渠道EXCEL
        /// </summary>
        /// <param name="userID">登陆的用户</param>
        /// <param name="isSupperUser">是否是超级用户</param>
        /// <param name="topNo">查询前多少条数据，0代表查询所有，如果isPager为false时，按照topNumber的数量查询</param>
        /// <param name="isPager">是否分页</param>
        /// <param name="filter">条件</param>
        /// <returns></returns>
        [Invoke]
        public string ExportChannelExcelFile(int userID, bool isSupperUser, int topNo, bool isPager, List<string> filter)
        {
            string filterStr = c_Filter.GetFilterStr(filter);
            string pathString = string.Empty;
            string exportName = Guid.NewGuid().ToString();
            OfficeOpenXml.ExcelPackage ep = new OfficeOpenXml.ExcelPackage();
            OfficeOpenXml.ExcelWorkbook work = ep.Workbook;
            OfficeOpenXml.ExcelWorksheet ws = work.Worksheets.Add(exportName);
            List<spGetCust_ChannelByCondition_Result> chList = this.ObjectContext.spGetCust_ChannelByCondition(topNo,0,isPager,userID,isSupperUser,filterStr).ToList();
            int irow = 1;
            foreach (spGetCust_ChannelByCondition_Result ch in chList)
            {
                ws.Cells[irow, 1].Value = ch.Name;
                ws.Cells[irow, 2].Value = ch.SalesName;
                ws.Cells[irow, 3].Value = ch.StatusName;
                ws.Cells[irow, 4].Value = ch.OrganizationTypeName;
                ws.Cells[irow, 5].Value = ch.SourceName;
                ws.Cells[irow, 6].Value = ch.Des;
            }
            string ss = HttpContext.Current.Server.MapPath("~//Excel") + "\\" + exportName + ".xlsx";

            FileInfo file = new FileInfo(ss);
            if (file.Exists)
            {
                file.Create();
            }
            ep.SaveAs(file);
            ep.Dispose();
            pathString = ConfigurationManager.AppSettings["ExportAddress"].ToString() + exportName + ".xlsx";
            return pathString;
        }

        /// <summary>
        /// 导出合同EXCEL
        /// </summary>
        /// <param name="userID">登陆的用户</param>
        /// <param name="isSupperUser">是否是超级用户</param>
        /// <param name="topNo">查询前多少条数据，0代表查询所有，如果isPager为false时，按照topNumber的数量查询</param>
        /// <param name="isPager">是否分页</param>
        /// <param name="filter">条件</param>
        /// <returns></returns>
        [Invoke]
        public string ExportContractExcelFile(int userID, bool isSupperUser, int topNo, bool isPager, List<string> filter)
        {
            string filterStr = c_Filter.GetFilterStr(filter);
            string pathString = string.Empty;
            string exportName = Guid.NewGuid().ToString();
            OfficeOpenXml.ExcelPackage ep = new OfficeOpenXml.ExcelPackage();
            OfficeOpenXml.ExcelWorkbook work = ep.Workbook;
            OfficeOpenXml.ExcelWorksheet ws = work.Worksheets.Add(exportName);
            List<spGetContract_BaseInfoByCondition_Result> chList = this.ObjectContext.spGetContract_BaseInfoByCondition(0, 0, false, userID, isSupperUser, filterStr).ToList();
            ws.Cells[1, 1].Value = "合同名称";
            ws.Cells[1, 2].Value = "客户";
            ws.Cells[1, 3].Value = "渠道";
            ws.Cells[1, 4].Value = "业务人员";
            ws.Cells[1, 5].Value = "状态";
            ws.Cells[1, 6].Value = "开始时间";
            ws.Cells[1, 7].Value = "结束时间";
            int irow = 2;
            foreach (spGetContract_BaseInfoByCondition_Result ch in chList)
            {
                ws.Cells[irow, 1].Value = ch.Name;
                ws.Cells[irow, 2].Value = ch.CustName;
                ws.Cells[irow, 3].Value = ch.ChannelName;
                ws.Cells[irow, 4].Value = ch.SalesName;
                ws.Cells[irow, 5].Value = ch.StatusName;
                ws.Cells[irow, 6].Value = ch.BeginDate.ToString();
                ws.Cells[irow, 7].Value = ch.EndDate.ToString();
                irow++;
            }
            string ss = HttpContext.Current.Server.MapPath("~//Excel") + "\\" + exportName + ".xlsx";
            string s = HttpContext.Current.Server.MapPath("~//Excel");
            DirectoryInfo dinfo = new DirectoryInfo(s);
            if (!dinfo.Exists)
            {
                dinfo.Create();
            }
            FileInfo file = new FileInfo(ss);
            if (file.Exists)
            {
                file.Create();
            }
            ep.SaveAs(file);
            ep.Dispose();
            pathString = ConfigurationManager.AppSettings["ExportAddress"].ToString() + exportName + ".xlsx";
            return pathString;
        }
        /// <summary>
        /// 将以逗号分割的id,转换成以逗号分割的名称
        /// </summary>
        /// <returns></returns>
        public string GetSplitIDToName(string TableName,string Ids)
        {
            ObjectResult<string> result = this.ObjectContext.spGetIDsToNames(TableName, Ids);
            if (result != null)
            {
                return result.SingleOrDefault();
            }
            return string.Empty;
        }

        /// <summary>
        /// 获取合同名称
        /// </summary>
        /// <param name="ContractID">合同ID</param>
        /// <returns>合同number</returns>
        [Invoke]
        public string GetContractNumber(int contractID)
        {
            string contractNumber = string.Empty;
            contractNumber = ObjectContext.spGetContractNumber(contractID).SingleOrDefault();
            return contractNumber;
        }

        /// <summary>
        /// 创建合同名称
        /// </summary>
        /// <param name="ContractID">合同ID</param>
        /// <returns>合同number</returns>
        [Invoke]
        public bool CreateContractNumber(int contractID)
        {
            bool returnValue = false;
            var outputParameter = new ObjectParameter("Return", typeof(bool));
            this.ObjectContext.spGenerateContractNumber(contractID, outputParameter);
            int rValue = (int)(outputParameter.Value);
            if (rValue == 1)
            {
                returnValue = true;
            }
            return returnValue;
        }
        /// <summary>
        /// 合同的应收记录
        /// </summary>
        /// <param name="contractID"></param>
        /// <returns></returns>
        [Invoke]
        public List<spGetContract_ReceiveableByCondition_Result> GetContract_RevicedByCondition(int contractID)
        {
            return ObjectContext.spGetContract_ReceiveableByCondition(0, 0, false, 0, true, " and a.ContractID=" + contractID).ToList();
        }
        /// <summary>
        /// 合同的应付记录
        /// </summary>
        /// <param name="contractID"></param>
        /// <returns></returns>
        [Invoke]
        public List<spGetContract_PayableByCondition_Result> GetContract_PayableByCondition(int contractID)
        {
            return ObjectContext.spGetContract_PayableByCondition(0, 0, false, 0, true, " and a.ContractID=" + contractID).ToList();
        }
    }
}