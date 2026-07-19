using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.ComponentModel;
using System.Diagnostics;
using Forms = System.Windows.Forms;
using MessageBox = System.Windows.MessageBox;
using SelectionMode = System.Windows.Controls.SelectionMode;

namespace TimeVault;

public partial class MainWindow : Window
{
    private readonly BackupService _backupService = new();
    private readonly DataStore _dataStore = new();
    private readonly ObservableCollection<BackupTask> _tasks = new();
    private readonly ObservableCollection<BackupVersion> _versions = new();
    private readonly ObservableCollection<LogEntry> _logs = new();
    private readonly DispatcherTimer _scheduleTimer = new() { Interval = TimeSpan.FromSeconds(30) };
    private readonly TrayService _tray = new();
    private string _globalBackupRoot = string.Empty;
    private CancellationTokenSource? _operationCancellation;
    private bool _allowExit;
    private bool _isUnlocked = true;

    public MainWindow()
    {
        InitializeComponent();
        var data = _dataStore.Load(); _globalBackupRoot = data.GlobalBackupRoot;
        _isUnlocked = !_dataStore.HasMasterPassword;
        foreach (var task in data.Tasks) { if (string.IsNullOrWhiteSpace(task.StorageFolder)) task.StorageFolder = ShortPlanName(); _tasks.Add(task); }
        foreach (var version in data.Versions) _versions.Add(version);
        foreach (var log in data.Logs.OrderByDescending(x => x.OccurredAt)) _logs.Add(log);
        TaskList.ItemsSource = _tasks; LogsList.ItemsSource = _logs;
        TaskList.SelectionMode = SelectionMode.Extended; HistoryList.SelectionMode = SelectionMode.Extended; RecycleList.SelectionMode = SelectionMode.Extended;
        RefreshVersionViews(); GlobalPathText.Text = string.IsNullOrWhiteSpace(_globalBackupRoot) ? "尚未设置默认目录" : _globalBackupRoot;
        _scheduleTimer.Tick += async (_, _) => await RunDueBackupsAsync(); _scheduleTimer.Start();
        Loaded += async (_, _) => { UpdateLockState(); await RunDueBackupsAsync(); };
        _tray.ShowRequested += () => Dispatcher.Invoke(ShowFromTray);
        _tray.LockRequested += () => Dispatcher.Invoke(() => LockUi_Click(this, new RoutedEventArgs()));
        _tray.ExitRequested += () => Dispatcher.Invoke(() => { _allowExit = true; Close(); });
        StateChanged += (_, _) => { if (WindowState == WindowState.Minimized) HideToTray(); };
        Closing += OnClosing;
    }

    private void NewTask_Click(object sender, RoutedEventArgs e)
    {
        if (!RequireUnlocked()) return;
        var task = new BackupTask { StorageFolder = ShortPlanName() };
        if (new TaskEditorWindow(task, _globalBackupRoot) { Owner = this }.ShowDialog() != true) return;
        if (task.Name == "新备份任务") task.Name = $"{Path.GetFileName(task.SourcePath)} 的备份";
        _tasks.Add(task); AddLog("信息", $"创建计划：{task.Name}"); SaveData();
    }

    private async void RunBackup_Click(object sender, RoutedEventArgs e) { if (!RequireUnlocked()) return; if ((sender as FrameworkElement)?.Tag is BackupTask task) await ExecuteBackupAsync(task, true); }
    private async Task ExecuteBackupAsync(BackupTask task, bool showDialog)
    {
        // Automatic plans deliberately do not depend on the UI lock state.
        if (_operationCancellation is not null) return;
        _operationCancellation = new CancellationTokenSource();
        try
        {
            SetBusy("正在备份…", 0); var progress = new Progress<int>(value => { if (value < 0) SetBusy("正在压缩归档…", 90); else SetBusy($"正在备份 {value}%…", value); });
            var result = await _backupService.RunBackupAsync(task, progress, _operationCancellation.Token);
            task.LastBackupAt = DateTime.Now;
            if (task.Mode == BackupMode.Mirror) foreach (var old in _versions.Where(x => x.TaskId == task.Id).ToList()) _versions.Remove(old);
            _versions.Insert(0, new BackupVersion { TaskId = task.Id, TaskName = task.Name, CreatedAt = task.LastBackupAt.Value, SnapshotPath = result.SnapshotPath, FileCount = result.FileCount, ChangedCount = result.ChangedCount });
            ApplyCleanupMoves(result.CleanupMoves);
            _versions.Where(x => !x.IsDeleted && !Directory.Exists(x.SnapshotPath) && !File.Exists(x.SnapshotPath)).ToList().ForEach(x => _versions.Remove(x));
            var archiveInfo = result.ArchiveOriginalBytes > 0 ? $"；压缩后 {result.ArchiveBytes / 1024d / 1024d:F1} MB，节省 {(1 - (double)result.ArchiveBytes / result.ArchiveOriginalBytes):P0}，耗时 {result.ArchiveMilliseconds / 1000d:F1} 秒" : string.Empty;
            var reuseInfo = result.ReusedFiles > 0 ? $"；复用未变化文件 {result.ReusedFiles} 个" : string.Empty;
            AddLog("成功", $"备份完成：{task.Name}，变化 {result.ChangedCount} 个文件{reuseInfo}{archiveInfo}"); SaveData(); TaskList.Items.Refresh(); RefreshVersionViews(); StatusBanner.Text = "备份完成。" + reuseInfo + archiveInfo;
            _tray.Notify("时光备份完成", $"{task.Name}：新增或更新 {result.ChangedCount} 个文件。");
            if (showDialog) MessageBox.Show($"备份完成：新增或更新 {result.ChangedCount} 个文件。", "时光备份");
        }
        catch (Exception ex) { AddLog("错误", $"备份失败：{task.Name}，{ex.Message}"); SaveData(); StatusBanner.Text = "备份失败。"; _tray.Notify("时光备份失败", task.Name, true); if (showDialog) MessageBox.Show(ex.Message, "时光备份"); }
        finally { _operationCancellation.Dispose(); _operationCancellation = null; ProgressBar.Value = 0; }
    }

    private async Task RunDueBackupsAsync()
    {
        if (_operationCancellation is not null) return;
        foreach (var task in _tasks.Where(IsCleanupDue).ToList()) ApplyCleanupMoves((await _backupService.RunCleanupAsync(task)).Moves);
        foreach (var task in _tasks.Where(IsBackupDue).ToList()) await ExecuteBackupAsync(task, false);
        SaveData(); RefreshVersionViews();
    }
    private static bool IsCleanupDue(BackupTask t) => t.AutoCleanupEnabled && (t.LastCleanupAt is null || t.CleanupIntervalHours == 0 || DateTime.Now - t.LastCleanupAt >= TimeSpan.FromHours(t.CleanupIntervalHours));
    private static bool IsBackupDue(BackupTask t)
    {
        if (t.Schedule == BackupSchedule.Manual) return false;
        if (t.LastBackupAt is null) return true;
        var now = DateTime.Now;
        return t.Schedule switch
        {
            BackupSchedule.Minutes => now - t.LastBackupAt >= TimeSpan.FromMinutes(t.IntervalMinutes),
            BackupSchedule.CustomHours => now - t.LastBackupAt >= TimeSpan.FromHours(t.IntervalHours),
            BackupSchedule.CustomDays => now - t.LastBackupAt >= TimeSpan.FromDays(t.IntervalDays),
            BackupSchedule.DailyAtTime => IsFixedTimeDue(t, now, 1),
            BackupSchedule.EveryDaysAtTime => IsFixedTimeDue(t, now, t.IntervalDays),
            _ => false
        };
    }
    private static bool IsFixedTimeDue(BackupTask task, DateTime now, int days)
    {
        if (!TimeOnly.TryParse(task.FixedBackupTime, out var time)) return false;
        var nextEligibleDay = task.LastBackupAt!.Value.Date.AddDays(days);
        return now.Date >= nextEligibleDay && now.TimeOfDay >= time.ToTimeSpan();
    }

    private async void RestoreVersion_Click(object sender, RoutedEventArgs e)
    {
        if (!RequireUnlocked() || (sender as FrameworkElement)?.Tag is not BackupVersion version || _operationCancellation is not null) return;
        var task = _tasks.FirstOrDefault(x => x.Id == version.TaskId); if (task is null) { MessageBox.Show("找不到备份计划。", "时光备份"); return; }
        using var dialog = new Forms.FolderBrowserDialog { Description = "选择恢复到的新文件夹" }; if (dialog.ShowDialog() != Forms.DialogResult.OK) return;
        _operationCancellation = new CancellationTokenSource();
        try { await _backupService.RestoreAsync(version, task, dialog.SelectedPath, new Progress<int>(value => SetBusy($"正在恢复 {value}%…", value)), _operationCancellation.Token); AddLog("成功", $"恢复备份：{version.TaskName}"); SaveData(); StatusBanner.Text = "恢复完成。"; }
        catch (Exception ex) { MessageBox.Show(ex.Message, "时光备份"); }
        finally { _operationCancellation.Dispose(); _operationCancellation = null; ProgressBar.Value = 0; }
    }

    private void EditTask_Click(object sender, RoutedEventArgs e) { if (!RequireUnlocked()) return; if ((sender as FrameworkElement)?.Tag is BackupTask task && new TaskEditorWindow(task, _globalBackupRoot) { Owner = this }.ShowDialog() == true) { TaskList.Items.Refresh(); AddLog("信息", $"更新计划：{task.Name}"); SaveData(); } }
    private void RemoveTask_Click(object sender, RoutedEventArgs e) { if (!RequireUnlocked()) return; if ((sender as FrameworkElement)?.Tag is BackupTask task) DeleteTasks([task]); }
    private void DeleteSelectedTasks_Click(object sender, RoutedEventArgs e) { if (RequireUnlocked()) DeleteTasks(TaskList.SelectedItems.Cast<BackupTask>().ToList()); }
    private void DeleteTasks(List<BackupTask> tasks) { if (tasks.Count == 0) { MessageBox.Show("请选择计划。", "时光备份"); return; } if (MessageBox.Show($"删除 {tasks.Count} 个计划？备份文件不会被删除。", "时光备份", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return; foreach (var task in tasks) { _tasks.Remove(task); foreach (var version in _versions.Where(x => x.TaskId == task.Id).ToList()) _versions.Remove(version); } AddLog("信息", $"删除 {tasks.Count} 个计划"); SaveData(); RefreshVersionViews(); }

    private async void DeleteSelectedVersion_Click(object sender, RoutedEventArgs e)
    {
        if (!RequireUnlocked()) return;
        var versions = HistoryList.SelectedItems.Cast<BackupVersion>().ToList(); if (versions.Count == 0) { MessageBox.Show("请选择备份版本。", "时光备份"); return; }
        if (MessageBox.Show($"将 {versions.Count} 个版本移到回收站？", "时光备份", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        try { foreach (var version in versions) { var task = _tasks.FirstOrDefault(x => x.Id == version.TaskId); if (task is not null) await _backupService.MoveToRecycleAsync(version, task); } AddLog("信息", $"移入回收站 {versions.Count} 个版本"); SaveData(); RefreshVersionViews(); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "时光备份"); }
    }
    private async void RecoverSelectedRecycled_Click(object sender, RoutedEventArgs e) { if (!RequireUnlocked()) return; var versions = RecycleList.SelectedItems.Cast<BackupVersion>().ToList(); if (versions.Count == 0) { MessageBox.Show("请选择回收站版本。", "时光备份"); return; } try { foreach (var version in versions) await _backupService.RestoreDeletedAsync(version); AddLog("成功", $"恢复 {versions.Count} 个回收站版本"); SaveData(); RefreshVersionViews(); } catch (Exception ex) { MessageBox.Show(ex.Message, "时光备份"); } }
    private async void PermanentlyDeleteSelected_Click(object sender, RoutedEventArgs e) { if (!RequireUnlocked()) return; var versions = RecycleList.SelectedItems.Cast<BackupVersion>().ToList(); if (versions.Count == 0) { MessageBox.Show("请选择回收站版本。", "时光备份"); return; } if (MessageBox.Show("永久删除后无法恢复，是否继续？", "时光备份", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return; try { foreach (var version in versions) { await _backupService.PermanentlyDeleteAsync(version); _versions.Remove(version); } AddLog("信息", $"永久删除 {versions.Count} 个版本"); SaveData(); RefreshVersionViews(); } catch (Exception ex) { MessageBox.Show(ex.Message, "时光备份"); } }
    private void RecoverDeletedVersion_Click(object sender, RoutedEventArgs e) => Recycle_Click(sender, e);

    private void Tasks_Click(object sender, RoutedEventArgs e) => ShowPanel(TasksPanel, "备份任务", "创建和批量管理备份计划。");
    private void History_Click(object sender, RoutedEventArgs e) { RefreshVersionViews(); ShowPanel(HistoryPanel, "版本历史", "支持多选删除与恢复。 "); }
    private void Recycle_Click(object sender, RoutedEventArgs e) { RefreshVersionViews(); ShowPanel(RecyclePanel, "备份回收站", "已删除版本可恢复或永久清理。 "); }
    private void Restore_Click(object sender, RoutedEventArgs e) => ShowPanel(RestorePanel, "恢复文件", "从版本历史中选择一个版本恢复。 ");
    private void Logs_Click(object sender, RoutedEventArgs e) => ShowPanel(LogsPanel, "操作日志", "查看全部操作记录。 ");
    private void Settings_Click(object sender, RoutedEventArgs e) => ShowPanel(SettingsPanel, "全局设置", "配置默认备份目录。 ");
    private void Help_Click(object sender, RoutedEventArgs e) => ShowPanel(HelpPanel, "功能说明", "了解功能差异、性能影响和操作风险。 ");
    private void ChooseGlobalPath_Click(object sender, RoutedEventArgs e) { if (!RequireUnlocked()) return; using var dialog = new Forms.FolderBrowserDialog { Description = "选择默认备份目录" }; if (dialog.ShowDialog() == Forms.DialogResult.OK) { _globalBackupRoot = dialog.SelectedPath; GlobalPathText.Text = _globalBackupRoot; SaveData(); } }
    private void SetMasterPassword_Click(object sender, RoutedEventArgs e)
    {
        if (!RequireUnlocked()) return;
        if (_dataStore.HasMasterPassword) { var unlock = new MasterPasswordDialog(false) { Owner = this }; if (unlock.ShowDialog() != true || !_dataStore.VerifyMasterPassword(unlock.Password)) { MessageBox.Show("当前主密码不正确。", "时光备份"); return; } }
        var setup = new MasterPasswordDialog(true) { Owner = this }; if (setup.ShowDialog() != true) return;
        _dataStore.SetMasterPassword(setup.Password); _isUnlocked = true; SaveData(); AddLog("信息", "已设置或修改软件主密码"); MessageBox.Show("主密码已保存。界面锁定后，自动备份仍会继续运行。", "时光备份");
    }
    private void OpenSourceFolder_Click(object sender, RoutedEventArgs e) => OpenTaskPath(true);
    private void OpenDestinationFolder_Click(object sender, RoutedEventArgs e) => OpenTaskPath(false);
    private void ToggleSelectAllTasks_Click(object sender, RoutedEventArgs e)
    {
        if (!RequireUnlocked()) return;
        if (TaskList.SelectedItems.Count == _tasks.Count) TaskList.UnselectAll(); else TaskList.SelectAll();
    }
    private async void RunSelectedTasks_Click(object sender, RoutedEventArgs e)
    {
        if (!RequireUnlocked()) return;
        var tasks = TaskList.SelectedItems.Cast<BackupTask>().ToList();
        if (tasks.Count == 0) { MessageBox.Show("请先选择一个或多个备份计划。", "时光备份"); return; }
        foreach (var task in tasks)
        {
            StatusBanner.Text = $"正在执行 {task.Name}（队列 {tasks.IndexOf(task) + 1}/{tasks.Count}）…";
            await ExecuteBackupAsync(task, false);
        }
        StatusBanner.Text = $"已完成 {tasks.Count} 个已选备份计划。";
    }
    private void OpenTaskPath(bool source)
    {
        if (!RequireUnlocked()) return;
        if (TaskList.SelectedItem is not BackupTask task) { MessageBox.Show("请先选择一个备份计划。", "时光备份"); return; }
        var path = source ? task.SourcePath : task.DestinationPath;
        try
        {
            if (source && File.Exists(path)) Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
            else { Directory.CreateDirectory(path); Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true }); }
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "时光备份"); }
    }
    private void TitleBar_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e) { if (e.ClickCount == 2) { WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; return; } DragMove(); }
    private void CloseToTray_Click(object sender, RoutedEventArgs e) => HideToTray();
    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Maximize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void ExportPlans_Click(object sender, RoutedEventArgs e)
    {
        if (!RequireUnlocked()) return;
        using var dialog = new Forms.SaveFileDialog { Filter = "TimeVault 计划文件|*.timevault.json", FileName = $"TimeVault-plans-{DateTime.Now:yyyyMMdd}.timevault.json" };
        if (dialog.ShowDialog() != Forms.DialogResult.OK) return;
        _dataStore.ExportPlans(dialog.FileName, _tasks, _globalBackupRoot); AddLog("信息", "导出备份计划"); SaveData(); MessageBox.Show("计划已导出。", "时光备份");
    }
    private void ImportPlans_Click(object sender, RoutedEventArgs e)
    {
        if (!RequireUnlocked()) return;
        using var dialog = new Forms.OpenFileDialog { Filter = "TimeVault 计划文件|*.timevault.json|JSON 文件|*.json" };
        if (dialog.ShowDialog() != Forms.DialogResult.OK) return;
        try
        {
            var import = _dataStore.ImportPlans(dialog.FileName); var count = 0;
            foreach (var task in import.Tasks)
            {
                if (_tasks.Any(item => item.Id == task.Id)) { task.Id = Guid.NewGuid().ToString("N"); task.StorageFolder = ShortPlanName(); }
                _tasks.Add(task); count++;
            }
            if (string.IsNullOrWhiteSpace(_globalBackupRoot) && !string.IsNullOrWhiteSpace(import.GlobalBackupRoot)) { _globalBackupRoot = import.GlobalBackupRoot; GlobalPathText.Text = _globalBackupRoot; }
            AddLog("信息", $"导入 {count} 个备份计划"); SaveData(); TaskList.Items.Refresh(); MessageBox.Show($"已导入 {count} 个计划。", "时光备份");
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "时光备份"); }
    }

    private void ShowPanel(UIElement panel, string title, string subtitle) { foreach (var item in new UIElement[] { TasksPanel, HistoryPanel, RestorePanel, LogsPanel, SettingsPanel, HelpPanel, RecyclePanel, HistoryActionsPanel, TaskActionsPanel, RecycleActionsPanel }) item.Visibility = Visibility.Collapsed; panel.Visibility = Visibility.Visible; if (panel == TasksPanel) TaskActionsPanel.Visibility = Visibility.Visible; if (panel == HistoryPanel) HistoryActionsPanel.Visibility = Visibility.Visible; if (panel == RecyclePanel) RecycleActionsPanel.Visibility = Visibility.Visible; PageTitle.Text = title; PageSubtitle.Text = subtitle; }
    private void RefreshVersionViews() { HistoryList.ItemsSource = _versions.Where(x => !x.IsDeleted).OrderByDescending(x => x.CreatedAt).ToList(); RecycleList.ItemsSource = _versions.Where(x => x.IsDeleted).OrderByDescending(x => x.DeletedAt).ToList(); }
    private void ApplyCleanupMoves(IEnumerable<CleanupMove> moves)
    {
        foreach (var move in moves)
        {
            var version = _versions.FirstOrDefault(item => string.Equals(item.SnapshotPath, move.SnapshotPath, StringComparison.OrdinalIgnoreCase));
            if (version is null) continue;
            version.IsDeleted = true; version.RecyclePath = move.RecyclePath; version.DeletedAt = DateTime.Now;
            AddLog("信息", $"自动清理已移入回收站：{version.TaskName}");
        }
    }
    private static string ShortPlanName() => $"plan-{DateTime.Now:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..6]}";
    private bool RequireUnlocked()
    {
        if (_isUnlocked || !_dataStore.HasMasterPassword) return true;
        MessageBox.Show("软件界面已锁定。请输入主密码后才能查看或修改备份计划。", "时光备份");
        return false;
    }
    private void UpdateLockState()
    {
        if (LockOverlay is null) return;
        LockOverlay.Visibility = _dataStore.HasMasterPassword && !_isUnlocked ? Visibility.Visible : Visibility.Collapsed;
    }
    private void UnlockUi_Click(object sender, RoutedEventArgs e)
    {
        if (!_dataStore.HasMasterPassword) { _isUnlocked = true; UpdateLockState(); return; }
        var dialog = new MasterPasswordDialog(false) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        if (!_dataStore.VerifyMasterPassword(dialog.Password)) { MessageBox.Show("主密码不正确。", "时光备份"); return; }
        _isUnlocked = true; UpdateLockState();
        AddLog("信息", "软件界面已解锁"); SaveData();
    }
    private void LockUi_Click(object sender, RoutedEventArgs e)
    {
        if (!_dataStore.HasMasterPassword) { MessageBox.Show("请先在全局设置中设置软件主密码。", "时光备份"); return; }
        _isUnlocked = false; UpdateLockState();
        _tray.Notify("时光备份", "软件界面已锁定，自动备份仍会继续运行。");
    }
    private void SetBusy(string message, int progress) { StatusBanner.Text = message; ProgressBar.Value = progress; }
    private void HideToTray() { Hide(); _tray.Notify("时光备份", "程序已驻留后台，计划备份会继续执行。"); }
    private void ShowFromTray() { Show(); WindowState = WindowState.Normal; Activate(); }
    private void OnClosing(object? sender, CancelEventArgs e) { if (_allowExit) { _tray.Dispose(); return; } e.Cancel = true; HideToTray(); }
    private void AddLog(string level, string message) => _logs.Insert(0, new LogEntry { Level = level, Message = message });
    private void SaveData() => _dataStore.Save(_tasks, _versions, _logs, _globalBackupRoot);
}
