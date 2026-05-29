using System;
using System.Collections.Generic;
using System.Linq;
using QQCPA.Data;
using QQCPA.Models;

namespace QQCPA.Helpers;

/// <summary>
/// 字典/渠道/用户 内存缓存，启动时一次性加载，供列表页面翻译编号为中文名称。
/// 使用方式：
///   单值字典：DictCache.Get(DictType.CustomerType, c.CustomerType)
///   单值渠道：DictCache.GetChannel(c.Channel)
///   逗号分隔：DictCache.GetNames(DictCache.Users, c.Sales)
/// </summary>
public static class DictCache
{
    private static Dictionary<(string Type, short Id), string> _dicts = new();
    private static Dictionary<int, string> _channels = new();

    /// <summary>
    /// 用户编号 → 姓名 的查找字典，公开供外部使用逗号分隔翻译。
    /// </summary>
    public static Dictionary<int, string> Users { get; private set; } = new();

    /// <summary>
    /// 加载全部缓存。在登录成功后调用一次。
    /// </summary>
    public static void Init()
    {
        using var db = new SageLightDbContext();

        _dicts = db.SysDictionaries
            .Where(d => d.Type != null)
            .Select(d => new { d.Type, d.DictionaryId, d.Name })
            .ToDictionary(d => (d.Type, d.DictionaryId), d => d.Name);

        _channels = db.CustChannels
            .Select(c => new { c.ChannelId, c.Name })
            .ToDictionary(c => c.ChannelId, c => c.Name);

        Users = db.SysUsers
            .Select(u => new { u.UserId, u.Name })
            .ToDictionary(u => u.UserId, u => u.Name);
    }

    /// <summary>
    /// 重新加载缓存（字典数据变更后调用）。
    /// </summary>
    public static void Reload() => Init();

    /// <summary>
    /// 根据字典类型和编号获取中文名称。
    /// </summary>
    public static string Get(string type, short id)
        => _dicts.TryGetValue((type, id), out var name) ? name : "";

    /// <summary>
    /// 根据字典类型和可空编号获取中文名称。
    /// </summary>
    public static string Get(string type, short? id)
        => id.HasValue ? Get(type, id.Value) : "";

    /// <summary>
    /// 根据渠道编号获取渠道名称。
    /// </summary>
    public static string GetChannel(int? channelId)
        => channelId.HasValue && _channels.TryGetValue(channelId.Value, out var name) ? name : "";

    /// <summary>
    /// 将逗号分隔的编号字符串翻译为逗号分隔的中文名称。
    /// 通用方法，传入任意 int→string 查找字典即可。
    /// </summary>
    public static string GetNames(Dictionary<int, string> source, string commaIds, string separator = "，")
    {
        if (string.IsNullOrEmpty(commaIds)) return "";
        return string.Join(separator,
            commaIds.Split(',', StringSplitOptions.RemoveEmptyEntries)
                    .Select(s => int.TryParse(s.Trim(), out var id) && source.TryGetValue(id, out var name) ? name : null)
                    .Where(n => n != null));
    }
}
