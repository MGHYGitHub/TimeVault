using System.Text.Json;
using System.IO;
using System.Security.Cryptography;

namespace TimeVault;

public sealed class DataStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    private readonly string _dataPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TimeVault", "data.json");
    private string _masterPasswordHash = string.Empty;
    private string _masterPasswordSalt = string.Empty;

    public AppData Load()
    {
        try
        {
            if (!File.Exists(_dataPath)) return new AppData();
            var data = JsonSerializer.Deserialize<AppData>(File.ReadAllText(_dataPath), Options) ?? new AppData();
            _masterPasswordHash = data.MasterPasswordHash; _masterPasswordSalt = data.MasterPasswordSalt;
            return data;
        }
        catch { return new AppData(); }
    }

    public void Save(IEnumerable<BackupTask> tasks, IEnumerable<BackupVersion> versions, IEnumerable<LogEntry> logs, string globalBackupRoot)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_dataPath)!);
        File.WriteAllText(_dataPath, JsonSerializer.Serialize(new AppData { Tasks = tasks.ToList(), Versions = versions.OrderByDescending(x => x.CreatedAt).ToList(), Logs = logs.OrderByDescending(x => x.OccurredAt).Take(1000).ToList(), GlobalBackupRoot = globalBackupRoot, MasterPasswordHash = _masterPasswordHash, MasterPasswordSalt = _masterPasswordSalt }, Options));
    }

    public bool HasMasterPassword => !string.IsNullOrWhiteSpace(_masterPasswordHash) && !string.IsNullOrWhiteSpace(_masterPasswordSalt);
    public void SetMasterPassword(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        _masterPasswordSalt = Convert.ToBase64String(salt);
        _masterPasswordHash = Convert.ToBase64String(Rfc2898DeriveBytes.Pbkdf2(password, salt, 200_000, HashAlgorithmName.SHA256, 32));
    }
    public bool VerifyMasterPassword(string password)
    {
        if (!HasMasterPassword) return true;
        var expected = Convert.FromBase64String(_masterPasswordHash);
        var actual = Rfc2898DeriveBytes.Pbkdf2(password, Convert.FromBase64String(_masterPasswordSalt), 200_000, HashAlgorithmName.SHA256, 32);
        return CryptographicOperations.FixedTimeEquals(expected, actual);
    }

    public void ExportPlans(string path, IEnumerable<BackupTask> tasks, string globalBackupRoot)
    {
        File.WriteAllText(path, JsonSerializer.Serialize(new PlanExport { ExportedAt = DateTime.Now, GlobalBackupRoot = globalBackupRoot, Tasks = tasks.ToList() }, Options));
    }

    public PlanExport ImportPlans(string path) => JsonSerializer.Deserialize<PlanExport>(File.ReadAllText(path), Options) ?? throw new InvalidDataException("无效的计划导入文件。");
}

public sealed class AppData
{
    public List<BackupTask> Tasks { get; set; } = [];
    public List<BackupVersion> Versions { get; set; } = [];
    public List<LogEntry> Logs { get; set; } = [];
    public string GlobalBackupRoot { get; set; } = string.Empty;
    public string MasterPasswordHash { get; set; } = string.Empty;
    public string MasterPasswordSalt { get; set; } = string.Empty;
}

public sealed class PlanExport
{
    public DateTime ExportedAt { get; set; }
    public string GlobalBackupRoot { get; set; } = string.Empty;
    public List<BackupTask> Tasks { get; set; } = [];
}
