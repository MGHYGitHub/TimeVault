using Forms = System.Windows.Forms;

namespace TimeVault;

public sealed class TrayService : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    public event Action? ShowRequested;
    public event Action? LockRequested;
    public event Action? ExitRequested;

    public TrayService()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("显示时光备份", null, (_, _) => ShowRequested?.Invoke());
        menu.Items.Add("锁定软件界面", null, (_, _) => LockRequested?.Invoke());
        menu.Items.Add("退出", null, (_, _) => ExitRequested?.Invoke());
        _icon = new Forms.NotifyIcon
        {
            Text = "时光备份 TimeVault",
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? System.Drawing.SystemIcons.Information,
            ContextMenuStrip = menu,
            Visible = true
        };
        _icon.DoubleClick += (_, _) => ShowRequested?.Invoke();
    }

    public void Notify(string title, string text, bool error = false)
    {
        _icon.BalloonTipTitle = title;
        _icon.BalloonTipText = text;
        _icon.BalloonTipIcon = error ? Forms.ToolTipIcon.Error : Forms.ToolTipIcon.Info;
        _icon.ShowBalloonTip(5000);
    }

    public void Dispose() => _icon.Dispose();
}
