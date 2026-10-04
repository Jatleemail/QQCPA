namespace QQCPA.MigrationTool;

/// <summary>Upload\Knowledge\ → {知识库根}\Knowledge\ 原样拷贝（记录已在库，零 DB 改动）。</summary>
public static class KnowledgeMigrator
{
    public static CopyOutcome Run(string uploadRoot, string knowledgeRoot, TextWriter log) =>
        IdempotentCopier.CopyTree(
            Path.Combine(uploadRoot, "Knowledge"),
            Path.Combine(knowledgeRoot, "Knowledge"), log);
}
