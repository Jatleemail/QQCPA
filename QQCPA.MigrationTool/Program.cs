using QQCPA.MigrationTool;

if (args.Length < 1) { PrintUsage(); return 1; }
var command = args[0].ToLowerInvariant();

string? source = null, conn = null, projectRoot = null, knowledgeRoot = null, legacyRoot = null, report = null;
for (var i = 1; i < args.Length; i++)
{
    var ok = i + 1 < args.Length;
    switch (args[i])
    {
        case "--source": if (!ok) return BadArg("--source"); source = args[++i]; break;
        case "--conn": if (!ok) return BadArg("--conn"); conn = args[++i]; break;
        case "--project-root": if (!ok) return BadArg("--project-root"); projectRoot = args[++i]; break;
        case "--knowledge-root": if (!ok) return BadArg("--knowledge-root"); knowledgeRoot = args[++i]; break;
        case "--legacy-root": if (!ok) return BadArg("--legacy-root"); legacyRoot = args[++i]; break;
        case "--report": if (!ok) return BadArg("--report"); report = args[++i]; break;
        default: Console.Error.WriteLine($"未知参数: {args[i]}"); return 1;
    }
}

source ??= @"C:\Work\Project\QQCPA\OldSageLightApplication\Upload";
conn ??= "Server=localhost;Database=sagelightdb;User Id=sa;Password=1qaz!QAZ;TrustServerCertificate=True";
projectRoot ??= @"C:\QQCPA_ProjectFiles";
knowledgeRoot ??= @"C:\QQCPA_Files";
legacyRoot ??= @"C:\QQCPA_LegacyFiles";
report ??= $"migration-{DateTime.Now:yyyyMMdd-HHmmss}.csv";

try
{
    var lookup = new ProjectLookup(conn);
    // UTF-8 with BOM：清单含中文路径，无 BOM 时 Excel/sqlcmd 会按本地代码页解码而乱码。
    using var log = new StreamWriter(report, append: false, new System.Text.UTF8Encoding(true));

    CopyOutcome outcome;
    switch (command)
    {
        case "migrate-project":
            outcome = ProjectMigrator.Run(source, projectRoot, lookup, log);
            break;
        case "migrate-knowledge":
            outcome = KnowledgeMigrator.Run(source, knowledgeRoot, log);
            var cons = KnowledgeConsistency.Check(KnowledgeConsistency.FetchRecords(conn), knowledgeRoot);
            Console.WriteLine($"知识库一致性：记录缺文件 {cons.RecordsMissingFile} 条，文件缺记录 {cons.FilesMissingRecord} 个（详见控制台与 CSV）");
            foreach (var m in cons.MissingFiles) log.WriteLine($"CONSISTENCY-RECORD-MISSING\t{m}");
            foreach (var u in cons.UnrecordedFiles) log.WriteLine($"CONSISTENCY-FILE-UNRECORDED\t{u}");
            break;   // 一致性只报告不改退出码
        case "migrate-legacy":
            outcome = LegacyMigrator.Run(source, legacyRoot, log);
            break;
        case "verify":
            var bad = Verifier.Run(source, projectRoot, knowledgeRoot, legacyRoot, lookup, log);
            Console.WriteLine(bad == 0 ? "校验通过：源文件全部已就位且等长" : $"校验失败：{bad} 个分支不一致（见 {report}）");
            return bad == 0 ? 0 : 1;
        default:
            PrintUsage();
            return 1;
    }

    Console.WriteLine($"完成：新拷 {outcome.Copied}，跳过 {outcome.Skipped}，失败 {outcome.Failed}。清单：{Path.GetFullPath(report)}");
    foreach (var f in outcome.Failures.Take(20))
        Console.Error.WriteLine("FAIL " + f);
    return outcome.Ok ? 0 : 2;
}
catch (Exception ex)   // Copier 枚举器异常在逐文件 try/catch 之外——命令级兜底
{
    Console.Error.WriteLine($"错误: {ex.Message}");
    return 3;
}

static void PrintUsage() => Console.Error.WriteLine(
    "用法: QQCPA.MigrationTool <migrate-project|migrate-knowledge|migrate-legacy|verify> " +
    "[--source 老Upload根] [--conn 连接串] [--project-root C:\\QQCPA_ProjectFiles] " +
    "[--knowledge-root C:\\QQCPA_Files] [--legacy-root C:\\QQCPA_LegacyFiles] [--report CSV路径]");
static int BadArg(string name) { Console.Error.WriteLine($"{name} 缺少值"); return 1; }
