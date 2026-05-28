using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace QQCPA.Services;

public class MessageService
{
    private readonly SageLightDbContext _db;

    public MessageService(SageLightDbContext db) => _db = db;

    public void Send(int toUserId, string title, string module, string linkUrl)
    {
        _db.SysMessages.Add(new SysMessage
        {
            Title = title,
            ModuleId = module,
            UserId = toUserId,
            LinkUrl = linkUrl,
            CreateUserId = Session.CurrentUser?.UserId,
            CreateTime = DateTime.Now,
            ShowFlag = true,
            ReadFlag = false
        });
        _db.SaveChanges();
    }

    public void MarkAsRead(int messageId)
    {
        var msg = _db.SysMessages.Find(messageId);
        if (msg != null) { msg.ReadFlag = true; _db.SaveChanges(); }
    }

    public List<SysMessage> GetInbox(int userId) =>
        _db.SysMessages.Where(m => m.UserId == userId && m.ShowFlag == true)
            .OrderByDescending(m => m.CreateTime).ToList();

    public int GetUnreadCount(int userId) =>
        _db.SysMessages.Count(m => m.UserId == userId && m.ReadFlag == false && m.ShowFlag == true);

    public void Delete(int messageId)
    {
        var msg = _db.SysMessages.Find(messageId);
        if (msg != null) { msg.ShowFlag = false; _db.SaveChanges(); }
    }
}
