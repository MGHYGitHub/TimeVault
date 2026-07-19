using System.Windows;
using System.IO;
using Forms = System.Windows.Forms;

namespace TimeVault;

public partial class TaskEditorWindow : Window
{
    private readonly BackupTask _task;
    public TaskEditorWindow(BackupTask task, string defaultDestination = "")
    {
        InitializeComponent(); _task = task;
        NameBox.Text = task.Name; NotesBox.Text = task.Notes; SourceBox.Text = task.SourcePath; DestinationBox.Text = string.IsNullOrWhiteSpace(task.DestinationPath) ? defaultDestination : task.DestinationPath; IntervalBox.Text = task.IntervalMinutes.ToString(); IntervalHoursBox.Text = task.IntervalHours.ToString(); IntervalDaysBox.Text = task.IntervalDays.ToString(); FixedTimeBox.Text = task.FixedBackupTime; RetentionBox.Text = task.RetentionCount.ToString(); DeleteDaysBox.Text = task.DeleteAfterDays.ToString(); StorageLimitBox.Text = task.StorageLimitGb.ToString(); CleanupIntervalBox.Text = task.CleanupIntervalHours.ToString(); CleanupEnabledBox.IsChecked = task.AutoCleanupEnabled; ArchiveEnabledBox.IsChecked = task.ArchiveEnabled; ParallelTransfersBox.Text = task.MaxParallelTransfers.ToString(); RetryCountBox.Text = task.RetryCount.ToString(); ReuseUnchangedFilesBox.IsChecked = task.ReuseUnchangedFiles; VerifyIntegrityBox.IsChecked = task.VerifyIntegrity;
        ScheduleBox.SelectedIndex = (int)task.Schedule; ModeBox.SelectedIndex = (int)task.Mode; ArchiveCompressionBox.SelectedIndex = (int)task.ArchiveCompression; UpdateScheduleInputs();
    }
    private void ScheduleBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) => UpdateScheduleInputs();
    private void UpdateScheduleInputs()
    {
        var schedule = (BackupSchedule)Math.Max(0, ScheduleBox.SelectedIndex);
        IntervalBox.IsEnabled = schedule == BackupSchedule.Minutes;
        IntervalHoursBox.IsEnabled = schedule == BackupSchedule.CustomHours;
        IntervalDaysBox.IsEnabled = schedule is BackupSchedule.CustomDays or BackupSchedule.EveryDaysAtTime;
        FixedTimeBox.IsEnabled = schedule is BackupSchedule.DailyAtTime or BackupSchedule.EveryDaysAtTime;
    }
    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(IntervalBox.Text, out var minutes) || minutes < 1 || !int.TryParse(IntervalHoursBox.Text, out var hours) || hours < 1 || !int.TryParse(IntervalDaysBox.Text, out var days) || days < 1 || !TimeOnly.TryParse(FixedTimeBox.Text, out var fixedTime) || !int.TryParse(RetentionBox.Text, out var retention) || retention < 0 || !int.TryParse(DeleteDaysBox.Text, out var deleteDays) || deleteDays < 0 || !int.TryParse(StorageLimitBox.Text, out var limit) || limit < 0 || !int.TryParse(CleanupIntervalBox.Text, out var cleanupHours) || cleanupHours < 0 || !int.TryParse(ParallelTransfersBox.Text, out var parallel) || parallel is < 1 or > 16 || !int.TryParse(RetryCountBox.Text, out var retries) || retries is < 0 or > 10) { System.Windows.MessageBox.Show("请填写有效数值；并发数范围为 1～16，固定时间格式为 09:30。", "时光备份"); return; }
        if (string.IsNullOrWhiteSpace(SourceBox.Text) || string.IsNullOrWhiteSpace(DestinationBox.Text)) { System.Windows.MessageBox.Show("请选择要备份的文件或文件夹，以及备份保存位置。", "时光备份"); return; }
        _task.Name = string.IsNullOrWhiteSpace(NameBox.Text) ? _task.Name : NameBox.Text.Trim(); _task.Notes = NotesBox.Text.Trim(); _task.SourcePath = SourceBox.Text.Trim(); _task.DestinationPath = DestinationBox.Text.Trim(); _task.SourceIsFile = File.Exists(_task.SourcePath); _task.IntervalMinutes = minutes; _task.RetentionCount = retention;
        var mode = (BackupMode)ModeBox.SelectedIndex;
        if (ArchiveEnabledBox.IsChecked == true && mode != BackupMode.Snapshots) { System.Windows.MessageBox.Show("ZIP 压缩归档目前仅支持完整时间版本模式。", "时光备份"); return; }
        _task.Schedule = (BackupSchedule)ScheduleBox.SelectedIndex; _task.IntervalMinutes = minutes; _task.IntervalHours = hours; _task.IntervalDays = days; _task.FixedBackupTime = fixedTime.ToString("HH:mm"); _task.Mode = mode; _task.ArchiveEnabled = ArchiveEnabledBox.IsChecked == true; _task.ArchiveCompression = (ArchiveCompressionProfile)ArchiveCompressionBox.SelectedIndex; _task.AutoCleanupEnabled = CleanupEnabledBox.IsChecked == true; _task.DeleteAfterDays = deleteDays; _task.StorageLimitGb = limit; _task.CleanupIntervalHours = cleanupHours; _task.MaxParallelTransfers = parallel; _task.RetryCount = retries; _task.ReuseUnchangedFiles = ReuseUnchangedFilesBox.IsChecked == true; _task.VerifyIntegrity = VerifyIntegrityBox.IsChecked == true; DialogResult = true;
    }
    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
    private void BrowseFile_Click(object sender, RoutedEventArgs e) { using var dialog = new Forms.OpenFileDialog { Title = "选择需要备份的文件" }; if (dialog.ShowDialog() == Forms.DialogResult.OK) SourceBox.Text = dialog.FileName; }
    private void BrowseFolder_Click(object sender, RoutedEventArgs e) { using var dialog = new Forms.FolderBrowserDialog { Description = "选择需要备份的文件夹" }; if (dialog.ShowDialog() == Forms.DialogResult.OK) SourceBox.Text = dialog.SelectedPath; }
    private void BrowseDestination_Click(object sender, RoutedEventArgs e) { using var dialog = new Forms.FolderBrowserDialog { Description = "选择备份保存位置" }; if (dialog.ShowDialog() == Forms.DialogResult.OK) DestinationBox.Text = dialog.SelectedPath; }
    private void CleanupEnabledBox_Changed(object sender, RoutedEventArgs e) { var enabled = CleanupEnabledBox.IsChecked == true; DeleteDaysBox.IsEnabled = enabled; StorageLimitBox.IsEnabled = enabled; CleanupIntervalBox.IsEnabled = enabled; }
}
