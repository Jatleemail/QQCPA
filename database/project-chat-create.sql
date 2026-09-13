-- 项目群聊 数据库结构（2026-08-29）
-- 对应 EF 模型 ProjGroupMember / ProjChatMessage / ProjMessageReadStatus
-- 表不存在才创建（幂等），列与模型 [Table]/[Column] 一致。
-- 物理外键有意省略：与 DB-first 惯例一致（EF 模型经 HasConstraintName 声明关系），本特性仅 INSERT/SELECT、无级联依赖。

IF OBJECT_ID(N'dbo.Proj_GroupMembers', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Proj_GroupMembers (
        GroupMemberID INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        ProjectID     INT NULL,          -- 实际即 GroupId
        UserID        INT NULL,
        IsEdit        BIT NULL,
        IsRead        BIT NULL,
        RoleID        INT NULL
    );
    CREATE NONCLUSTERED INDEX IX_Proj_GroupMembers_Project ON dbo.Proj_GroupMembers (ProjectID, UserID);
END
GO

IF OBJECT_ID(N'dbo.Proj_ChatMessage', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Proj_ChatMessage (
        MessageID      INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        GroupID        INT NULL,          -- 即 ProjectID
        SenderID       INT NULL,
        SenderName     NVARCHAR(50) NULL,
        ReceiverID     INT NULL,
        MessageContent NVARCHAR(MAX) NULL, -- 文本消息内容；文件消息为空
        MessageType    INT NULL,           -- 0=文本, 1=文件, 2=文件夹
        [DateTime]     DATETIME NULL,
        FileName       NVARCHAR(500) NULL, -- 文件消息：展示名
        FilePath       NVARCHAR(500) NULL, -- 文件消息：相对聊天文件根的相对路径
        FileSize       BIGINT NULL,        -- 文件大小（字节）
        FileCount      INT NULL,           -- MessageType=2 文件夹消息：文件数量
        IsRead         BIT NULL,
        IsDelivered    BIT NULL
    );
    CREATE NONCLUSTERED INDEX IX_Proj_ChatMessage_GroupID ON dbo.Proj_ChatMessage (GroupID, MessageID);
END
GO

IF OBJECT_ID(N'dbo.Proj_MessageReadStatus', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Proj_MessageReadStatus (
        MessageReadStatusID INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        MessageID           INT NULL,
        GroupID             INT NULL,
        UserID              INT NULL,
        ReadAtTime          DATETIME NULL
    );
    CREATE NONCLUSTERED INDEX IX_Proj_MessageReadStatus_Group ON dbo.Proj_MessageReadStatus (GroupID, UserID);
END
GO
