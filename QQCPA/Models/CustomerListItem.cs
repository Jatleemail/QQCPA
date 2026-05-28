using System;

namespace QQCPA.Models;

public sealed class CustomerListItem
{
    public int CustId { get; set; }
    public string Name { get; set; }
    public string CustomerTypeName { get; set; }
    public string ChannelName { get; set; }
    public string SalesName { get; set; }
    public string ConnectionPersonNames { get; set; }
    public string OrganizationTypeName { get; set; }
    public string TradeName { get; set; }
    public string StatusName { get; set; }
    public DateTime? CreateTime { get; set; }
}
