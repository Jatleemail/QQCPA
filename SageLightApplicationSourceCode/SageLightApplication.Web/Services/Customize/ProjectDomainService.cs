using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Linq;
using System.ServiceModel.DomainServices.EntityFramework;
using System.ServiceModel.DomainServices.Hosting;
using System.ServiceModel.DomainServices.Server;
using SageLightApplication.Web.Models;
using SageLightApplication.Lib.Definitions;
using System.Data.Objects;
using SageLightApplication.Lib.Helper;
using OfficeOpenXml;
using System.Web;
using System.IO;
using System.Configuration;
using SageLightApplication.Web.MessageSystem;

namespace SageLightApplication.Web.Services
{
    public partial class ProjectDomainService : LinqToEntitiesDomainService<SageLightDBEntities>
    {
        private Lib.DataHelpers.CombinationFilterStr c_Filter = new Lib.DataHelpers.CombinationFilterStr();
        [Invoke]
        public List<spGetProjectListByCondition_Result> GetProjectsByCondition(int currentUser, bool isSupperUser,bool ispager,int pageSize,int pageCurrent,List<string> filters)
        {
            string FilterStr = c_Filter.GetFilterStr(filters);
            var result = this.ObjectContext.spGetProjectListByCondition(currentUser, isSupperUser, ispager, pageSize, pageCurrent, FilterStr).ToList();
            return result;
        }

        //根据客户ID获得相关项目的详细信息
        public IQueryable<spGetProjectListByCondition_Result> GetProjectInfoByCustID(int custID)
        {
            return this.ObjectContext.spGetProjectListByCustomerID(custID).AsQueryable();
        }

        //根据项目ID获得一个项目的详细信息
        public IQueryable<Proj_BaseInfo> GetProjectInfoByID(int projectID)
        {
            return this.ObjectContext.Proj_BaseInfo.Where(c => c.ProjectID == projectID);
        }

        //根据服务类型，机构ID来查找出相应的保留编号
        public List<int> GetSequenceNumberByServiceTypeIDandInstitutionID(int ServiceTypeID,int InstitutionID) 
        {
            var temp=(from a in ObjectContext.Proj_NumberRule where a.ServiceTypeID==ServiceTypeID && a.InstitutionID==InstitutionID select a);
            List<int> list = new List<int>();
            foreach(var te in temp)
            {
                list.Add(Convert.ToInt32( te.SequenceNumber ));
            }
            return list;
        }

        //获得发票信息by InvoiceID
        public IQueryable<Proj_NumberRule> GetFina_NumberRulefoByNumberID(int number)
        {
            return this.ObjectContext.Proj_NumberRule.Where(c => c.NumberRoleID == number);
        }

        //根据项目编号ID查询出数据
        public IQueryable<Proj_NumberRule> GetProj_NumberRuleByNumberRoleID(int NumberRoleID)
        {
            return this.ObjectContext.Proj_NumberRule.Where(c => c.NumberRoleID == NumberRoleID);
        }
        //根据条件获得项目列表
        //public IQueryable<spGetProject_Result> GetProj_BaseInfoByCondition(byte status, string name, string annual, int createUserID, int currentUserID, int serviceTypeID)
        //{
        //    return this.ObjectContext.spGetProj_BaseInfoByCondition(status, name, annual, createUserID, currentUserID, serviceTypeID).AsQueryable();
        //}
        public IQueryable<spGetProjectBaseInfo_Result> GetProj_BaseInfoByID(Int16 status,string name,string annual,int createUserID,int currentUserID,int serviceTypeID) 
        {
            return this.ObjectContext.spGetProj_BaseInfoByCondition(status,name,annual,createUserID,currentUserID,serviceTypeID).AsQueryable();
        }
        //根据项目ID获得一个View项目信息
        public IQueryable<viewProjectInfo> GetViewProjectInfoByID(int projectID)
        {
            return this.ObjectContext.viewProjectInfoes.Where(c => c.ProjectID == projectID).AsQueryable();
        }
        public IQueryable<Proj_BaseInfo> GetProj_BaseInfoByProjectID(int projectID)
        {
            return this.ObjectContext.Proj_BaseInfo.Where(c => c.ProjectID == projectID).AsQueryable();
        }
        //根据项目ID获得一个View项目信息
        public IQueryable<viewProjectInfo> GetViewProjectInfoByGUID(string transationGUID)
        {
            return this.ObjectContext.viewProjectInfoes.Where(c => c.TransationGUID == transationGUID).AsQueryable();
        }

        //根据合同ID和客户ID和服务对象ID查询出所有信息
        public IQueryable<spGetProjectByContractID_Result> GetViewProjectInfoByContractID(int contractID, byte institutionID, string customerIDs)
        {
            return this.ObjectContext.spGetProjectByContractID(contractID, institutionID, customerIDs).AsQueryable();
        }
        //根据项目ID获得客户信息类别
        public IQueryable<Cust_Organization> GetCustomerByProject(int projectID)
        {
            return this.ObjectContext.spGetCustomerByProjectID(projectID).AsQueryable();            
        }

        //从字典表读取状态信息
        public IQueryable<Sys_FileDictionary> GetStatusList(string type)
        {
            return this.ObjectContext.Sys_FileDictionary.Where(c => c.FileType == type).AsQueryable();
        }     

        //从字典表读取报告字典信息
        public IQueryable<Sys_ProjectDictionary> GetProjectDictionary(string type)
        {
            return this.ObjectContext.Sys_ProjectDictionary.Where(c => c.ProjectDictionary == type).AsQueryable();
        }

        //删除一个项目
        [Invoke]
        public bool DeleteProjectByID(int delProjectID, List<int> delIDList)
        {
            var outputParameter = new ObjectParameter("Return", typeof(bool));
            string strID = string.Empty;
            foreach (int id in delIDList)
            {
                strID = id.ToString() + "," + strID;
            }
            this.ObjectContext.spDeleteProjectByProjectID(delProjectID, strID, outputParameter);
            return (bool)outputParameter.Value;
        }
        public IQueryable<Proj_SignReport> GetSignReportByReportID(int reportID)
        {
            return this.ObjectContext.Proj_SignReport.Where(c => c.ReportID == reportID).AsQueryable();
        }

        //是否存在关联报告修改数据
        [Invoke]
        public bool HasSignReport(int reportID)
        {
            bool isHas = false;
            if (ObjectContext.Proj_SignReport.Where(c=>c.ReportID == reportID).Count() > 0)
            {
                isHas = true;
            }
            return isHas;
        }

        //获得当前报告流程的状态
        [Invoke]
        public Proj_SignReport GetReportInfoByTransationGUID(string transationGUID)
        {
            return (from a in ObjectContext.Proj_SignReport
                    where a.TransationGUID == transationGUID
                    select a).FirstOrDefault();
        }

        [Invoke]
        public string ExportProjectExcelFile(int currentUser, bool isSupperUser,List<string> filters)
        {
            string filterStr = c_Filter.GetFilterStr(filters);
            string pathString = string.Empty;
            string exportName = Guid.NewGuid().ToString();
            OfficeOpenXml.ExcelPackage ep = new OfficeOpenXml.ExcelPackage();
            OfficeOpenXml.ExcelWorkbook work = ep.Workbook;
            OfficeOpenXml.ExcelWorksheet ws = work.Worksheets.Add(exportName);
            List<spGetProjectListByConditionExportFileData_Result> chList = this.ObjectContext.spGetProjectListByConditionExportFile(currentUser, isSupperUser, false, 0, 0, filterStr).ToList();
            ws.Cells[1, 1].Value = "状态";
            ws.Cells[1, 2].Value = "项目编号";
            ws.Cells[1, 3].Value = "项目名称";
            ws.Cells[1, 4].Value = "业务人员";
            ws.Cells[1, 5].Value = "服务类型";
            ws.Cells[1, 6].Value = "开始时间";
            ws.Cells[1, 7].Value = "项目经理";
            ws.Cells[1, 8].Value = "项目助理";
            ws.Cells[1, 9].Value = "应收（元）";
            ws.Cells[1, 10].Value = "已收（元）";
            int irow = 2;
            foreach (spGetProjectListByConditionExportFileData_Result ch in chList)
            {
                ws.Cells[irow, 1].Value = (object)ch.StatusName;
                ws.Cells[irow, 2].Value = (object)ch.Number;
                ws.Cells[irow, 3].Value = (object)ch.Name;
                ws.Cells[irow, 4].Value = (object)ch.SalesName;
                ws.Cells[irow, 5].Value = (object)ch.ChannelName;
                ws.Cells[irow, 6].Value = (object)ch.BeginTime.ToString();
                ws.Cells[irow, 7].Value = (object)ch.PMName;
                ws.Cells[irow, 8].Value = (object)ch.AssistantUserIDs;
                ws.Cells[irow, 9].Value = (object)ch.ReceiveableAmount;
                ws.Cells[irow, 10].Value = (object)ch.HasAmount;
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
        //public int GetPagerItemsCountByFilter(bool isSupperUser, int userID, List<string> filter, string TableName, string keyName)
        //{
        //    string filterStr = c_Filter.GetFilterStr(filter);
        //    return this.ObjectContext.spGetSearchResultItemsCount(TableName, keyName, filterStr, userID, isSupperUser).SingleOrDefault().Total ?? 0;
        //}
        [Invoke]
        public int GetPagerItemsCountByFilter(bool isSupperUser, int userID, List<string> filter)
        {
            string filterStr = c_Filter.GetFilterStr(filter);
            return this.ObjectContext.spGetSearchProjectItemsCount(filterStr, userID, isSupperUser).SingleOrDefault().Total ?? 0;
        }
        [Invoke]
        public bool CanDeleteProcedure(int projectID)
        {
            var outputParameter = new ObjectParameter("Result", typeof(bool));
            this.ObjectContext.CanDeleteProcedure("Proj_BaseInfo", projectID, outputParameter);
            return (bool)outputParameter.Value;
        }
        /// <summary>
        /// 获取项目编号
        /// </summary>
        /// <param name="ProjectID"></param>
        /// <returns></returns>
        public string GetProjectNumber(int ProjectID)
        {
            ObjectResult<string> result = this.ObjectContext.spGetProjectNumber(ProjectID);
            if (result != null)
            {
                return result.SingleOrDefault();
            }
            return string.Empty;
        }
        [Invoke]
        public List<spGetProjectListByCondition_Result> GetRelativeProjectsByCondition(int currentUser, bool isSupperUser, int projectID)
        {
            var result = this.ObjectContext.spGetRelativeProjectListByCondition(currentUser, isSupperUser, projectID).ToList();
            return result;
        }

        [Invoke]
        public int GetReportChangeCount(int projectID)
        {
            int count = 0;
            count = (from a in ObjectContext.Proj_ReportInfo
             join b in ObjectContext.Proj_SignReport on a.ReportID equals b.ReportID
             where a.ProjectID == projectID
             select b.ReportID).Count();
            return count;
        }
    }
}