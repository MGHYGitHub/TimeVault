namespace TimeVault;

public sealed class LogEntry
{
    public DateTime OccurredAt { get; set; } = DateTime.Now;
    public string Level { get; set; } = "信息";
    public string Message { get; set; } = string.Empty;
    public string Details => $"{OccurredAt:g}  ·  {Level}  ·  {Message}";
}
