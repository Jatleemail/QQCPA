using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.EntityFrameworkCore;
using OfficeOpenXml;
using QQCPA.Data;
using QQCPA.Models;

namespace QQCPA.UITests;

internal static class RealCollectionImportTestData
{
    public sealed record ProjectFixture(
        int ProjectId, int ContractId, decimal Remaining, int ServiceTypeId,
        string Name, string ProjectNumber);

    public static List<ProjectFixture> PickProjects(int count, bool financialService = false,
        decimal minRemaining = 10m)
    {
        using var db = new SageLightDbContext();

        // 默认只取非财务服务项目，避免默认测试还要填起止时间；
        // 需要验证财务服务规则时显式传 financialService: true。
        var candidates = (from p in db.ProjBaseInfos
                          where p.ContractId > 0
                              && (financialService ? p.ServiceTypeId == 68 : p.ServiceTypeId != 68)
                          join r in db.ContractReceiveables on p.ProjectId equals r.ProjectId!.Value
                          group r by new
                          {
                              p.ProjectId, p.ContractId, p.ServiceTypeId,
                              p.Name, p.ProjectNumber
                          }
                          into g
                          select new
                          {
                              g.Key.ProjectId,
                              g.Key.ContractId,
                              g.Key.ServiceTypeId,
                              g.Key.Name,
                              g.Key.ProjectNumber,
                              Receivable = g.Sum(x => x.Amount ?? 0)
                          })
            .Where(x => x.Receivable > 0)
            .OrderByDescending(x => x.Receivable)
            .Take(500)
            .ToList();

        var result = new List<ProjectFixture>();
        foreach (var c in candidates)
        {
            var otherHas = db.FinaHasReceiveds
                .Where(h => h.ProjectId == c.ProjectId)
                .Sum(h => h.Amount ?? 0);
            var remaining = c.Receivable - otherHas;
            if (remaining < minRemaining) continue;
            result.Add(new ProjectFixture(c.ProjectId, c.ContractId, remaining,
                c.ServiceTypeId, c.Name ?? "", c.ProjectNumber ?? ""));
            if (result.Count == count) break;
        }

        if (result.Count < count)
            throw new InvalidOperationException($"找不到 {count} 个满足条件的测试项目");
        return result;
    }

    public static int PickProjectWithoutContract()
    {
        using var db = new SageLightDbContext();
        return db.ProjBaseInfos.AsNoTracking()
            .Where(p => p.ContractId <= 0)
            .Select(p => p.ProjectId)
            .First();
    }

    public static (byte InstitutionId, int AccountId) PickInstitutionAndAccount()
    {
        using var db = new SageLightDbContext();
        var institution = db.SysInstitutions.AsNoTracking().OrderBy(i => i.InstitutionId).First();
        var account = db.BankAccounts.AsNoTracking().OrderBy(a => a.AccountId).First();
        return (institution.InstitutionId, account.AccountId);
    }

    public static string WriteWorkbook(Action<ExcelPackage> fill)
    {
        ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
        var path = Path.Combine(Path.GetTempPath(), $"rc-import-{Guid.NewGuid():N}.xlsx");
        using var pkg = new ExcelPackage();
        fill(pkg);
        pkg.SaveAs(new FileInfo(path));
        return path;
    }

    public static ExcelWorksheet AddSheet(ExcelPackage pkg, string name, params string[] headers)
    {
        var sheet = pkg.Workbook.Worksheets.Add(name);
        for (var i = 0; i < headers.Length; i++)
            sheet.Cells[1, i + 1].Value = headers[i];
        return sheet;
    }

    public static void AddRow(ExcelWorksheet sheet, int row, params object?[] values)
    {
        for (var i = 0; i < values.Length; i++)
            sheet.Cells[row, i + 1].Value = values[i];
    }

    public static void CleanupByTitlePrefix(string prefix)
    {
        using var db = new SageLightDbContext();
        var ids = db.FinaRealCollections
            .Where(r => r.Title != null && r.Title.StartsWith(prefix))
            .Select(r => r.RealCollectionId).ToList();
        if (ids.Count == 0) return;
        db.FinaHasReceiveds.RemoveRange(
            db.FinaHasReceiveds.Where(h => ids.Contains(h.RealCollectionId!.Value)));
        db.FinaRealCollections.RemoveRange(
            db.FinaRealCollections.Where(r => ids.Contains(r.RealCollectionId)));
        db.SaveChanges();
    }

    public static T RunOnSta<T>(Func<T> action)
    {
        Exception? error = null;
        T result = default!;
        using var done = new ManualResetEventSlim(false);
        var thread = new Thread(() =>
        {
            try
            {
                var dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
                SynchronizationContext.SetSynchronizationContext(
                    new System.Windows.Threading.DispatcherSynchronizationContext(dispatcher));
                result = action();
            }
            catch (Exception ex) { error = ex; }
            finally { done.Set(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        if (!done.Wait(TimeSpan.FromSeconds(180)))
            throw new TimeoutException("STA 线程未在 180 秒内完成");
        if (error is not null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
        return result;
    }
}
