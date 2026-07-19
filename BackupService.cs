using System.IO;
using System.Text.Json;
using System.Security.Cryptography;
using System.IO.Compression;
using System.Runtime.InteropServices;

namespace TimeVault;

public sealed class BackupService
{
    private const string DeletedMarker = ".timevault-deletions.json";
    public Task<BackupResult> RunBackupAsync(BackupTask task, IProgress<int>? progress, CancellationToken cancellationToken) => Task.Run(() =>
    {
        var isFile = task.SourceIsFile || File.Exists(task.SourcePath);
        if (isFile && !File.Exists(task.SourcePath)) throw new FileNotFoundException("找不到需要备份的文件。", task.SourcePath);
        if (!isFile && !Directory.Exists(task.SourcePath)) throw new DirectoryNotFoundException("找不到源文件夹。");
        if (!isFile && IsSubfolder(task.DestinationPath, task.SourcePath)) throw new InvalidOperationException("备份位置不能在源文件夹里面。请选择另一个磁盘或同级文件夹。");
        if (string.IsNullOrWhiteSpace(task.StorageFolder)) task.StorageFolder = $"plan-{DateTime.Now:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..6]}";

        var vaultRoot = GetVaultRoot(task);
        Directory.CreateDirectory(vaultRoot);
        var isMirror = task.Mode == BackupMode.Mirror;
        var snapshotPath = isMirror ? vaultRoot : Path.Combine(vaultRoot, DateTime.Now.ToString("yyyyMMdd_HHmmss_fff"));
        var allSnapshots = isMirror ? [] : Directory.EnumerateDirectories(vaultRoot).OrderBy(x => x).ToList();
        var comparisonSnapshot = task.Mode switch
        {
            BackupMode.Incremental => allSnapshots.LastOrDefault(),
            BackupMode.Differential => allSnapshots.FirstOrDefault(),
            BackupMode.Mirror => vaultRoot,
            _ => allSnapshots.LastOrDefault()
        };
        Directory.CreateDirectory(snapshotPath);
        var sourceRoot = isFile ? Path.GetDirectoryName(task.SourcePath)! : task.SourcePath;
        var sourceFiles = isFile ? [task.SourcePath] : Directory.EnumerateFiles(task.SourcePath, "*", SearchOption.AllDirectories).ToList();
        var relativeFiles = new HashSet<string>(sourceFiles.Select(file => isFile ? Path.GetFileName(file) : Path.GetRelativePath(sourceRoot, file)), StringComparer.OrdinalIgnoreCase);
        var changed = 0; var stored = 0; var verified = 0; var reused = 0;

        var completed = 0;
        Parallel.ForEach(Enumerable.Range(0, sourceFiles.Count), new ParallelOptions { CancellationToken = cancellationToken, MaxDegreeOfParallelism = Math.Clamp(task.MaxParallelTransfers, 1, 16) }, index =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sourceFile = sourceFiles[index];
            var relative = isFile ? Path.GetFileName(sourceFile) : Path.GetRelativePath(sourceRoot, sourceFile);
            var sourceInfo = new FileInfo(sourceFile);
            var comparisonFile = comparisonSnapshot is null ? null : new FileInfo(Path.Combine(comparisonSnapshot, relative));
            var isChanged = comparisonFile is null || !comparisonFile.Exists || comparisonFile.Length != sourceInfo.Length || comparisonFile.LastWriteTimeUtc != sourceInfo.LastWriteTimeUtc;
            if (isChanged) Interlocked.Increment(ref changed);
            if (task.Mode is BackupMode.Incremental or BackupMode.Differential && !isChanged) { progress?.Report(sourceFiles.Count == 0 ? 100 : Interlocked.Increment(ref completed) * 100 / sourceFiles.Count); return; }
            var targetFile = Path.Combine(snapshotPath, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(targetFile)!);
            var linked = false;
            if (task.ReuseUnchangedFiles && !isChanged && comparisonFile?.Exists == true && Directory.Exists(comparisonSnapshot))
            {
                try { if (!CreateHardLink(targetFile, comparisonFile.FullName, IntPtr.Zero)) throw new IOException(); linked = true; Interlocked.Increment(ref reused); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            if (!linked) CopyWithRetry(sourceFile, targetFile, task.RetryCount, cancellationToken);
            File.SetLastWriteTimeUtc(targetFile, sourceInfo.LastWriteTimeUtc);
            if (task.VerifyIntegrity)
            {
                if (!HashesMatch(sourceFile, targetFile)) throw new IOException($"完整性校验失败：{relative}");
                Interlocked.Increment(ref verified);
            }
            Interlocked.Increment(ref stored);
            progress?.Report(sourceFiles.Count == 0 ? 100 : Interlocked.Increment(ref completed) * 100 / sourceFiles.Count);
        });

        if (task.Mode is BackupMode.Incremental or BackupMode.Differential && comparisonSnapshot is not null)
        {
            var deletedFiles = Directory.EnumerateFiles(comparisonSnapshot, "*", SearchOption.AllDirectories)
                .Select(file => Path.GetRelativePath(comparisonSnapshot, file))
                .Where(relative => relative != DeletedMarker && !relativeFiles.Contains(relative)).ToList();
            if (deletedFiles.Count > 0) File.WriteAllText(Path.Combine(snapshotPath, DeletedMarker), JsonSerializer.Serialize(deletedFiles));
        }

        if (isMirror)
            foreach (var staleFile in Directory.EnumerateFiles(snapshotPath, "*", SearchOption.AllDirectories).Where(file => !relativeFiles.Contains(Path.GetRelativePath(snapshotPath, file)))) File.Delete(staleFile);
        long originalBytes = 0, archiveBytes = 0; var archiveMilliseconds = 0L;
        if (task.ArchiveEnabled && task.Mode == BackupMode.Snapshots)
        {
            progress?.Report(-1);
            var archivePath = snapshotPath + ".zip";
            originalBytes = GetDirectorySize(snapshotPath);
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            ZipFile.CreateFromDirectory(snapshotPath, archivePath, task.ArchiveCompression switch { ArchiveCompressionProfile.Fast => CompressionLevel.Fastest, ArchiveCompressionProfile.Maximum => CompressionLevel.SmallestSize, _ => CompressionLevel.Optimal }, false);
            stopwatch.Stop(); archiveMilliseconds = stopwatch.ElapsedMilliseconds; archiveBytes = new FileInfo(archivePath).Length;
            TryDeleteTemporarySnapshot(snapshotPath); snapshotPath = archivePath;
        }
        var cleanup = RunCleanup(task);
        return new BackupResult(sourceFiles.Count, changed, stored, verified, reused, snapshotPath, cleanup.Moves, originalBytes, archiveBytes, archiveMilliseconds);
    }, cancellationToken);

    public Task<CleanupResult> RunCleanupAsync(BackupTask task) => Task.Run(() => RunCleanup(task));

    private static CleanupResult RunCleanup(BackupTask task)
    {
        var result = new CleanupResult();
        if (!task.AutoCleanupEnabled || task.Mode == BackupMode.Mirror) return result;
        if (task.LastCleanupAt is not null && task.CleanupIntervalHours > 0 && DateTime.Now - task.LastCleanupAt < TimeSpan.FromHours(task.CleanupIntervalHours)) return result;
        var root = GetVaultRoot(task); if (!Directory.Exists(root)) return result;
        var snapshots = Directory.EnumerateDirectories(root).Concat(Directory.EnumerateFiles(root, "*.zip")).OrderBy(x => x).ToList();
        if (task.RetentionCount > 0) while (snapshots.Count > task.RetentionCount) MoveOldestToRecycle(task, snapshots, result);
        if (task.DeleteAfterDays > 0)
            foreach (var old in snapshots.Where(x => GetEntryCreationTime(x) < DateTime.Now.AddDays(-task.DeleteAfterDays)).ToList()) MoveToRecycle(task, old, snapshots, result);
        if (task.StorageLimitGb > 0)
        {
            var limit = task.StorageLimitGb * 1024L * 1024L * 1024L;
            long bytes = snapshots.Sum(GetDirectorySize);
            while (bytes > limit && snapshots.Count > 1) { var old = snapshots[0]; bytes -= GetDirectorySize(old); MoveToRecycle(task, old, snapshots, result); }
        }
        task.LastCleanupAt = DateTime.Now;
        return result;
    }

    private static void MoveOldestToRecycle(BackupTask task, List<string> snapshots, CleanupResult result) => MoveToRecycle(task, snapshots[0], snapshots, result);
    private static void MoveToRecycle(BackupTask task, string snapshot, List<string> snapshots, CleanupResult result)
    {
        var recycleRoot = Path.Combine(task.DestinationPath, "TimeVaultRecycle", task.StorageFolder); Directory.CreateDirectory(recycleRoot);
        var destination = Path.Combine(recycleRoot, Path.GetFileName(snapshot)); if (Directory.Exists(destination)) destination += "-" + Guid.NewGuid().ToString("N")[..4];
        if (Directory.Exists(snapshot)) Directory.Move(snapshot, destination); else File.Move(snapshot, destination);
        snapshots.Remove(snapshot); result.Moves.Add(new CleanupMove(snapshot, destination));
    }

    private static long GetDirectorySize(string path) => File.Exists(path) ? new FileInfo(path).Length : Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).Sum(file => new FileInfo(file).Length);
    private static DateTime GetEntryCreationTime(string path) => File.Exists(path) ? File.GetCreationTime(path) : Directory.GetCreationTime(path);
    private static void TryDeleteTemporarySnapshot(string path)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal);
                foreach (var folder in Directory.EnumerateDirectories(path, "*", SearchOption.AllDirectories).OrderByDescending(x => x.Length)) File.SetAttributes(folder, FileAttributes.Normal);
                File.SetAttributes(path, FileAttributes.Normal); Directory.Delete(path, true); return;
            }
            catch (UnauthorizedAccessException) when (attempt < 2) { Thread.Sleep(500 * (attempt + 1)); }
            catch (IOException) when (attempt < 2) { Thread.Sleep(500 * (attempt + 1)); }
        }
        // ZIP 已经生成；临时目录保留给后续自动清理，不能让清理失败导致整个备份失败。
    }
    private static void CopyWithRetry(string source, string target, int retries, CancellationToken token)
    {
        Exception? lastError = null;
        for (var attempt = 0; attempt <= Math.Max(0, retries); attempt++)
        {
            token.ThrowIfCancellationRequested();
            try { File.Copy(source, target, true); return; }
            catch (IOException ex) when (attempt < Math.Max(0, retries)) { lastError = ex; Thread.Sleep(TimeSpan.FromMilliseconds(500 * (attempt + 1))); }
        }
        throw new IOException($"复制失败，已重试 {retries} 次：{Path.GetFileName(source)}", lastError);
    }
    private static bool HashesMatch(string first, string second)
    {
        using var sha = SHA256.Create();
        using var a = File.OpenRead(first); using var b = File.OpenRead(second);
        return CryptographicOperations.FixedTimeEquals(sha.ComputeHash(a), sha.ComputeHash(b));
    }
    private static string GetVaultRoot(BackupTask task) => task.Mode == BackupMode.Mirror ? Path.Combine(task.DestinationPath, "TimeVaultCurrent", task.StorageFolder) : Path.Combine(task.DestinationPath, "TimeVaultBackups", task.StorageFolder);

    public Task RestoreAsync(BackupVersion version, BackupTask task, string restorePath, IProgress<int>? progress, CancellationToken cancellationToken) => Task.Run(() =>
    {
        if (!Directory.Exists(version.SnapshotPath) && !File.Exists(version.SnapshotPath)) throw new DirectoryNotFoundException("这个备份版本已不存在，请先从备份回收站恢复或检查备份磁盘。");
        if (File.Exists(version.SnapshotPath) && Path.GetExtension(version.SnapshotPath).Equals(".zip", StringComparison.OrdinalIgnoreCase)) { ZipFile.ExtractToDirectory(version.SnapshotPath, restorePath, true); progress?.Report(100); return; }
        List<string> layers = task.Mode switch
        {
            BackupMode.Incremental => Directory.EnumerateDirectories(GetVaultRoot(task)).Where(path => string.Compare(path, version.SnapshotPath, StringComparison.OrdinalIgnoreCase) <= 0).OrderBy(path => path).ToList(),
            BackupMode.Differential => new[] { Directory.EnumerateDirectories(GetVaultRoot(task)).OrderBy(path => path).First(), version.SnapshotPath }.Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            _ => new List<string> { version.SnapshotPath }
        };
        var items = layers.SelectMany(layer => Directory.EnumerateFiles(layer, "*", SearchOption.AllDirectories).Where(file => Path.GetFileName(file) != DeletedMarker).Select(file => (Layer: layer, File: file))).ToList();
        for (var index = 0; index < items.Count; index++) { cancellationToken.ThrowIfCancellationRequested(); var item = items[index]; var target = Path.Combine(restorePath, Path.GetRelativePath(item.Layer, item.File)); Directory.CreateDirectory(Path.GetDirectoryName(target)!); File.Copy(item.File, target, true); progress?.Report(items.Count == 0 ? 100 : (index + 1) * 100 / items.Count); }
        foreach (var layer in layers)
        {
            var marker = Path.Combine(layer, DeletedMarker);
            if (!File.Exists(marker)) continue;
            foreach (var relative in JsonSerializer.Deserialize<List<string>>(File.ReadAllText(marker)) ?? []) { var target = Path.Combine(restorePath, relative); if (File.Exists(target)) File.Delete(target); }
        }
    }, cancellationToken);

    public Task MoveToRecycleAsync(BackupVersion version, BackupTask task) => Task.Run(() =>
    {
        if (!Directory.Exists(version.SnapshotPath) && !File.Exists(version.SnapshotPath)) throw new DirectoryNotFoundException("找不到要删除的备份版本。");
        var recycleRoot = Path.Combine(task.DestinationPath, "TimeVaultRecycle", task.StorageFolder); Directory.CreateDirectory(recycleRoot);
        var recyclePath = Path.Combine(recycleRoot, Path.GetFileName(version.SnapshotPath)); if (Directory.Exists(recyclePath)) recyclePath += "-" + Guid.NewGuid().ToString("N")[..4];
        if (Directory.Exists(version.SnapshotPath)) Directory.Move(version.SnapshotPath, recyclePath); else File.Move(version.SnapshotPath, recyclePath); version.RecyclePath = recyclePath; version.IsDeleted = true; version.DeletedAt = DateTime.Now;
    });

    public Task RestoreDeletedAsync(BackupVersion version) => Task.Run(() =>
    {
        if (!version.IsDeleted || (!Directory.Exists(version.RecyclePath) && !File.Exists(version.RecyclePath))) throw new DirectoryNotFoundException("回收站中找不到这个备份版本。");
        Directory.CreateDirectory(Path.GetDirectoryName(version.SnapshotPath)!); if (Directory.Exists(version.SnapshotPath) || File.Exists(version.SnapshotPath)) throw new IOException("原备份位置已存在同名版本，无法恢复。");
        if (Directory.Exists(version.RecyclePath)) Directory.Move(version.RecyclePath, version.SnapshotPath); else File.Move(version.RecyclePath, version.SnapshotPath); version.IsDeleted = false; version.DeletedAt = null; version.RecyclePath = string.Empty;
    });

    public Task PermanentlyDeleteAsync(BackupVersion version) => Task.Run(() =>
    {
        if (!version.IsDeleted || string.IsNullOrWhiteSpace(version.RecyclePath)) throw new InvalidOperationException("请选择回收站中的备份。");
        if (Directory.Exists(version.RecyclePath)) Directory.Delete(version.RecyclePath, true); else if (File.Exists(version.RecyclePath)) File.Delete(version.RecyclePath);
    });

    private static bool IsSubfolder(string candidatePath, string parentPath)
    {
        var candidate = Path.GetFullPath(candidatePath).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var parent = Path.GetFullPath(parentPath).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return candidate.StartsWith(parent, StringComparison.OrdinalIgnoreCase);
    }

    [DllImport("Kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateHardLink(string newFileName, string existingFileName, IntPtr securityAttributes);
}

public sealed record BackupResult(int FileCount, int ChangedCount, int StoredFiles, int VerifiedFiles, int ReusedFiles, string SnapshotPath, List<CleanupMove> CleanupMoves, long ArchiveOriginalBytes, long ArchiveBytes, long ArchiveMilliseconds);
public sealed record CleanupMove(string SnapshotPath, string RecyclePath);
public sealed class CleanupResult { public List<CleanupMove> Moves { get; } = []; }
