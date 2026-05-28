using System;
using System.Net;
using System.Collections.Generic;

namespace SageLightApplication.Lib.DataHelpers
{
    public class CombinationFilterStr
    {
        public string GetFilterStr(List<string> filter)
        {
            string filterStr = string.Empty;
            if (filter != null)
            {
                for (int i = 0; i < filter.Count; i++)
                {
                    if (!string.IsNullOrWhiteSpace(filter[i]))
                    {
                        string[] colfilter = filter[i].Split(':');
                        string[] valueArray = colfilter[1].Split(',');
                        if (colfilter[0].Equals("Name") || colfilter[0].Equals("Title") || colfilter[0].Equals("SerialNumber"))
                        {
                            filterStr = filterStr + " AND " + colfilter[0] + " like '%" + colfilter[1] + "%'";
                        }
                        else if (colfilter[0].Equals("NameFunc"))
                        {
                            filterStr = filterStr + " AND (select dbo.F_GetContracttNumber(a.ContractID)) LIKE '%" + colfilter[1] + "%'";
                        }
                        else if (colfilter[0].Equals("ProNameFunc"))
                        {
                            filterStr = filterStr + " AND ((select dbo.F_GetProjectNumberByProID(a.ProjectID)) LIKE '%" + colfilter[1] + "%' or "
                                                    + " Name like '%" + colfilter[1] + "%')";
                        }
                        else if (colfilter[0].IndexOf("|Annual") > 0)
                        {
                            string orfilter = colfilter[0].Substring(0, colfilter[0].IndexOf("|Annual"));
                            if (valueArray.Length == 1)
                            {
                                filterStr = filterStr + " AND " + orfilter + " like '%" + colfilter[1] + "%'";
                            }
                            else
                            {
                                filterStr = filterStr + " AND (";
                                for(int u=0;u<valueArray.Length;u++)
                                {
                                    if (u < valueArray.Length - 1)
                                    {
                                        filterStr = filterStr + orfilter + " like '%" + valueArray[u] + "%' or ";
                                    }
                                    else
                                    {
                                        filterStr = filterStr + orfilter + " like '%" + valueArray[u] + "%'";
                                    }
                                }
                                filterStr = filterStr + ")";
                            }
                        }
                        else if (colfilter[0].IndexOf("|DateFilter") > 0)
                        {
                            string orfilter = colfilter[0].Substring(0, colfilter[0].IndexOf("|DateFilter"));
                            if (valueArray.Length == 1)
                            {
                                string fStr = "";
                                switch (colfilter[1])
                                {
                                    case "当天":
                                        fStr = " DateDiff(DAY,[CreateTime],getdate())=0";
                                        break;
                                    case "本周":
                                        fStr = " DateDiff(WEEK,[CreateTime],getdate())=0";
                                        break;
                                    case "本月":
                                        fStr = " datediff(MONTH," + orfilter + ",getdate())=0";
                                        break;
                                    case "三个月内": 
                                        DateTime startTime;
                                        if (DateTime.Now.Month > 3)
                                        {
                                            startTime = new DateTime(DateTime.Now.Year, DateTime.Now.Month - 3, DateTime.Now.Day);
                                        }
                                        else
                                        {
                                            startTime = new DateTime(DateTime.Now.Year - 1, DateTime.Now.Month + 12 - 3, DateTime.Now.Day);
                                        }
                                        fStr = " [CreateTime]>=" + startTime.ToString("yyyy-MM-dd");
                                        break;
                                    case "本年度":
                                        fStr = " DateDiff(YEAR,[CreateTime],getdate())=0";
                                        break;
                                }
                                filterStr = filterStr + " AND " + fStr;
                            }
                        }
                        else if (colfilter[0].IndexOf("|or") > 0)
                        {
                            string orfilter = colfilter[0].Substring(0, colfilter[0].IndexOf("|or"));
                            string[] farray = orfilter.Split('|');

                            if (valueArray.Length > 1)
                            {
                                for (int l = 0; l < valueArray.Length; l++)
                                {
                                    for (int j = 0; j < farray.Length; j++)
                                    {
                                        if (j < farray.Length - 1)
                                        {
                                            if (j == 0)
                                            {
                                                filterStr = filterStr + " AND (";
                                            }
                                            filterStr = filterStr + " charindex('," + valueArray[l] + ",',','+cast(" + farray[j] + " as nvarchar)+',')>0 or";
                                        }
                                        else
                                        {
                                            filterStr = filterStr + " charindex('," + valueArray[l] + ",',','+cast(" + farray[j] + " as nvarchar)+',')>0)";
                                        }
                                    }
                                }
                            }
                            else
                            {
                                if (farray.Length == 1)
                                {
                                    filterStr = filterStr + " or ( ";
                                    filterStr = filterStr + " charindex('," + valueArray[0] + ",',','+cast(" + farray[0] + " as nvarchar)+',')>0)";
                                }
                                else
                                {
                                    for (int j = 0; j < farray.Length; j++)
                                    {
                                        if (j < farray.Length - 1)
                                        {
                                            if (j == 0)
                                            {
                                                filterStr = filterStr + " AND( ";
                                            }
                                            filterStr = filterStr + " charindex('," + valueArray[0] + ",',','+cast(" + farray[j] + " as nvarchar)+',')>0 or";
                                        }
                                        else
                                        {
                                            filterStr = filterStr + " charindex('," + valueArray[0] + ",',','+cast(" + farray[j] + " as nvarchar)+',')>0)";
                                        }
                                    }
                                }
                            }
                        }
                        else if (colfilter[0].IndexOf("|DateArea") > 0)
                        {
                            string col = colfilter[0].Substring(0, colfilter[0].IndexOf("|DateArea"));
                            string[] valuearray = colfilter[1].Split(',');
                            filterStr = filterStr + " AND (isnull(" + col + ",'2000-1-1')>='" + valuearray[0] + "' and isnull(" + col + ",'2000-1-1')<='" + valuearray[1] + "')";
                        }
                        else if (colfilter[0].IndexOf("|BeginAndEnd") > 0)
                        {
                            string colstr = colfilter[0].Substring(0, colfilter[0].IndexOf("|BeginAndEnd"));
                            string[] colarray = colfilter[1].Split('|');
                            string[] valuearray = colfilter[1].Split(',');
                            if (valuearray.Length > 1)
                            {
                                filterStr = filterStr + " AND (" + colarray[0] + ">='" + valuearray[0] + "' and " + colarray[1] + " <='" + valuearray[1] + "'";
                            }
                        }
                        else if (colfilter[0].IndexOf("SunServiceTypeID") >= 0)
                        {
                            if (colfilter[0].IndexOf("SunServiceTypeID|Sum") >= 0)
                            {
                                filterStr = filterStr + " AND a.ProjectID in (select ProjectID from Proj_ReportInfo where SunServiceTypeID ='" + colfilter[1] + "')";
                            }
                            else
                            {
                                filterStr = filterStr + " AND a.ProjectID in (select ProjectID from Proj_ReportInfo where SunServiceTypeID ='" + colfilter[1] + "')";
                            }
                        }
                        else if (colfilter[0].IndexOf("|in") >= 0)
                        {
                            string colstr = colfilter[0].Substring(0, colfilter[0].IndexOf("|in"));
                            filterStr = filterStr + "AND " + colstr + " in (" + colfilter[1] + ")";
                        }
                        else if (colfilter[0].IndexOf("|notin") >= 0)
                        {
                            string colstr = colfilter[0].Substring(0, colfilter[0].IndexOf("|notin"));
                            filterStr = filterStr + "AND " + colstr + " not in (" + colfilter[1] + ")";
                        }
                        else if (colfilter[0].Equals("IsPerformance"))
                        {
                            if (colfilter[1] == "有")
                            {
                                filterStr = filterStr + " and a.IsPerformance = 1 ";
                            }
                            else
                            {
                                filterStr = filterStr + " and (a.IsPerformance = 0 or a.IsPerformance is null) ";
                            }
                        }
                        else
                        {
                            if (valueArray.Length > 1)
                            {
                                for (int k = 0; k < valueArray.Length; k++)
                                {
                                    string stri = colfilter[1];
                                    if (k < valueArray.Length - 1)
                                    {
                                        if (k == 0)
                                        {
                                            filterStr = filterStr + " AND( ";
                                        }
                                        filterStr = filterStr + " charindex('," + valueArray[k] + ",',','+cast(" + colfilter[0] + " as nvarchar)+',')>0 or";
                                    }
                                    else
                                    {
                                        filterStr = filterStr + " charindex('," + valueArray[k] + ",',','+cast(" + colfilter[0] + " as nvarchar)+',')>0)";
                                    }
                                }
                            }
                            else
                            {
                                filterStr = filterStr + " AND charindex('," + valueArray[0] + ",',','+cast(" + colfilter[0] + " as nvarchar)+',')>0";
                            }
                        }
                    }
                }
            }
            return filterStr;
        }
    }
}
