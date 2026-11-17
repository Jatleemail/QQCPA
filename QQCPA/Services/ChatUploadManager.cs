using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace QQCPA.Services;

/// <summary>
/// 文件夹上传的**唯一**编排者：任务队列、全局串行执行、续传一轮算法、进度计算、生命周期落盘。
///
/// 三条不变量：
/// 1. 「哪些文件已完成」不落盘累加，每轮由服务端文件存在性派生（幂等、无状态漂移）。
/// 2. 群聊里只在**全部传完**时写一条 MessageType=2 消息；上传过程中不写任何消息。
/// 3. 同一时刻只有一个任务在跑（串行），因此进度与 _currentFileBytes 无需按任务区分。
///
/// 线程约定：任务表每次操作新建 SageLightDbContext（独立上下文，线程安全）并用 _dbGate 串行化；
/// 消息落库经 ChatService 的共享上下文，因此 marshal 回 UI 线程（无 Application 时内联，供后端直测）。
///
/// 写法约定：WithDb 有 Action 与 Func&lt;T&gt; 两个重载，**表达式体 lambda 会同时匹配两者产生 CS0121 歧义**。
/// 因此调用点一律写成带花括号的语句块：Action 版块内无 return，Func 版块内显式 return。
/// </summary>
public class ChatUploadManager : IDisposable
{
    /// <summary>登录扫描时由 MainWindow 调用的全局单例（随进程存活，不释放）。</summary>
    public static ChatUploadManager Instance { get; } = new();

    /// <summary>进度变化（含当前文件已传字节），参数为 taskId。</summary>
    public event Action<int>? ProgressChanged;

    /// <summary>状态 / 落盘计数变化，参数为 taskId。</summary>
    public event Action<int>? TaskStateChanged;

    private readonly ChatFileService _file;
    /// <summary>文件管理域的传输服务（路由 /api/projectfiles/*，独立存储根，spec 2026-09-16 §6/§7）。
    /// 与聊天域共用本 manager 的串行 worker / 暂停 / 续传 / 网络停靠，仅传输走向按任务域分流。</summary>
    private readonly ChatFileService _fileProject;
    private readonly ChatService _chat;
    private readonly object _dbGate = new();
    private readonly object _workerGate = new();
    private readonly SemaphoreSlim _wake = new(0, int.MaxValue);
    private readonly CancellationTokenSource _shutdown = new();
    /// <summary>协作式停止标记：Enqueue（复用）与 Task 7 的 Pause/Cancel 写入、worker 在文件边界读取/移除；
    /// 跨线程并发访问，故用并发容器而非 HashSet。</summary>
    private readonly ConcurrentDictionary<int, byte> _stopRequested = new();
    private Task? _worker;
    private long _currentFileBytes;
    private volatile bool _networkDown;
    private volatile bool _disposed;

    public ChatUploadManager(ChatFileService? fileService = null, ChatService? chatService = null,
        ChatFileService? projectFileService = null)
    {
        _file = fileService ?? new ChatFileService();
        _fileProject = projectFileService ?? new ChatFileService(null, "projectfiles");
        _chat = chatService ?? new ChatService();
        _chat.Reconnected += OnChatReconnected;
    }

    /// <summary>文件夹任务完成时的钉钉机器人提醒器。由生产入口（MainWindow_Loaded）注入；
    /// 测试构造的 Manager 保持 null，绝不发真实提醒。透传给内部 ChatService 的同名属性。</summary>
    public DingTalkNotifyService? DingTalkNotifier
    {
        get => _chat.DingTalkNotifier;
        set => _chat.DingTalkNotifier = value;
    }

    /// <summary>按任务域选传输服务：文件管理域走 /api/projectfiles/*（独立存储根），聊天域走 /api/chat/*。</summary>
    private ChatFileService SvcFor(ProjUploadTask task) =>
        (UploadTaskDomain)task.TaskType == UploadTaskDomain.ProjectFiles ? _fileProject : _file;

    // ---------- 队列 ----------

    /// <summary>把文件夹排进上传队列。去重键 (ProjectID, SenderID, FolderName, TaskType)：已有同键非终态任务则复用。
    /// targetPrefix：文件管理域上传到当前浏览目录时传入（如 "2026底稿"），服务端前缀 = targetPrefix/文件夹名；
    /// 聊天域恒为 null（消息 FilePath = 文件夹名，历史行为不变）。spec 2026-09-16 §4/§7。</summary>
    public int Enqueue(int projectId, string sourcePath,
        UploadTaskDomain domain = UploadTaskDomain.Chat, string? targetPrefix = null)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(ChatUploadManager));
        if (projectId <= 0) throw new ArgumentException("projectId 无效", nameof(projectId));
        var userId = Session.CurrentUser?.UserId ?? throw new InvalidOperationException("未登录");
        var full = Path.GetFullPath(sourcePath).TrimEnd('\\', '/');
        if (!Directory.Exists(full)) throw new DirectoryNotFoundException("文件夹不存在: " + full);
        var folderName = Path.GetFileName(full);
        if (!string.IsNullOrEmpty(targetPrefix))
        {
            folderName = targetPrefix.Replace('\\', '/').Trim('/') + "/" + folderName;
            if (folderName.Length > 200)
                throw new ArgumentException("目标路径过长（FolderName 列上限 200）", nameof(targetPrefix));
        }

        var taskId = WithDb(db =>
        {
            var existing = db.ProjUploadTasks
                .Where(t => t.ProjectId == projectId && t.SenderId == userId && t.FolderName == folderName
                            && t.TaskType == (int)domain
                            && t.Status != (int)UploadTaskStatus.Completed
                            && t.Status != (int)UploadTaskStatus.Failed
                            && t.Status != (int)UploadTaskStatus.Canceled)
                .OrderBy(t => t.UploadTaskId)
                .FirstOrDefault();
            if (existing is not null)
            {
                existing.Status = (int)UploadTaskStatus.Pending;
                existing.UpdateTime = DateTime.Now;
                db.SaveChanges();
                _stopRequested.TryRemove(existing.UploadTaskId, out _);
                return existing.UploadTaskId;
            }

            var t = new ProjUploadTask
            {
                ProjectId = projectId,
                SenderId = userId,
                FolderName = folderName,
                SourcePath = full,
                Status = (int)UploadTaskStatus.Pending,
                TaskType = (int)domain,
                FailCount = 0,
                CreateTime = DateTime.Now,
                UpdateTime = DateTime.Now
            };
            db.ProjUploadTasks.Add(t);
            db.SaveChanges();
            return t.UploadTaskId;
        });

        EnsureWorker();
        _wake.Release();
        TaskStateChanged?.Invoke(taskId);
        return taskId;
    }

    public UploadTaskSnapshot? GetSnapshot(int taskId)
    {
        var row = WithDb(db =>
        {
            return db.ProjUploadTasks.AsNoTracking().FirstOrDefault(t => t.UploadTaskId == taskId);
        });
        return row is null ? null : SnapshotOf(row);
    }

    /// <summary>本项目下**当前用户发起**的任务快照，按「谁更该被看到」排序，同级内按 TaskId 升序
    /// （Uploading → Paused/Pending → Failed）。按 SenderId 过滤是「进度条仅上传者可见」（spec §2）
    /// 的唯一执行点：别人的文件夹名、文件数与进度不得进入本会话的 UI。未登录时返回空表。
    ///
    /// 排序不是「按 TaskId 先后」而是**按需要关注的程度**：Failed 必须排在暂停/待传之后。
    /// 否则一条陈旧的失败任务（id 更小）会挡住之后新建的任务——面板会一直显示旧任务的失败文案、
    /// 按钮也接在旧任务上，新任务的进度（含「网络中断，等待恢复…」）要等用户先处理掉旧任务才可见。
    /// 面板用 FirstOrDefault(需要 UI 的状态) 取第一条，故这里的顺序就是「先给用户看哪一条」。</summary>
    public IReadOnlyList<UploadTaskSnapshot> GetTasksFor(int projectId, UploadTaskDomain domain = UploadTaskDomain.Chat)
    {
        var userId = Session.CurrentUser?.UserId;
        if (userId is null or <= 0) return Array.Empty<UploadTaskSnapshot>();

        var rows = WithDb(db =>
        {
            return db.ProjUploadTasks.AsNoTracking()
                .Where(t => t.ProjectId == projectId && t.SenderId == userId && t.TaskType == (int)domain)
                .OrderBy(t => t.Status == (int)UploadTaskStatus.Uploading ? 0
                            : t.Status == (int)UploadTaskStatus.Paused || t.Status == (int)UploadTaskStatus.Pending ? 1
                            : 2)
                .ThenBy(t => t.UploadTaskId)
                .ToList();
        });
        return rows.Select(SnapshotOf).ToList();
    }

    private UploadTaskSnapshot SnapshotOf(ProjUploadTask t)
    {
        var status = (UploadTaskStatus)t.Status;
        var totalBytes = t.TotalBytes ?? 0;
        var doneBytes = t.DoneBytes ?? 0;
        var inFlight = status == UploadTaskStatus.Uploading ? Interlocked.Read(ref _currentFileBytes) : 0;
        var percent = totalBytes > 0 ? Math.Clamp((doneBytes + inFlight) / (double)totalBytes, 0, 1) : 0;
        return new UploadTaskSnapshot(t.UploadTaskId, t.ProjectId, t.SenderId, t.FolderName, t.SourcePath, status,
            t.TotalFiles ?? 0, totalBytes, t.DoneFiles ?? 0, doneBytes, percent, t.LastError,
            _networkDown && status == UploadTaskStatus.Pending, (UploadTaskDomain)t.TaskType);
    }

    // ---------- worker ----------

    private void EnsureWorker()
    {
        if (_disposed || _worker is not null) return;
        lock (_workerGate)
        {
            if (_disposed || _worker is not null) return;
            _ = _chat.ConnectAsync();
            _worker = Task.Run(() => WorkerLoopAsync(_shutdown.Token));
        }
    }

    /// <summary>停止 worker。应用里的单例随进程存活、无需释放；测试必须释放，
    /// 否则每个用例留下的 worker 会继续轮询数据库并抢走后续用例创建的任务。</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _shutdown.Cancel();   // 取消信号本身就会让 _wake.WaitAsync(timeout, ct) 抛出并退出
        _wake.Release();      // 兜底唤醒
    }

    /// <summary>只有一个 worker：串行执行保证同一时刻只跑一个任务（避免带宽争抢，进度展示简单）。</summary>
    private async Task WorkerLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var taskId = TakeNextPending();
            if (taskId == 0)
            {
                var signaled = false;
                try { signaled = await _wake.WaitAsync(TimeSpan.FromSeconds(30), ct); }
                catch (OperationCanceledException) { return; }
                // 30 秒兜底：既覆盖「别处改库产生的待传任务」，也是离线状态的重试节拍
                if (!signaled) _networkDown = false;
                continue;
            }

            try { await RunPassAsync(taskId, ct); }
            catch (Exception ex) { Fail(taskId, "未预期错误: " + ex.Message); }
        }
    }

    private int TakeNextPending()
    {
        if (_networkDown) return 0;
        var userId = Session.CurrentUser?.UserId;
        if (userId is null or <= 0) return 0;
        return WithDb(db =>
        {
            return db.ProjUploadTasks.AsNoTracking()
                .Where(t => t.SenderId == userId && t.Status == (int)UploadTaskStatus.Pending)
                .OrderBy(t => t.UploadTaskId)
                .Select(t => t.UploadTaskId)
                .FirstOrDefault();
        });
    }

    // ---------- 续传一轮 ----------

    private sealed record LocalFile(string FullPath, string Rel, long Size);

    private static List<LocalFile> EnumerateLocal(string folderPath) =>
        Directory.EnumerateFiles(folderPath, "*", SearchOption.AllDirectories)
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .Select(f => new LocalFile(f, Path.GetRelativePath(folderPath, f).Replace('\\', '/'), new FileInfo(f).Length))
            .ToList();

    private async Task RunPassAsync(int taskId, CancellationToken ct)
    {
        var task = WithDb(db =>
        {
            return db.ProjUploadTasks.AsNoTracking().FirstOrDefault(t => t.UploadTaskId == taskId);
        });
        if (task is null || task.Status != (int)UploadTaskStatus.Pending) return;

        // 1) 校验源文件夹
        if (!Directory.Exists(task.SourcePath)) { Fail(taskId, "源文件夹不存在或被移动: " + task.SourcePath); return; }
        var local = EnumerateLocal(task.SourcePath);
        if (local.Count == 0) { Fail(taskId, "源文件夹为空"); return; }

        // 条件更新：状态已不是「待传」（用户在窗口期按了暂停/取消）就不要抢
        if (!TryMarkUploading(taskId)) return;

        using var progressDb = new SageLightDbContext();
        var row = progressDb.ProjUploadTasks.First(t => t.UploadTaskId == taskId);
        Interlocked.Exchange(ref _currentFileBytes, 0);
        ProgressChanged?.Invoke(taskId);

        void SaveProgress(int doneFiles, long doneBytes)
        {
            row.TotalFiles = local.Count;
            row.TotalBytes = local.Sum(f => f.Size);
            row.DoneFiles = doneFiles;
            row.DoneBytes = doneBytes;
            row.UpdateTime = DateTime.Now;
            progressDb.SaveChanges();
        }

        var totalBytes = local.Sum(f => f.Size);
        var paths = local.Select(f => task.FolderName + "/" + f.Rel).ToList();

        // 3) 批量存在性：分块问服务端哪些已存在（续传真相源）。
        // 服务端拒绝单次超过 20000 个路径的请求（HTTP 400，见 QQCPA.FileServer/Program.cs），
        // 故按 5000 一批分块查询再合并，避免大文件夹整单失败；小文件夹仍等价于单次调用。
        var existingSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var invalidList = new List<string>();
        try
        {
            for (var i = 0; i < paths.Count; i += 5000)
            {
                var batch = paths.Skip(i).Take(5000).ToList();
                var part = await SvcFor(task).GetExistingAsync(task.ProjectId, batch, ct);
                existingSet.UnionWith(part.Existing);
                invalidList.AddRange(part.Invalid);
            }
        }
        catch (Exception ex) when (IsNetworkError(ex, ct))
        {
            ParkForNetwork(taskId);
            return;
        }
        catch (Exception ex)
        {
            Fail(taskId, "查询服务端文件失败: " + ex.Message);
            return;
        }
        var exists = new ChatUploadExistsResult(existingSet, invalidList);

        // 4) doneFiles/doneBytes 由存在性派生（不累加）：用户中途往源文件夹加过文件也能正确收敛
        var doneFiles = local.Count(f => exists.Existing.Contains(task.FolderName + "/" + f.Rel));
        var doneBytes = local.Where(f => exists.Existing.Contains(task.FolderName + "/" + f.Rel)).Sum(f => f.Size);
        SaveProgress(doneFiles, doneBytes);
        TaskStateChanged?.Invoke(taskId);

        var pending = local.Where(f => !exists.Existing.Contains(task.FolderName + "/" + f.Rel)).ToList();
        var failures = new List<string>(exists.Invalid);   // 服务端拒绝的非法路径直接算本轮失败
        var startDone = doneFiles;

        foreach (var f in pending)
        {
            // 协作式退出：暂停/取消由控制面先写状态与内存标记，这里在文件边界收手。
            // 收手路径必须留下**确定**状态：控制面是「先立内存标记、再条件改状态」，标记可能比状态早到；
            // 也可能已经落库。因此这里只在任务仍是「上传中」时兜底改回「待传」，绝不覆盖用户的
            // Paused/Canceled，也绝不静默返回——静默返回会把任务留在「上传中」且没有 worker 接手
            // （旧代码正是如此：停靠路径把状态改回待传、标记却留在内存里，下一轮一进循环就消费掉
            // 标记并直接 return，面板永久冻结在 <n>/<N> 个文件上）。
            if (_stopRequested.ContainsKey(taskId))
            {
                _stopRequested.TryRemove(taskId, out _);
                Interlocked.Exchange(ref _currentFileBytes, 0);
                SaveProgress(doneFiles, doneBytes);
                TrySetStatus(taskId, UploadTaskStatus.Uploading, UploadTaskStatus.Pending);
                return;
            }

            var relPath = task.FolderName + "/" + f.Rel;
            var size = f.Size;
            try
            {
                await SvcFor(task).UploadFileAsync(task.ProjectId, relPath, f.FullPath,
                    new SyncProgress<double>(frac =>
                    {
                        Interlocked.Exchange(ref _currentFileBytes, (long)(frac * size));
                        ProgressChanged?.Invoke(taskId);
                    }), ct);
                doneFiles++;
                doneBytes += size;
                SaveProgress(doneFiles, doneBytes);   // 每完成一个文件落一次盘
                Interlocked.Exchange(ref _currentFileBytes, 0);
                ProgressChanged?.Invoke(taskId);
            }
            catch (Exception ex) when (IsNetworkError(ex, ct))
            {
                // 网络类：立刻中止本轮，任务回待传并进入离线停靠，已完成的进度已落盘
                Interlocked.Exchange(ref _currentFileBytes, 0);
                SaveProgress(doneFiles, doneBytes);
                ParkForNetwork(taskId);
                return;
            }
            catch (Exception ex)
            {
                // fail-forward：一个坏文件不卡死整个文件夹
                failures.Add(relPath + " -> " + ex.Message);
            }
        }

        Interlocked.Exchange(ref _currentFileBytes, 0);
        SaveProgress(doneFiles, doneBytes);

        // 7) 收尾
        if (failures.Count == 0)
        {
            // pending.Count = 本轮真正新上传的文件数（failures==0 时 pending 全部成功）。
            // 收尾提醒只看它，不看 totalFiles：全部「已存在跳过」的重拖文件夹不发提醒。
            await FinishAsync(task, local.Count, totalBytes, pending.Count);
            return;
        }

        if (doneFiles > startDone)
        {
            // 有失败但有进展：清零连续零进展计数，回待传，worker 立刻排下一轮。
            // 同样走条件更新（见 BackToPending）：用户在最后几个文件期间按下的暂停/取消不得被这一支覆盖。
            SetFailCount(taskId, 0);
            BackToPending(taskId);
        }
        else
        {
            var failCount = BumpFailCount(taskId);
            if (failCount >= 3)
                Fail(taskId, $"连续 {failCount} 轮零进展，失败文件示例：{string.Join("; ", failures.Take(5))}");
            else
                BackToPending(taskId);
        }
    }

    /// <summary>全部传完：聊天域写唯一一条 MessageType=2 消息 → 广播；文件管理域不写任何消息（spec §7）。
    /// 两个域都发一条钉钉提醒（一次任务完成 = 一条提醒，不是每个文件一条）；
    /// 但仅当本轮**确实新上传**了文件（newFilesUploaded &gt; 0）才发——全部命中「已存在跳过」不发。</summary>
    private async Task FinishAsync(ProjUploadTask task, int totalFiles, long totalBytes, int newFilesUploaded)
    {
        if ((UploadTaskDomain)task.TaskType == UploadTaskDomain.Chat)
        {
            await OnUiAsync(async () =>
            {
                if (!_chat.FolderMessageExists(task.ProjectId, task.FolderName))
                {
                    var msg = await _chat.AddFolderMessageAsync(task.ProjectId, task.FolderName, task.FolderName,
                        totalBytes, totalFiles);
                    await _chat.NotifyNewMessageAsync(task.ProjectId, msg.MessageId);
                }
            });
        }
        SetFailCount(task.UploadTaskId, 0);
        SetStatus(task.UploadTaskId, UploadTaskStatus.Completed);

        if (newFilesUploaded > 0)
        {
            var domain = (UploadTaskDomain)task.TaskType;
            _ = _chat.DingTalkNotifier?.NotifyFolderAsync(
                task.ProjectId, task.SenderId, task.FolderName, totalFiles, domain);
        }
    }

    /// <summary>直测缝：执行一次与 worker 完全相同的「文件夹收尾」路径（聊天域写消息、
    /// 两域发提醒、置完成），不启动 worker、不要求任务行存在。
    /// newFilesUploaded 与 worker 传入的 pending.Count 同义：本轮真正新上传的文件数。
    /// 本仓没有 InternalsVisibleTo，故为 public（与其它 *ForTest 缝一致）。生产不使用。</summary>
    public Task FinishTaskForTestAsync(
        ProjUploadTask task, int totalFiles, int newFilesUploaded, long totalBytes = 0)
        => FinishAsync(task, totalFiles, totalBytes, newFilesUploaded);

    // ---------- 状态写库 ----------

    /// <summary>0 待传 → 1 上传中，条件更新；返回 false 表示状态已被别处改掉（暂停/取消）。</summary>
    private bool TryMarkUploading(int taskId)
    {
        return WithDb(db =>
        {
            return db.ProjUploadTasks
                .Where(t => t.UploadTaskId == taskId && t.Status == (int)UploadTaskStatus.Pending)
                .ExecuteUpdate(s => s.SetProperty(t => t.Status, (int)UploadTaskStatus.Uploading)
                                     .SetProperty(t => t.UpdateTime, DateTime.Now)) > 0;
        });
    }

    private void SetStatus(int taskId, UploadTaskStatus status, string? error = null)
    {
        WithDb(db =>
        {
            var t = db.ProjUploadTasks.FirstOrDefault(x => x.UploadTaskId == taskId);
            if (t is null) return;
            t.Status = (int)status;
            t.LastError = error;
            t.UpdateTime = DateTime.Now;
            db.SaveChanges();
        });
        TaskStateChanged?.Invoke(taskId);
    }

    private void SetFailCount(int taskId, int value)
    {
        WithDb(db =>
        {
            db.ProjUploadTasks
                .Where(t => t.UploadTaskId == taskId)
                .ExecuteUpdate(s => s.SetProperty(t => t.FailCount, value));
        });
    }

    private int BumpFailCount(int taskId)
    {
        var row = WithDb(db =>
        {
            return db.ProjUploadTasks.First(t => t.UploadTaskId == taskId);
        });
        var next = (row.FailCount ?? 0) + 1;
        SetFailCount(taskId, next);
        return next;
    }

    private void Fail(int taskId, string error)
    {
        Interlocked.Exchange(ref _currentFileBytes, 0);
        _stopRequested.TryRemove(taskId, out _);
        SetStatus(taskId, UploadTaskStatus.Failed, error);
    }

    /// <summary>把任务放回「待传」。**只在任务仍处于「上传中」时生效**：用户已按下的暂停/取消
    /// 优先级高于管理器的恢复路径，绝不能被覆盖回「待传」——否则恢复后 worker 会重新取走这条已被
    /// 用户暂停/取消的任务（暂停被丢弃；取消则会把用户取消掉的文件夹消息写出去，违反 spec §10）。
    /// 同时清掉内存里的停止标记：该标记是**一次性**的，若跟着任务进入下一轮，下一轮一进文件循环
    /// 就会消费它并直接返回，把任务留在「上传中」且没有 worker 接手（面板永久冻结）。</summary>
    private void BackToPending(int taskId)
    {
        _stopRequested.TryRemove(taskId, out _);
        TrySetStatus(taskId, UploadTaskStatus.Uploading, UploadTaskStatus.Pending);
        _wake.Release();
    }

    /// <summary>服务端不可用：任务回待传并让 worker 停靠，等 OnNetworkRecoveredAsync 或 30 秒兜底。
    /// 不停靠的话 worker 会在下一轮立刻再次失败，形成打服务端的紧循环。</summary>
    private void ParkForNetwork(int taskId)
    {
        _networkDown = true;
        BackToPending(taskId);
    }

    // ---------- 控制面 ----------

    /// <summary>登录后的全局扫描：把上次进程被杀留下的「1 上传中」孤儿任务重置为「0 待传」并唤醒 worker。
    /// 在 MainWindow_Loaded 调用 —— 登录成功即 new MainWindow()/Show()，这是当前会话已就绪的最早稳定点。</summary>
    public Task ScanAndResumeAsync()
    {
        EnsureWorker();
        var userId = Session.CurrentUser?.UserId;
        if (userId is null or <= 0) return Task.CompletedTask;

        WithDb(db =>
        {
            db.ProjUploadTasks
                .Where(t => t.SenderId == userId && t.Status == (int)UploadTaskStatus.Uploading)
                .ExecuteUpdate(s => s.SetProperty(t => t.Status, (int)UploadTaskStatus.Pending)
                                     .SetProperty(t => t.LastError, (string?)null)
                                     .SetProperty(t => t.UpdateTime, DateTime.Now));
        });

        _wake.Release();
        return Task.CompletedTask;
    }

    /// <summary>用户主动暂停：永不自动恢复。已传文件保留在服务端，续传时靠存在性跳过。
    /// 非发起人调用为静默空操作（spec §3.2：只有发起人本人）。
    /// 状态一律走**条件更新**（先按「上传中」、再按「待传」）：worker 可能在窗口期把任务收尾成
    /// 完成/失败/取消，无条件写会把这些状态覆盖掉。两个条件都不成立说明状态已被并发改写，此时
    /// 一并撤回内存标记，避免它被下一轮消费后把任务钉死在「上传中」。</summary>
    public void Pause(int taskId)
    {
        if (!OwnedByCurrentUser(taskId)) return;
        var status = CurrentStatus(taskId);
        if (status is not (UploadTaskStatus.Pending or UploadTaskStatus.Uploading)) return;
        _stopRequested.TryAdd(taskId, 0);   // 先立内存标记，避免边界检查错过
        var ok = TrySetStatus(taskId, UploadTaskStatus.Uploading, UploadTaskStatus.Paused)
              || TrySetStatus(taskId, UploadTaskStatus.Pending, UploadTaskStatus.Paused);
        if (!ok) _stopRequested.TryRemove(taskId, out _);
        TaskStateChanged?.Invoke(taskId);
    }

    /// <summary>暂停 → 待传并立刻唤醒 worker。非发起人调用为静默空操作。</summary>
    public void Resume(int taskId)
    {
        if (!OwnedByCurrentUser(taskId)) return;
        _stopRequested.TryRemove(taskId, out _);
        if (!TrySetStatus(taskId, UploadTaskStatus.Paused, UploadTaskStatus.Pending)) return;
        _wake.Release();
        TaskStateChanged?.Invoke(taskId);
    }

    /// <summary>失败 → 待传，并清零连续零进展计数。非发起人调用为静默空操作。</summary>
    public void Retry(int taskId)
    {
        if (!OwnedByCurrentUser(taskId)) return;
        _stopRequested.TryRemove(taskId, out _);
        if (!TrySetStatus(taskId, UploadTaskStatus.Failed, UploadTaskStatus.Pending)) return;
        SetFailCount(taskId, 0);
        _wake.Release();
        TaskStateChanged?.Invoke(taskId);
    }

    /// <summary>待传/上传中/暂停/失败 → 取消。不产生文件夹消息；已上传到服务端的正式文件保留（不删）。
    /// 失败态也允许取消：面板的失败态同时给出「重试」与「取消」，取消必须真实生效而非空操作。
    /// 已完成/已取消不重复处理；非发起人调用为静默空操作（spec §3.2）。</summary>
    public void Cancel(int taskId)
    {
        if (!OwnedByCurrentUser(taskId)) return;
        var status = CurrentStatus(taskId);
        if (status is null or UploadTaskStatus.Completed or UploadTaskStatus.Canceled) return;
        _stopRequested.TryAdd(taskId, 0);
        // 与**每一个**非终态做条件更新：无条件写会把 worker 刚写下的终态覆盖掉；只认一个期望值
        // 又会漏掉窗口期内的状态迁移（待传 ↔ 上传中、暂停等）。与 Pause 同理，全部失败说明状态
        // 已被并发改为完成/取消，此时撤回内存标记。
        var ok = TrySetStatus(taskId, UploadTaskStatus.Uploading, UploadTaskStatus.Canceled)
              || TrySetStatus(taskId, UploadTaskStatus.Pending, UploadTaskStatus.Canceled)
              || TrySetStatus(taskId, UploadTaskStatus.Paused, UploadTaskStatus.Canceled)
              || TrySetStatus(taskId, UploadTaskStatus.Failed, UploadTaskStatus.Canceled);
        if (!ok) _stopRequested.TryRemove(taskId, out _);
        TaskStateChanged?.Invoke(taskId);
    }

    /// <summary>控制面归属校验：只有任务发起人本人能暂停/继续/重试/取消（spec §2 仅上传者可见、
    /// §3.2 只有发起人本人）。返回 false 的调用方一律静默返回、不改任何状态。</summary>
    private bool OwnedByCurrentUser(int taskId)
    {
        var userId = Session.CurrentUser?.UserId;
        if (userId is null or <= 0) return false;
        var senderId = WithDb(db =>
        {
            return db.ProjUploadTasks.AsNoTracking()
                .Where(t => t.UploadTaskId == taskId)
                .Select(t => (int?)t.SenderId)
                .FirstOrDefault();
        });
        return senderId == userId;
    }

    /// <summary>任务不存在时返回 null。投影成 int 再在内存里转枚举：EF 不保证能翻译枚举转换。</summary>
    private UploadTaskStatus? CurrentStatus(int taskId)
    {
        var raw = WithDb(db =>
        {
            return db.ProjUploadTasks.AsNoTracking()
                .Where(t => t.UploadTaskId == taskId)
                .Select(t => (int?)t.Status)
                .FirstOrDefault();
        });
        return raw is null ? null : (UploadTaskStatus)raw.Value;
    }

    /// <summary>只有当前状态等于 expected 才改（避免与 worker 的边界收手互相覆盖）。</summary>
    private bool TrySetStatus(int taskId, UploadTaskStatus expected, UploadTaskStatus next)
    {
        return WithDb(db =>
        {
            return db.ProjUploadTasks
                .Where(t => t.UploadTaskId == taskId && t.Status == (int)expected)
                .ExecuteUpdate(s => s.SetProperty(t => t.Status, (int)next)
                                     .SetProperty(t => t.UpdateTime, DateTime.Now)) > 0;
        });
    }

    private void OnChatReconnected() => _ = OnNetworkRecoveredAsync();

    /// <summary>网络恢复信号（ChatService.Reconnected → 这里）：解除离线停靠并立刻唤醒 worker。
    /// 先 EnsureWorker：新接管任务的 Manager 可能从未 Enqueue，worker 尚未启动。</summary>
    public Task OnNetworkRecoveredAsync()
    {
        EnsureWorker();
        _networkDown = false;
        _wake.Release();
        return Task.CompletedTask;
    }

    /// <summary>网络类异常 = 传输层失败或 HttpClient 超时。**不能**把 IOException 归进来：
    /// ChatFileService.PostChunkAsync 对分片偏移冲突（HTTP 409）抛的就是 IOException，
    /// 那是数据状态冲突，应记为单文件失败（fail-forward），而不是整个任务停靠重试。
    /// 同理 HttpRequestException 必须限定 StatusCode == null（真传输失败，如拒绝连接）；
    /// EnsureSuccessStatusCode 对 4xx/5xx 抛的 HttpRequestException 带非空 StatusCode，
    /// 属服务端错误，应 fail-forward 而非无限停靠。</summary>
    private static bool IsNetworkError(Exception ex, CancellationToken ct) =>
        !ct.IsCancellationRequested && (ex is HttpRequestException { StatusCode: null } || ex is TaskCanceledException);

    // ---------- 基础设施 ----------

    /// <summary>任务表访问：每次新开上下文（无共享状态、线程安全），_dbGate 串行化并发的短写入。</summary>
    private void WithDb(Action<SageLightDbContext> work)
    {
        lock (_dbGate)
        {
            using var db = new SageLightDbContext();
            work(db);
        }
    }

    private T WithDb<T>(Func<SageLightDbContext, T> work)
    {
        lock (_dbGate)
        {
            using var db = new SageLightDbContext();
            return work(db);
        }
    }

    /// <summary>ChatService 持有长生命周期 DbContext，按仓库约定 marshal 回 UI 线程；
    /// 后端直测进程没有 WPF Application（Application.Current == null），此时内联执行。</summary>
    private static async Task OnUiAsync(Func<Task> work)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess()) { await work(); return; }
        await await dispatcher.InvokeAsync(work);
    }

    /// <summary>同步回调的 IProgress：默认的 Progress&lt;T&gt; 会 post 到线程池，
    /// 使状态更新脱离 worker 线程；这里保持同步，状态更新留在 worker 线程上。</summary>
    private sealed class SyncProgress<T> : IProgress<T>
    {
        private readonly Action<T> _handler;
        public SyncProgress(Action<T> handler) => _handler = handler;
        public void Report(T value) => _handler(value);
    }
}
