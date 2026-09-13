-- 项目群聊「文件夹上传任务」数据库结构（2026-09-13）
-- 对应 EF 模型 ProjUploadTask；并给 Proj_ChatMessage 加 FileCount（MessageType=2 文件夹消息用）。
-- 表/列不存在才创建或添加（幂等），列与模型 [Table]/[Column] 一致。
-- 物理外键有意省略：与 DB-first 惯例一致，本特性仅 INSERT/UPDATE/SELECT/DELETE、无级联依赖。

IF OBJECT_ID(N'dbo.Proj_UploadTask', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Proj_UploadTask (
        UploadTaskID INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        ProjectID    INT NOT NULL,              -- 即群组 GroupID
        SenderID     INT NOT NULL,              -- 发起人：只有本人能续传/暂停/取消
        FolderName   NVARCHAR(200) NOT NULL,    -- 相对路径前缀，如 AnimeProductionStudio
        SourcePath   NVARCHAR(500) NOT NULL,    -- 本地绝对路径（续传靠它重新枚举）
        Status       INT NOT NULL,              -- 0待传 1上传中 2暂停 3完成 4失败 5取消
        TotalFiles   INT NULL,
        TotalBytes   BIGINT NULL,
        DoneFiles    INT NULL,                  -- 由服务端文件存在性派生，不累加
        DoneBytes    BIGINT NULL,
        FailCount    INT NULL,                  -- 连续零进展轮数
        LastError    NVARCHAR(1000) NULL,
        CreateTime   DATETIME NOT NULL,
        UpdateTime   DATETIME NULL
    );
    CREATE NONCLUSTERED INDEX IX_Proj_UploadTask_Pending ON dbo.Proj_UploadTask (SenderID, Status);
END
GO

IF COL_LENGTH(N'dbo.Proj_ChatMessage', N'FileCount') IS NULL
    ALTER TABLE dbo.Proj_ChatMessage ADD FileCount INT NULL;   -- MessageType=2 文件夹消息的文件数
GO
