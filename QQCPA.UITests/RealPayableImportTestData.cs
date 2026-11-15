using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.EntityFrameworkCore;
using OfficeOpenXml;
using QQCPA.Data;

namespace QQCPA.UITests;

internal static class RealPayableImportTestData
{
    public sealed record ProjectFixture(
        int ProjectId, int ContractId, decimal Remaining,
        string Name, string ProjectNumber);

    public static List<ProjectFixture> PickProjects(int count, decimal minRemaining = 10m)
    {
        using var db = new SageLightDbContext();

        var candidates = (from p in db.ProjBaseInfos
                          where p.ContractId > 0
                          join cp in db.ContractPayables on p.ProjectId equals cp.ProjectId!.Value
                          group cp by new
                          {
                              p.ProjectId, p.ContractId, p.Name, p.ProjectNumber
                          }
                          into g
                          select new
                          {
                              g.Key.ProjectId,
                              g.Key.ContractId,
                              g.Key.Name,
                              g.Key.ProjectNumber,
                              Payable = g.Sum(x => x.Amount ?? 0)
                          })
            .Where(x => x.Payable > 0)
            .OrderByDescending(x => x.Payable)
            .Take(500)
            .ToList();

        var result = new List<ProjectFixture>();
        foreach (var c in candidates)
        {
            var paid = db.FinaHasPayables
                .Where(h => h.ProjectId == c.ProjectId)
                .Sum(h => h.Amount ?? 0);
            var remaining = c.Payable - paid;
            if (remaining < minRemaining) continue;

            result.Add(new ProjectFixture(c.ProjectId, c.ContractId, remaining,
                c.Name ?? "", c.ProjectNumber ?? ""));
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
        var institution = db.SysInstitutions.AsNoTracking()
            .OrderBy(i => i.InstitutionId).First();
        var account = db.BankAccounts.AsNoTracking()
            .OrderBy(a => a.AccountId).First();
        return (institution.InstitutionId, account.AccountId);
    }

    public static (short? PayWayId, short PayTypeId) PickDictionaries()
    {
        using var db = new SageLightDbContext();
        // 本地库当前没有 RealPayableWay 字典行（手工录入的付款方式下拉也是空的），
        // 因此付款方式按可选处理；付款方式校验由「无效 ID」用例覆盖。
        var payWay = db.SysDictionaries.AsNoTracking()
            .Where(d => d.TableName == "Fina_RealPayable" && d.Type == "RealPayableWay")
            .OrderBy(d => d.Sort)
            .Select(d => (short?)d.DictionaryId)
            .FirstOrDefault();
        var payType = db.SysDictionaries.AsNoTracking()
            .Where(d => d.TableName == "Fina_HasPayableType" && d.Type == "HasPayableType")
            .OrderBy(d => d.Sort)
            .Select(d => d.DictionaryId)
            .First();
        return (payWay, payType);
    }

    public static string WriteWorkbook(Action<ExcelPackage> fill)
    {
        ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
        var path = Path.Combine(Path.GetTempPath(), $"rp-import-{Guid.NewGuid():N}.xlsx");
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
        var ids = db.FinaRealPayables
            .Where(p => p.Title != null && p.Title.StartsWith(prefix))
            .Select(p => p.RealPayableId).ToList();
        if (ids.Count == 0) return;

        db.FinaHasPayables.RemoveRange(
            db.FinaHasPayables.Where(h => h.RealPayableId != null
                                          && ids.Contains(h.RealPayableId.Value)));
        db.FinaRealPayables.RemoveRange(
            db.FinaRealPayables.Where(p => ids.Contains(p.RealPayableId)));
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
