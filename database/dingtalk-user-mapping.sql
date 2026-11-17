-- 钉钉用户 ↔ 系统用户映射表（2026-11-17）
-- 对应 EF 模型 SysUserDingTalk；后续同步任务按 MatchType 区分自动匹配与人工绑定。
-- 表/索引不存在才创建（幂等）；物理外键有意省略：与 DB-first 惯例一致，本特性仅 INSERT/UPDATE/SELECT/DELETE。
-- UNIQUE(UserID)          ：一个系统用户最多绑定一个钉钉账号；
-- UNIQUE(DingTalkUserID)  ：一个钉钉账号最多绑定一个系统用户。

IF OBJECT_ID(N'dbo.sys_user_dingtalk', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.sys_user_dingtalk (
        DingTalkMapID  INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        UserID         INT NOT NULL,              -- 对应 Sys_User.UserID
        DingTalkUserID NVARCHAR(64) NOT NULL,     -- 钉钉通讯录 userid
        DingTalkName   NVARCHAR(50) NULL,         -- 钉钉姓名快照
        DingTalkDept   NVARCHAR(200) NULL,        -- 钉钉部门路径快照
        MatchType      NVARCHAR(10) NOT NULL,     -- auto=同步自动匹配 manual=人工绑定
        SyncTime       DATETIME NOT NULL,         -- 最近一次同步/绑定时间
        CreateTime     DATETIME NOT NULL,
        CONSTRAINT UQ_sys_user_dingtalk_UserID UNIQUE (UserID),
        CONSTRAINT UQ_sys_user_dingtalk_DingTalkUserID UNIQUE (DingTalkUserID)
    );
END
GO
