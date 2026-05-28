using System;
using System.Data;
using System.Configuration;
using System.Web;
using System.Web.Security;
using System.Web.UI;
using System.Web.UI.WebControls;
using System.Web.UI.WebControls.WebParts;
using System.Web.UI.HtmlControls;
using System.Collections;
using System.Collections.Generic;

/// <summary>
/// Summary description for GlobalDate
/// </summary>
public class GlobalDate
{
    private volatile static GlobalDate date = new GlobalDate();
    public IList<SMSReport> SMSReportList = new List<SMSReport>();
    public IList<SMSContent> SMSContentList = new List<SMSContent>();
    public static GlobalDate GetDate()
    {
        return date;
    }
    public IList<SMSContent> GetSMSContentList()
    {
        return SMSContentList;
    }


}
