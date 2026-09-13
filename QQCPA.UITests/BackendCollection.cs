using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// 后端直测集合：不需要启动 QQCPA.exe，因此与 "QQCPA App" 集合用的不是同一个 fixture。
/// DisableParallelization = true 是关键：AppFixture 启动的应用进程同样以 liujw 登录并持有
/// ChatUploadManager，两个进程若同时处理同一个 Proj_UploadTask 行，会并发向同一个 .part
/// 追加分片并触发偏移冲突，导致上传用例随机失败。
/// </summary>
[CollectionDefinition("QQCPA Backend", DisableParallelization = true)]
public sealed class BackendCollection { }
