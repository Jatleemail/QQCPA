-- 项目文件管理面板（spec 2026-09-16 §5.2）：Proj_UploadTask 加任务域列。
-- 0=聊天文件夹（完成时写 MessageType=2 消息） 1=文件管理文件夹（不写消息）。
-- 幂等：列不存在才添加；存量行经 DEFAULT(0) 归入聊天域，聊天行为不变。

IF COL_LENGTH(N'dbo.Proj_UploadTask', N'TaskType') IS NULL
    ALTER TABLE dbo.Proj_UploadTask ADD TaskType INT NOT NULL
        CONSTRAINT DF_Proj_UploadTask_TaskType DEFAULT(0);
GO
