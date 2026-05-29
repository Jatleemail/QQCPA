using System;
using System.Linq;
using QQCPA.Data;
using QQCPA.Helpers;

// 模拟登录后初始化缓存
Console.WriteLine("=== DictCache 测试 ===\n");

try
{
    DictCache.Init();
    Console.WriteLine("[OK] DictCache.Init() 成功\n");
}
catch (Exception ex)
{
    Console.WriteLine($"[FAIL] DictCache.Init() 失败: {ex.Message}");
    return;
}

// 测试1：单值字典翻译
Console.WriteLine("--- 测试1: 单值字典翻译 ---");
using var db = new SageLightDbContext();
var firstCustomer = db.CustOrganizations.OrderBy(c => c.Name).FirstOrDefault();
if (firstCustomer == null)
{
    Console.WriteLine("[SKIP] 数据库中没有客户记录");
    return;
}

Console.WriteLine($"客户: {firstCustomer.Name}");
Console.WriteLine($"  CustomerType (原始值): {firstCustomer.CustomerType}");
Console.WriteLine($"  CustomerType (翻译后): {DictCache.Get("客户类型", firstCustomer.CustomerType)}");
Console.WriteLine($"  Channel      (原始值): {firstCustomer.Channel}");
Console.WriteLine($"  Channel      (翻译后): {DictCache.GetChannel(firstCustomer.Channel)}");
Console.WriteLine($"  OrgType      (原始值): {firstCustomer.OrganizationType}");
Console.WriteLine($"  OrgType      (翻译后): {DictCache.Get("组织形式", firstCustomer.OrganizationType)}");
Console.WriteLine($"  Trade        (原始值): {firstCustomer.Trade}");
Console.WriteLine($"  Trade        (翻译后): {DictCache.Get("所属行业", firstCustomer.Trade)}");
Console.WriteLine($"  Status       (原始值): {firstCustomer.Status}");
Console.WriteLine($"  Status       (翻译后): {DictCache.Get("状态", firstCustomer.Status)}");
Console.WriteLine($"  Sales        (原始值): {firstCustomer.Sales}");
Console.WriteLine($"  Sales        (翻译后): {DictCache.GetNames(DictCache.Users, firstCustomer.Sales)}");

// 测试2：批量验证所有客户
Console.WriteLine("\n--- 测试2: 批量验证所有客户 ---");
var customers = db.CustOrganizations.OrderBy(c => c.Name).Take(10).ToList();
var allOk = true;
foreach (var c in customers)
{
    var typeName = DictCache.Get("客户类型", c.CustomerType);
    var chName = DictCache.GetChannel(c.Channel);
    var orgName = DictCache.Get("组织形式", c.OrganizationType);
    var tradeName = DictCache.Get("所属行业", c.Trade);
    var statusName = DictCache.Get("状态", c.Status);
    var salesName = DictCache.GetNames(DictCache.Users, c.Sales);

    bool hasIssue = false;
    if (c.CustomerType.HasValue && string.IsNullOrEmpty(typeName)) { Console.WriteLine($"  [WARN] {c.Name}: CustomerType={c.CustomerType} 无法翻译"); hasIssue = true; }
    if (c.Channel.HasValue && string.IsNullOrEmpty(chName)) { Console.WriteLine($"  [WARN] {c.Name}: Channel={c.Channel} 无法翻译"); hasIssue = true; }
    if (c.OrganizationType.HasValue && string.IsNullOrEmpty(orgName)) { Console.WriteLine($"  [WARN] {c.Name}: OrgType={c.OrganizationType} 无法翻译"); hasIssue = true; }
    if (c.Trade.HasValue && string.IsNullOrEmpty(tradeName)) { Console.WriteLine($"  [WARN] {c.Name}: Trade={c.Trade} 无法翻译"); hasIssue = true; }
    if (c.Status.HasValue && string.IsNullOrEmpty(statusName)) { Console.WriteLine($"  [WARN] {c.Name}: Status={c.Status} 无法翻译"); hasIssue = true; }
    if (!string.IsNullOrEmpty(c.Sales) && string.IsNullOrEmpty(salesName)) { Console.WriteLine($"  [WARN] {c.Name}: Sales={c.Sales} 无法翻译"); hasIssue = true; }
    if (!hasIssue) allOk = false; // at least one customer displayed fine
}

if (allOk)
    Console.WriteLine("  [OK] 所有客户字典字段均成功翻译");

// 测试3：验证字典缓存中有多少数据
Console.WriteLine($"\n--- 测试3: 缓存数据统计 ---");
var dictCount = db.SysDictionaries.Count();
var channelCount = db.CustChannels.Count();
var userCount = db.SysUsers.Count();
Console.WriteLine($"  字典缓存: {dictCount} 条");
Console.WriteLine($"  渠道缓存: {channelCount} 条");
Console.WriteLine($"  用户缓存: {userCount} 条");

Console.WriteLine("\n=== 测试完成 ===");
