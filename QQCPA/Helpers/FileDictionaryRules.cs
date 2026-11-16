using QQCPA.Models;
using System;

namespace QQCPA.Helpers;

/// <summary>知识库目录（Sys_FileDictionary）的读写规则，收在一处。
///
/// FileType 是唯一可靠的判据——这张表里没有 IsSystem / IsBuiltIn 之类标志位：
///   "ServiceSystem" = 业务字典，2006 年建；ProjectWindow 的「服务类型」(Level 2) 与
///                     「子服务类型」(Level 3 及其子节点) 下拉直接读它 → 用户不可删除。
///   "Folder"        = 用户在知识库里新建或上传文件夹时建的目录 → 可删。
///
/// 判据来自 2026-10-09 对库的实测：清理掉 2026-10-08 上传污染后，Sys_FileDictionary 共 143 行，
/// 其中 142 行 ServiceSystem（4 个一级业务大类 + 12 个服务类型 + 102 个子服务类型 + 21 行 Level
/// 为空但 ParentID 正常指向服务类型的老数据 + 3 行 Level 4）全部是 2006 年 uid=30 建的；
/// 剩下 1 行 Folder 是用户建的。
///
/// 与老系统的差异（有意为之）：老系统靠目录深度判定（FileManagement.xaml.cs 的 isSystemFolder，
/// 只锁路径最浅两级），会允许删掉「验资」「审计」这类服务类型；这里按 FileType 收紧，
/// 正是 2026-10-09 用户要求的「服务类型/子服务类型的初始值不能删除」。</summary>
public static class FileDictionaryRules
{
    /// <summary>业务字典（服务类型/子服务类型）的 FileType 值。</summary>
    public const string BusinessFileType = "ServiceSystem";

    /// <summary>用户目录的 FileType 值（FileDictionaryService.CreateFolder 写入的就是它）。</summary>
    public const string UserFolderFileType = "Folder";

    /// <summary>Sys_FileDictionary.Name 是 nvarchar(50)。注意 nvarchar 的 max_length 是**字节**，
    /// 50 字节 = 50 个字符（不带 _SC）。超了 SQL Server 会抛 8152「字符串或二进制数据将被截断」——
    /// File_Management.FileType 当初就是这么整批上传失败的（见 FileRecordText）。</summary>
    public const int NameMaxLength = 50;

    public static bool IsBusinessNode(SysFileDictionary node) =>
        string.Equals(node?.FileType, BusinessFileType, StringComparison.OrdinalIgnoreCase);

    public static bool IsUserFolder(SysFileDictionary node) =>
        string.Equals(node?.FileType, UserFolderFileType, StringComparison.OrdinalIgnoreCase);

    /// <summary>服务类型管理上线（go-live）的时间边界：此前（或 CreateTime 为空）的节点算初始字典数据。
    /// 初始数据的服务类型/子服务类型允许改名、排序，但不可删除（一级业务大类只读）。
    /// 注意这不是只认 2006 年：库里还有 2007~2014 年建的 26 行和 12 行 CreateTime 为空的初始节点，
    /// 它们同样是本功能上线前就存在的字典数据。边界取部署日而不是 2026-01-01：
    /// 否则部署前（如 2026 年中间）插入的业务节点会被判成新数据，从而可被删除。</summary>
    public static readonly DateTime LegacyServiceCutoff = new(2026, 11, 16);

    /// <summary>是否为受保护的初始业务节点（只读/不可删判据）。只判断，不改数据。</summary>
    public static bool IsLegacyBusinessNode(SysFileDictionary node) =>
        node != null && IsBusinessNode(node) &&
        (node.CreateTime == null || node.CreateTime < LegacyServiceCutoff);

    /// <summary>列表「类型」列的文字：让用户一眼看出哪些节点是业务字典、删不掉。
    /// 一级（鉴证业务…）不叫服务类型，别把业务大类混进 Level 2 的语义里。</summary>
    public static string ColumnTypeLabel(SysFileDictionary node)
    {
        if (node == null) return string.Empty;
        if (!IsBusinessNode(node)) return "文件夹";
        return (node.Level ?? 0) switch
        {
            1 => "业务大类",
            2 => "服务类型",
            _ => "子服务类型"
        };
    }
}
