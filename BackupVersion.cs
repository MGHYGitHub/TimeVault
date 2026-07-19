namespace TimeVault;

public sealed class BackupVersion
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string TaskId { get; set; } = string.Empty;
    public string TaskName { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public string SnapshotPath { get; set; } = string.Empty;
    public int FileCount { get; set; }
    public int ChangedCount { get; set; }
    public bool IsDeleted { get; set; }
    public string RecyclePath { get; set; } = string.Empty;
    public DateTime? DeletedAt { get; set; }
    public string Summary => $"{CreatedAt:g}  ·  {TaskName}  ·  {FileCount} 个文件，新增或更新 {ChangedCount} 个";
    public string StateText => IsDeleted ? "已删除（可恢复）" : "可恢复";
}
