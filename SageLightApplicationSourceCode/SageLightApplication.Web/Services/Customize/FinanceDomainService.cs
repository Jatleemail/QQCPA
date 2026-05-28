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
using System.Web;
using System.IO;
using System.Configuration;
using SageLightApplication.Web.MessageSystem;

namespace SageLightApplication.Web.Services
{
    public partial class FinanceDomainService : LinqToEntitiesDomainService<SageLightDBEntities>
    {
        private Lib.DataHelpers.CombinationFilterStr c_Filter = new Lib.DataHelpers.CombinationFilterStr();
        //获得指定合同的付款汇总信息
        public IQueryable<spGetFinancePayableByCondition_Result> GetContractSettle_ByContractID(int ContractID) 
        {
            return this.ObjectContext.spGetContract_PaySettleAccountByContractID(ContractID).AsQueryable();
        }

        //获得指定合同的收款汇总信息
        public IQueryable<spGetFina_RealCollection_Result> GetContractRecevieSettle_ByContractID(int ContractID)
        {
            return this.ObjectContext.spGetContract_ReceiveSettleAccountByContractID(ContractID).AsQueryable();
        }
        public IQueryable<spGetFinancePayableByCondition_Result> GetContractAllPayable() 
        {
            return this.ObjectContext.spGetFina_AllPayable(false).AsQueryable();
        }
        //获得合同的未收款汇总信息
        public IQueryable<spGetFina_RealCollection_Result> GetContractAllNoPaying() 
        {
            return this.ObjectContext.spGetFina_AllRealCollection(false).AsQueryable();
        }

        //获得合同的未结算汇总信息
        public IQueryable<spGetFina_RealCollection_Result> GetContractAllBalance() 
        {
            return this.ObjectContext.spGetFina_AllRealCollection(false).Where(c=>c.ReceivedBalanceAmount == 0).AsQueryable();
        }
        //查询所有，有过结算的已付信息
        public IQueryable<Fina_HasPayable> GetAllProjectSettleList(int ContractID)
        {
            return this.ObjectContext.Fina_HasPayable.Where(c => c.ContractID == ContractID &&  c.Amount==0 && c.RealPayableID==null).AsQueryable();
        }
        public IQueryable<spGetFlowBaseInfo_Result> GetInvoiceByToDuUserID(string ToDuUserID) 
        {
            return this.ObjectContext.spGetFlowBaseInfoByToDoUserID(ToDuUserID).AsQueryable();
        }
        //查询所有，有过结算的已收信息
        public IQueryable<Fina_HasReceived> GetAllHasReceviedProjectSettleList(int ContractID)
        {
            return this.ObjectContext.Fina_HasReceived.Where(c => c.ContractID == ContractID && c.Amount==0 && c.RealCollectionID==null).AsQueryable();
        }

        public IQueryable<spGetHasPayableByCondition_Result> GetAllHasPayableDeitalList(int ContractID) 
        {
            return this.ObjectContext.spGetHasPayableByContractID(ContractID).AsQueryable();
        } 
        //根据合同ID和项目ID获得结算信息
        public IQueryable<Fina_HasPayable> GetProjectSettleInfo(int ContractID, int ProjectID)
        {
            return this.ObjectContext.Fina_HasPayable.Where(c => c.ContractID == ContractID && c.ProjectID == ProjectID).AsQueryable();
        }

        public IQueryable<Fina_HasReceived> GetHasReceivedByContractIDandProjectID(int ContractID,int ProjectID)
        {
            return this.ObjectContext.Fina_HasReceived.Where(c => c.ContractID == ContractID && c.ProjectID == ProjectID).AsQueryable();
        }

        //根据查询条件获得财务总表数据
        public IQueryable<spGetFinanceListByCondition_Result> GetFinanceListByCondition(int currentUser, bool isSupperUser, bool ispager, int pagerSize, int pagerCurrent, List<string> filters, string sumfilter, string sumfilter1)
        {
            string filterStr = c_Filter.GetFilterStr(filters);
            return this.ObjectContext.spGetFinanceListByCondition(currentUser, isSupperUser, pagerSize, pagerCurrent, ispager, filterStr, sumfilter, sumfilter1).AsQueryable();
        }

        [Invoke]
        public string ExportFinanceExcelFile(int currentUser, bool isSupperUser, List<string> filters, string sumfilter, string sumfilter1)
        {
            string filterStr = c_Filter.GetFilterStr(filters);
            string pathString = string.Empty;
            string exportName = Guid.NewGuid().ToString();
            OfficeOpenXml.ExcelPackage ep = new OfficeOpenXml.ExcelPackage();
            OfficeOpenXml.ExcelWorkbook work = ep.Workbook;
            OfficeOpenXml.ExcelWorksheet ws = work.Worksheets.Add(exportName);
            List<spGetFinanceListByCondition_Result> chList = this.ObjectContext.spGetFinanceListByCondition(currentUser, isSupperUser, 0, 0, false, filterStr, sumfilter, sumfilter1).ToList();//(currentUser, isSupperUser, 0, 0, false, filters, sumfilter, sumfilter1).ToList();
            ws.Cells[1, 1].Value = "合同";
            ws.Cells[1, 2].Value = "应收金额";
            ws.Cells[1, 3].Value = "已收金额";
            ws.Cells[1, 4].Value = "未收金额";
            ws.Cells[1, 5].Value = "收款结算";
            ws.Cells[1, 6].Value = "应付金额";
            ws.Cells[1, 7].Value = "已付金额";
            ws.Cells[1, 8].Value = "未付金额";
            ws.Cells[1, 9].Value = "付款结算";
            ws.Cells[1, 10].Value = "利润";
            ws.Cells[1, 11].Value = "开票金额";
            int irow = 2;
            foreach (spGetFinanceListByCondition_Result ch in chList)
            {
                ws.Cells[irow, 1].Value = (object)ch.Name;
                ws.Cells[irow, 2].Value = (object)ch.AccountReceiveable;
                ws.Cells[irow, 3].Value = (object)ch.HasAmount;
                ws.Cells[irow, 4].Value = (object)ch.NotHasAmount;
                ws.Cells[irow, 5].Value = (object)ch.RecivedBalanceAmount;
                ws.Cells[irow, 6].Value = (object)ch.Payable;
                ws.Cells[irow, 7].Value = (object)ch.HasPayable;
                ws.Cells[irow, 8].Value = (object)ch.NotPayable;
                ws.Cells[irow, 9].Value = (object)ch.PayableBalanceAmount;
                ws.Cells[irow, 10].Value = (object)ch.Profit;
                ws.Cells[irow, 11].Value = (object)ch.InvoiceAmount;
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

        [Invoke]
        public GetSumData_Result GetSumDataByFilter(string type, int currentUser, bool isSupperUser, List<string> filters, string sumfilter)
        {
            string filterStr = c_Filter.GetFilterStr(filters);
            return this.ObjectContext.GetSumData(type, currentUser, isSupperUser, filterStr, sumfilter).FirstOrDefault();
        }
        //根据查询条件获得财务总表数据
        public IQueryable<spGetProFinanceListByCondition_Result> GetProFinanceListByCondition(int currentUser, bool isSupperUser, bool ispager, int pagerSize, int pagerCurrent, List<string> filters, string sumfilter, string sumfilter1)
        {
            string filterStr = c_Filter.GetFilterStr(filters);
            return this.ObjectContext.spGetProFinanceListByCondition(currentUser, isSupperUser, pagerSize, pagerCurrent, ispager, filterStr, sumfilter, sumfilter1).AsQueryable();
        }

        [Invoke]
        public string ExportProFinanceExcelFile(int currentUser, bool isSupperUser, List<string> filters, string sumfilter, string sumfilter1)
        {
            string filterStr = c_Filter.GetFilterStr(filters);
            string pathString = string.Empty;
            string exportName = Guid.NewGuid().ToString();
            OfficeOpenXml.ExcelPackage ep = new OfficeOpenXml.ExcelPackage();
            OfficeOpenXml.ExcelWorkbook work = ep.Workbook;
            OfficeOpenXml.ExcelWorksheet ws = work.Worksheets.Add(exportName);
            List<spGetProjectListByConditionExcelFile_Result> chList = this.ObjectContext.spGetProjectListByConditionExcelFile(currentUser, true, 0, 0, false, filterStr, sumfilter, sumfilter1).ToList();
            ws.Cells[1, 1].Value = "合同编号";
            ws.Cells[1, 2].Value = "项目编号";
            ws.Cells[1, 3].Value = "项目名称";
            ws.Cells[1, 4].Value = "应收金额";
            ws.Cells[1, 5].Value = "已收金额";
            ws.Cells[1, 6].Value = "未收金额";
            ws.Cells[1, 7].Value = "收款结算";
            ws.Cells[1, 8].Value = "应付金额";
            ws.Cells[1, 9].Value = "已付金额";
            ws.Cells[1, 10].Value = "未付金额";
            ws.Cells[1, 11].Value = "付款结算";
            ws.Cells[1, 12].Value = "利润";
            ws.Cells[1, 13].Value = "发票金额";
            ws.Cells[1, 14].Value = "合同状态";
            int irow = 2;
            foreach (spGetProjectListByConditionExcelFile_Result ch in chList)
            {
                ws.Cells[irow, 1].Value = (object)ch.ContractNameID;
                ws.Cells[irow, 2].Value = (object)ch.ProjectNumber;
                ws.Cells[irow, 3].Value = (object)ch.Name;
                ws.Cells[irow, 4].Value = (object)ch.AccountReceiveable;
                ws.Cells[irow, 5].Value = (object)ch.HasAmount;
                ws.Cells[irow, 6].Value = (object)ch.NotHasAmount;
                ws.Cells[irow, 7].Value = (object)ch.RecivedBalanceAmount;
                ws.Cells[irow, 8].Value = (object)ch.Payable;
                ws.Cells[irow, 9].Value = (object)ch.HasPayable;
                ws.Cells[irow, 10].Value = (object)ch.NotPayable;
                ws.Cells[irow, 11].Value = (object)ch.PayableBalanceAmount;
                ws.Cells[irow, 12].Value = (object)ch.Profit;
                ws.Cells[irow, 13].Value = (object)ch.InoiceAmount;
                if (ch.ProjectStatus == 94 && ch.ReceiveAmount == ch.HasReceiveAmount)
                {
                    ws.Cells[irow, 14].Value = "完成";
                }
                else
                {
                    ws.Cells[irow, 14].Value = "未完成";
                }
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

        //wangzhiqiang--获取实收信息【最新方法】
        [Invoke]
        public List<spGetFina_RealCollectionByCondition_Result> GetFina_RealCollectionByCondition(int currentUser, bool isSupperUser, bool ispager, int pagerSize, int pagerCurrent, List<string> filters)
        {
            string filterStr = c_Filter.GetFilterStr(filters);
            return this.ObjectContext.spGetFina_RealCollectionByCondition(pagerSize, pagerCurrent, ispager, currentUser, isSupperUser, filterStr).ToList();
        }
        //wangzhiqiang--实收信息的详细信息[即：已收信息]
        [Invoke]
        public List<spGetFina_HasReceivedByRealID_Result> GetFina_HasReceivedByRealID(int realID)
        {
            return this.ObjectContext.spGetFina_HasReceivedByRealID(realID).ToList();
        }
        //wangzhiqiang--获取实付信息【最新方法】
        [Invoke]
        public List<spGetFina_RealPayableByCondition_Result> GetFina_RealPayableByCondition(int currentUser, bool isSupperUser, bool ispager, int pagerSize, int pagerCurrent, List<string> filters)
        {
            string filterStr = c_Filter.GetFilterStr(filters);
            return this.ObjectContext.spGetFina_RealPayableByCondition(pagerSize,pagerCurrent,ispager,currentUser,isSupperUser,filterStr).ToList();
        }
        //wangzhiqiang--实付信息的详细信息[即：已付信息]
        [Invoke]
        public List<spGetFina_HasPayableByRealID_Result> GetFina_HasPayableConditionByRealID(int realID)
        {
            return this.ObjectContext.spGetFina_HasPayableByRealID(realID).ToList();
        }
        //获取财务总表信息
        [Invoke]
        public List<spGetFinancePayableByCondition_Result> GetFinancePayableListByConditionInvoke(int currentUser, bool isSupperUser, bool ispager, int pagerSize, int pagerCurrent, List<string> filters, string sumfilter, string sumfilter1)
        {
            string filterStr = c_Filter.GetFilterStr(filters);
            return this.ObjectContext.spGetFina_PayableByCondition(currentUser, isSupperUser, pagerSize, pagerCurrent, ispager, filterStr, sumfilter, sumfilter1).ToList();
        }
        public IQueryable<spGetAllReceiveableAmount_Result> GetAllReceiveable(int invoiceID,int contractID, List<string> filter) 
        {
            string filters = c_Filter.GetFilterStr(filter); //string fi= "Status|notin:93,90,12"
            return this.ObjectContext.spGetAllReceiveableAmountByCondition(contractID, invoiceID, filters).AsQueryable();
        }

        public IQueryable<spGetContractRevicedByCondition_Result> GetContractAllAmount(int contractID) 
        {
            //查询本合同已经开票或正在开票的金额
            return this.ObjectContext.spGetContractAllRevicedByCondition(contractID).AsQueryable();
        }
        //获取合同应付金额
        public IQueryable<spGetContractRevicedByCondition_Result> GetContractReviced(int contractID) 
        {
            return this.ObjectContext.spGetContractRevicedByContractID(contractID).AsQueryable();
        }
        //获取已付信息
        public IQueryable<Fina_HasReceived> GetFina_HasReceivedByID(int hasReceivedID) 
        {
            return this.ObjectContext.Fina_HasReceived.Where( c => c.HasReceivedID==hasReceivedID);
        }
        //获取已付信息
        public IQueryable<Fina_HasPayable> GetFina_HasPayableByID(int hasPayableID)
        {
            return this.ObjectContext.Fina_HasPayable.Where(c => c.HasPayableID == hasPayableID);
        }
        public IQueryable<spGetHasRevicedListByCondition_Result> GetProjectAmountByContractID(int contractID) 
        {
            return this.ObjectContext.spGetHasRevicedListByContractID(contractID).AsQueryable();
        }
        public IQueryable<spGetHasRevicedByProjectID_Result> GetContractAmountByProjectID(int projectID)
        {
            return this.ObjectContext.spGetHasRevicedByProjectID(projectID).AsQueryable();
        }
        //获得合同下所有已付信息
        public IQueryable<Fina_HasPayable> GetFinanceHasPayableListByContractID(int contractID) 
        {
            return this.ObjectContext.Fina_HasPayable.Where(c => c.ContractID == contractID);           
        }
        //根据合同ID查询出所有已付信息
        public IQueryable<Fina_HasReceived> GetFina_HasReceiveByRealCollectionID(int RealCollectionID)
        {
            return this.ObjectContext.Fina_HasReceived.Where(c => c.RealCollectionID == RealCollectionID && c.BalanceAmount==0);
        }
        //根据已付ID查询出本条记录的实付信息
        public IQueryable<Fina_RealCollection> GetFina_RealCollectionByRealCollectionByID(int RealCollectionID) 
        {
            return this.ObjectContext.Fina_RealCollection.Where(c => c.RealCollectionID==RealCollectionID);
        }

        public IQueryable<Fina_HasReceived> GetFina_HasReceiveableByContractID(int contractID) 
        {
            return this.ObjectContext.Fina_HasReceived.Where(c=>c.ContractID==contractID);
        }

       //获取合同下的项目款项信息
        public IQueryable<spGetContactPayableInfoByCondition_Result> GetContractProjectPayInfoByCondition(int ContractID) 
        {
            return this.ObjectContext.spGetContact_PayableInfoByCondition(ContractID).AsQueryable();
        }
        //获取项目下的合同款项信息
        public IQueryable<spGetProject_PayableInfoByCondition_Result> GetProject_PayableInfoByCondition(int projectID)
        {
            return this.ObjectContext.spGetProject_PayableInfoByCondition(projectID).AsQueryable();
        }
        //获取项目下所有收款信息，根据合同编号
        public IQueryable<spGetHasRevicedByCondition_Result> GetProjectAllReceiveableByContractID(int ContractID)
        {
            IQueryable<spGetHasRevicedByCondition_Result> tt=this.ObjectContext.spGetHasRevicedByContractID(ContractID).AsQueryable();
            return tt;
        }
        
        //获取所有项目信息
        public IQueryable<Proj_BaseInfo> GetProjectName() 
        {
            return this.ObjectContext.Proj_BaseInfo.AsQueryable();
        }

        public IQueryable<viewProjectInfo> getProNumber_byContractID(int id) 
        {
            return this.ObjectContext.viewProjectInfoes.Where(c=>c.ContractID==id).AsQueryable();
        }

        //获得收款列表信息
        [Invoke]
        public List<spGetFina_RealCollection_Result> GetFina_ReviceByGroup(int currentUser, bool isSupperUser, bool ispager, int pagerSize, int pagerCurrent, List<string> filters, string sumfilter, string sumfilter1)
        {
            string filterStr = c_Filter.GetFilterStr(filters);
            return this.ObjectContext.spGetFina_ReviceByCondition(currentUser, isSupperUser, pagerSize, pagerCurrent, ispager, filterStr, sumfilter, sumfilter1).ToList();
        }
        //获得发票详细信息by InvoiceID
        public IQueryable<Fina_InvoiceDetail> GetFina_InvoiceListByInvoiceID(int invoiceID) 
        {
            return this.ObjectContext.Fina_InvoiceDetail.Where(c => c.InvoiceID == invoiceID);
        }

        //获得发票信息by InvoiceID
        public IQueryable<Fina_Invoice> GetFina_InvoiceinfoByInvoiceID(int invoiceID) 
        {
            return this.ObjectContext.Fina_Invoice.Where(c => c.InvoiceID == invoiceID);
        }

        //根据GUID获得项目数据
        public IQueryable<Fina_Invoice> GetFina_InvoiceBaseByGuID(string guID) 
        {
            return this.ObjectContext.Fina_Invoice.Where(c=>c.TransationGUID==guID);
        }
        [Invoke]
        public List<spGetFina_InvoiceListByCondition_Result> GetFina_InvoiceListByCondition(int currentUserID,bool isSupperUser,bool ispager,int pageSize,int pageCurrent,List<string> filters) 
        {
            string FilterStr = c_Filter.GetFilterStr(filters);
            return this.ObjectContext.spGetFina_InvoiceListByCondition(currentUserID,isSupperUser,pageSize,pageCurrent,ispager,FilterStr).ToList(); 
        }
        //获得合同已付信息by contractID
        public IQueryable<Fina_HasReceived> GetCust_ContractDetailInfoByContractID(int contractID)
        {
            return this.ObjectContext.Fina_HasReceived.Where(c => c.ContractID == contractID);
        }

        //获得合同已付信息by realCollectionID
        public IQueryable<Fina_HasReceived> GetCust_ContractDetailInfoByRealCollectionID(int realCollectionID)
        {
            return this.ObjectContext.Fina_HasReceived.Where(c => c.RealCollectionID == realCollectionID);
        }
        
        //获得合同已付信息
        public IQueryable<Fina_HasPayable> GetFina_HasPayableByContractID(int contractID)
        {
            return this.ObjectContext.Fina_HasPayable.Where(c => c.ContractID == contractID);
        }
        //获得项目已付信息
        public IQueryable<Fina_HasPayable> GetProFina_HasPayableByProjectID(int projectID)
        {
            return this.ObjectContext.Fina_HasPayable.Where(c => c.ProjectID == projectID);
        }
        //获取项目已收信息
        public IQueryable<Fina_HasReceived> GetProFina_HasReceivedByProjectID(int projectID)
        {
            return this.ObjectContext.Fina_HasReceived.Where(c => c.ProjectID == projectID);
        }
        //public IQueryable<Fina_RealCollection> GetRealCollectionByCondition(short institutionID, int customerID, int receiveUserID, string name, DateTime beginDate1, DateTime beginDate2, int currentUserID, int paymentType)
        //{
        //    return this.ObjectContext.spGetRealCollectionByCondition(institutionID, customerID, name, receiveUserID, beginDate1, beginDate2, currentUserID, paymentType).AsQueryable();
        //}

        //获得实际收入信息by realCollectionID
        public Fina_RealCollection GetFina_RealCollectionByRealCollectionID(int realCollectionID)
        {
            return this.ObjectContext.Fina_RealCollection.Where(c => c.RealCollectionID == realCollectionID).FirstOrDefault();
        }

        //获得已收入信息by realCollectionID
        public IQueryable<Fina_HasReceived> GetFina_HasReceivedByRealCollectionID(int realCollectionID)
        {
            return this.ObjectContext.Fina_HasReceived.Where(c => c.RealCollectionID == realCollectionID).AsQueryable();
        }

       
        //获得实付信息by PayableID
        public IQueryable<Fina_RealPayable> GetFina_RealPayableByRealCollectionID(int payableID)
        {
            return this.ObjectContext.Fina_RealPayable.Where(c => c.RealPayableID == payableID).AsQueryable();
            
        }
        //获得已付信息by PayableID
        public IQueryable<Fina_HasPayable> GetFina_HasPayableByRealCollectionID(int payableID)
        {
            return this.ObjectContext.Fina_HasPayable.Where(c=>c.HasPayableID==payableID).AsQueryable();
        }
        //获得应付信息by PayableID
        public IQueryable<Contract_Payable> GetFina_PayableByID(int payableID)
        {
            return this.ObjectContext.Contract_Payable.Where(c => c.PayableID == payableID).AsQueryable();
            
        }
        //获得应付信息by ContractID
        public IQueryable<Contract_Payable> GetContract_PayableInfoByID(int ContractID)
        {
            return this.ObjectContext.Contract_Payable.Where(c => c.ContractID == ContractID).AsQueryable();

        }


       //根据实付ID，查询已付信息
        public IQueryable<Fina_HasPayable> GetFina_HasPayableByRealPayable_realPayableID(int payableID)
        {
            return this.ObjectContext.Fina_HasPayable.Where(c => c.RealPayableID == payableID).AsQueryable();
         
        }

        //获得合同的应付已付信息
        [Invoke]
        public List<string> Get_AccountInfo(string userID, string moduleID, string row)
        {
            var temp = from a in ObjectContext.Contract_Payable
                       join b in ObjectContext.Contract_BaseInfo
                       on a.ContractID equals b.ContractID
                       join c in ObjectContext.Fina_HasPayable
                       on a.ContractID equals c.ContractID
                       group a by new{a.ContractID,b,c} into g
                    
                       select new
                       {
                        x= g.Sum(y=>y.Amount),
                    
                        z=g.Key.b.Name.Max()
                        
                       };

            List<string> strs = new List<string>();
            foreach(var ite in temp)
            {
                strs.Add(ite.z.ToString());
            }
            return strs;
        }



        //ID获取所有实付信息
        public IQueryable<Fina_RealPayable> GetFina_RealPayableByRealID(int CID) 
        {
            return this.ObjectContext.Fina_RealPayable.Where(c=>c.RealPayableID==CID).AsQueryable();           
        }
        //根据实付ID，获取所有已付信息
        public IQueryable<Fina_HasPayable> GetFina_HasPayableByRealID(int RID)
        {
            return this.ObjectContext.Fina_HasPayable.Where(c => c.RealPayableID == RID && c.BalanceAmount==0).AsQueryable();
        }

        //是否存在关联已收数据
        [Invoke]
        public bool HasFina_HasReceiveds(int realCollectionID)
        {
            bool isHas = false;
            if (ObjectContext.Fina_HasReceived.Where(c => c.RealCollectionID == realCollectionID).Count() > 0)
            {
                isHas = true;
            }
            return isHas;
        }
        //获得合同下的项目编号
        public IQueryable<viewProjectInfo> Get_ProjectNumberByContractID(int ContractID)
        {
            List<viewProjectInfo> list = new List<viewProjectInfo>();
            var temp = from a in ObjectContext.Proj_BaseInfo
                       join b in ObjectContext.viewProjectInfoes
                       on a.ProjectID equals b.ProjectID
                       where a.ContractID == ContractID
                       select b ;
                   
          list = temp.ToList();
          return list.AsQueryable();
        }

        //获得项目下的应付和已付
        [Invoke]
        public decimal[] Get_ContractTotalPayableMoney(int ProjectID,int HasPayableID)
        {

            decimal[] tempSum = new decimal[2];
            //项目应付款
            tempSum[0] = (from a in ObjectContext.Contract_Payable
                               where a.ProjectID == ProjectID
                               select new { amount = a.Amount }).Sum(s => s.amount).GetValueOrDefault();

            ////项目已付中除去当前编辑的已付金额
            //decimal currentEditMoney = (from d in ObjectContext.Fina_HasPayable
            //                        where d.ProjectID == ProjectID && d.HasPayableID != HasPayableID
            //                        select new { money = d.Amount }).Sum(z => z.money).GetValueOrDefault();

            //项目已付中除去（当前项目的当前实付）下的已付金额
            decimal currentEditMoney = (from d in ObjectContext.Fina_HasPayable
                                        where d.ProjectID == ProjectID && d.RealPayableID != HasPayableID
                                        select new { money = d.Amount }).Sum(z => z.money).GetValueOrDefault();


            tempSum[1] = tempSum[0] - currentEditMoney;
            return tempSum;
        }

        //获得项目下的应收和已收
        [Invoke]
        public decimal[] Get_ContractTotalReceiveableMoney(int ProjectID,int HasReceiveableID)
        {
            decimal[] tempSum = new decimal[2];
            //项目应收款
            tempSum[0] = (from a in ObjectContext.Contract_Receiveable
                               where a.ProjectID == ProjectID
                               select new { amount = a.Amount }).Sum(s => s.amount).GetValueOrDefault();
            //项目已收中出去当前选择的已收金额
            decimal currentEditMoney = (decimal)(from d in ObjectContext.Fina_HasReceived
                                    where d.ProjectID == ProjectID && d.HasReceivedID != HasReceiveableID
                                    select new { money = d.Amount }).Sum(z => z.money).GetValueOrDefault();
            tempSum[1] = tempSum[0] - currentEditMoney;
            return tempSum;
        }

        [Invoke]
        public int GetPagerItemsCountByFilter(bool isSupperUser, int userID, List<string> filter, string TableName, string keyName)
        {
            string filterStr = c_Filter.GetFilterStr(filter);
            return this.ObjectContext.spGetSearchResultItemsCount(TableName, keyName, filterStr, userID, isSupperUser).SingleOrDefault().Total ?? 0;
        }
        [Invoke]
        public int GetInvoicePagerItemsCountByFilter(bool isSupperUser, int userID, List<string> filter)
        {
            string filterStr = c_Filter.GetFilterStr(filter);
            return this.ObjectContext.spGetSearchInvoiceItemsCount(filterStr, userID, isSupperUser).SingleOrDefault().Total ?? 0;
        }
        [Invoke]
        public List<spGetTable_Annuals_Result> GetFinanceAnnuals()
        {
            return this.ObjectContext.spGetTable_Annuals().ToList();
        }

    }
}