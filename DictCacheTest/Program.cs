using System;
using System.Linq;
using QQCPA.Data;

using var db = new SageLightDbContext();

// 查看所有字典类型
Console.WriteLine("=== 所有字典类型 ===");
var types = db.SysDictionaries.Select(d => d.Type).Distinct().OrderBy(t => t).ToList();
foreach (var t in types)
    Console.WriteLine($"  \"{t}\"");

// 查看 CustomerType=224 对应的字典
Console.WriteLine("\n=== DictionaryId=224 的记录 ===");
var d224 = db.SysDictionaries.Where(d => d.DictionaryId == 224).ToList();
foreach (var d in d224)
    Console.WriteLine($"  Type=\"{d.Type}\", Id={d.DictionaryId}, Name=\"{d.Name}\"");

// 查看 Status=44 对应的字典
Console.WriteLine("\n=== DictionaryId=44 的记录 ===");
var d44 = db.SysDictionaries.Where(d => d.DictionaryId == 44).ToList();
foreach (var d in d44)
    Console.WriteLine($"  Type=\"{d.Type}\", Id={d.DictionaryId}, Name=\"{d.Name}\"");

// 查看 OrgType=50 对应的字典
Console.WriteLine("\n=== DictionaryId=50 的记录 ===");
var d50 = db.SysDictionaries.Where(d => d.DictionaryId == 50).ToList();
foreach (var d in d50)
    Console.WriteLine($"  Type=\"{d.Type}\", Id={d.DictionaryId}, Name=\"{d.Name}\"");

// 查看 OrgType=55 对应的字典
Console.WriteLine("\n=== DictionaryId=55 的记录 ===");
var d55 = db.SysDictionaries.Where(d => d.DictionaryId == 55).ToList();
foreach (var d in d55)
    Console.WriteLine($"  Type=\"{d.Type}\", Id={d.DictionaryId}, Name=\"{d.Name}\"");

// 查看 Trade=79 对应的字典
Console.WriteLine("\n=== DictionaryId=79 的记录 ===");
var d79 = db.SysDictionaries.Where(d => d.DictionaryId == 79).ToList();
foreach (var d in d79)
    Console.WriteLine($"  Type=\"{d.Type}\", Id={d.DictionaryId}, Name=\"{d.Name}\"");

// 查看包含"客户类型"的字典
Console.WriteLine("\n=== 包含'客户类型'的字典 ===");
var ctTypes = db.SysDictionaries.Where(d => d.Type != null && d.Type.Contains("客户类型")).Select(d => d.Type).Distinct().ToList();
foreach (var t in ctTypes)
    Console.WriteLine($"  \"{t}\"");

// 查看包含"状态"的字典
Console.WriteLine("\n=== 包含'状态'的字典 ===");
var stTypes = db.SysDictionaries.Where(d => d.Type != null && d.Type.Contains("状态")).Select(d => d.Type).Distinct().ToList();
foreach (var t in stTypes)
    Console.WriteLine($"  \"{t}\"");

// 查看包含"组织形式"的字典
Console.WriteLine("\n=== 包含'组织形式'的字典 ===");
var otTypes = db.SysDictionaries.Where(d => d.Type != null && d.Type.Contains("组织形式")).Select(d => d.Type).Distinct().ToList();
foreach (var t in otTypes)
    Console.WriteLine($"  \"{t}\"");

// 查看包含"所属行业"的字典
Console.WriteLine("\n=== 包含'所属行业'的字典 ===");
var trTypes = db.SysDictionaries.Where(d => d.Type != null && d.Type.Contains("所属行业")).Select(d => d.Type).Distinct().ToList();
foreach (var t in trTypes)
    Console.WriteLine($"  \"{t}\"");

// 查看 CustomerListPage 中实际用到的 CustomerType 值分布
Console.WriteLine("\n=== 客户表中 CustomerType 值分布 ===");
var ctDist = db.CustOrganizations.Where(c => c.CustomerType.HasValue).GroupBy(c => c.CustomerType).Select(g => new { Type = g.Key, Count = g.Count() }).OrderByDescending(x => x.Count).Take(10).ToList();
foreach (var x in ctDist)
    Console.WriteLine($"  CustomerType={x.Type}, 数量={x.Count}");
