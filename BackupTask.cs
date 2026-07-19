namespace TimeVault;

public sealed class BackupTask
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string StorageFolder { get; set; } = string.Empty;
    public string Name { get; set; } = "新备份任务";
    public string SourcePath { get; set; } = string.Empty;
    public bool SourceIsFile { get; set; }
    public string DestinationPath { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;
    public BackupSchedule Schedule { get; set; } = BackupSchedule.Manual;
    public int IntervalMinutes { get; set; } = 30;
    public int IntervalHours { get; set; } = 1;
    public int IntervalDays { get; set; } = 1;
    public string FixedBackupTime { get; set; } = "09:00";
    public bool VerifyIntegrity { get; set; }
    public int RetryCount { get; set; } = 3;
    public int MaxParallelTransfers { get; set; } = 4;
    public bool ReuseUnchangedFiles { get; set; } = true;
    public bool ArchiveEnabled { get; set; }
    public ArchiveCompressionProfile ArchiveCompression { get; set; } = ArchiveCompressionProfile.Balanced;
    public BackupMode Mode { get; set; } = BackupMode.Snapshots;
    public bool AutoCleanupEnabled { get; set; } = true;
    public int DeleteAfterDays { get; set; } = 30;
    public int StorageLimitGb { get; set; } = 0;
    public int CleanupIntervalHours { get; set; } = 24;
    public DateTime? LastCleanupAt { get; set; }
    public int RetentionCount { get; set; } = 10;
    public DateTime? LastBackupAt { get; set; }
    public string StatusText => LastBackupAt is null ? "尚未执行备份" : $"上次备份 {LastBackupAt:g}";
    public string ScheduleText => Schedule switch { BackupSchedule.Minutes => $"每 {IntervalMinutes} 分钟", BackupSchedule.CustomHours => $"每 {IntervalHours} 小时", BackupSchedule.CustomDays => $"每 {IntervalDays} 天", BackupSchedule.DailyAtTime => $"每天 {FixedBackupTime}", BackupSchedule.EveryDaysAtTime => $"每 {IntervalDays} 天 {FixedBackupTime}", _ => "手动" };
    public string ModeText => Mode switch { BackupMode.Mirror => "镜像同步（覆盖目标）", BackupMode.Incremental => "增量备份", BackupMode.Differential => "差异同步", _ => $"保留最近 {RetentionCount} 个完整版本" };
    public string SourceTypeText => SourceIsFile ? "单个文件" : "整个文件夹";
}

public enum BackupSchedule { Manual, Minutes, CustomHours, CustomDays, DailyAtTime, EveryDaysAtTime }
public enum BackupMode { Snapshots, Mirror, Incremental, Differential }
public enum ArchiveCompressionProfile { Fast, Balanced, Maximum }
