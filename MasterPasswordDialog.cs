using System.Windows;
using System.Windows.Controls;

namespace TimeVault;

public sealed class MasterPasswordDialog : Window
{
    private readonly PasswordBox _password = new();
    private readonly PasswordBox? _confirm;
    public string Password => _password.Password;

    public MasterPasswordDialog(bool setup)
    {
        Title = setup ? "设置软件主密码" : "解锁时光备份";
        Width = 390; Height = setup ? 280 : 220; ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var panel = new StackPanel { Margin = new Thickness(28) };
        panel.Children.Add(new TextBlock { Text = setup ? "设置软件主密码" : "请输入主密码", FontSize = 20, FontWeight = FontWeights.SemiBold });
        panel.Children.Add(new TextBlock { Text = setup ? "密码仅保存加盐哈希，无法找回。" : "主密码用于保护软件设置入口。", Margin = new Thickness(0, 8, 0, 16), Foreground = System.Windows.Media.Brushes.Gray, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(_password);
        if (setup) { _confirm = new PasswordBox { Margin = new Thickness(0, 12, 0, 0) }; panel.Children.Add(_confirm); }
        var actions = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
        var cancel = new System.Windows.Controls.Button { Content = "取消", Padding = new Thickness(16, 7, 16, 7), Margin = new Thickness(0, 0, 8, 0) }; cancel.Click += (_, _) => DialogResult = false;
        var ok = new System.Windows.Controls.Button { Content = setup ? "保存密码" : "解锁", Padding = new Thickness(16, 7, 16, 7) }; ok.Click += (_, _) => { if (Password.Length < 8) { System.Windows.MessageBox.Show("主密码至少需要 8 个字符。", "时光备份"); return; } if (setup && _confirm!.Password != Password) { System.Windows.MessageBox.Show("两次输入的密码不一致。", "时光备份"); return; } DialogResult = true; };
        actions.Children.Add(cancel); actions.Children.Add(ok); panel.Children.Add(actions); Content = panel;
    }
}
