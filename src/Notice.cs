using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
namespace Stark;

static class Notice
{
    public static readonly System.Collections.ObjectModel.ObservableCollection<string> History = [];
    static Brush Brush(string hex) => (Brush)new BrushConverter().ConvertFromString(Appearance.Color(hex))!;
    internal static string Preview(string text)
    {
        var safe = Regex.Replace(text, @"(?i)(password|secret|token|api[_-]?key|authorization|private key)(\s*[:=]\s*|\s+).*$", "$1=[hidden]", RegexOptions.Multiline);
        return Regex.Replace(safe, @"://[^/\s]+@", "://[hidden]@");
    }
    static string Record(string kind, string text)
    {
        var safe = Regex.Replace(text, @"(?im)^.*(password|secret|token|api[_-]?key|authorization|private key|://[^/ ]+@).*$", "[sensitive line hidden]");
        History.Insert(0, $"{DateTime.Now:T}   {kind}   {safe}");
        if (History.Count > 100) History.RemoveAt(100);
        return safe;
    }
    public static MessageBoxResult Show(string message, string title = "Stark Control") => Show(Application.Current?.MainWindow, message, title);
    public static void Error(Window owner, string message) => Show(owner, message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
    public static MessageBoxResult Show(Window? owner, string message, string title = "Stark Control", MessageBoxButton buttons = MessageBoxButton.OK, MessageBoxImage icon = MessageBoxImage.None, MessageBoxResult fallback = MessageBoxResult.No)
    {
        var question = buttons != MessageBoxButton.OK;
        var error = icon == MessageBoxImage.Error;
        var safe = Record(question ? "Confirm" : title, message);
        if (question) safe = Preview(message);
        var panel = new StackPanel { Margin = new Thickness(22) };
        var dialog = new Window
        {
            Title = Appearance.T(title),
            Width = 460,
            SizeToContent = SizeToContent.Height,
            Content = panel,
            ShowInTaskbar = false,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterScreen
        };
        if (owner?.IsVisible == true) { dialog.Owner = owner; dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner; }
        panel.Children.Add(new TextBlock
        {
            Text = Appearance.T(question ? "Confirm action" : title),
            FontSize = 18,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush(error ? "#B13932" : "#1F6E4A")
        });
        var body = new TextBox
        {
            Text = safe,
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            MaxHeight = 290,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Margin = new Thickness(0, 12, 0, 16)
        };
        body.SetResourceReference(Control.ForegroundProperty, "TextPrimary");
        panel.Children.Add(body);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        panel.Children.Add(actions);
        var result = buttons == MessageBoxButton.YesNoCancel ? MessageBoxResult.Cancel : fallback;
        void Add(string label, Action click, bool cancel = false, bool primary = false)
        {
            var b = new Button { Content = Appearance.T(label), Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(4), IsCancel = cancel };
            if (primary) b.Style = (Style)Application.Current.FindResource("Primary");
            b.Click += (_, _) => click();
            actions.Children.Add(b);
        }
        Add("Copy", () => { try { Clipboard.SetText(safe); } catch (System.Runtime.InteropServices.COMException) { Record("Warning", "Clipboard unavailable"); } });
        if (question)
        {
            if (buttons == MessageBoxButton.YesNoCancel) Add("Cancel", dialog.Close, true);
            Add("No", () => { result = MessageBoxResult.No; dialog.Close(); }, buttons == MessageBoxButton.YesNo);
            Add("Yes", () => { result = MessageBoxResult.Yes; dialog.Close(); }, false, true);
        }
        else Add("Close", () => { result = MessageBoxResult.OK; dialog.Close(); }, true, true);
        dialog.ShowDialog();
        return result;
    }

    public static void Toast(Window owner, string text)
    {
        var msg = Appearance.T(text);
        var content = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0x1F, 0x6E, 0x4A)),
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(16, 12, 16, 12),
            Child = new TextBlock { Text = Record("Success", msg), Foreground = Brushes.White, FontWeight = FontWeights.Medium, TextWrapping = TextWrapping.Wrap }
        };
        var popup = new Window
        {
            Owner = owner,
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            ShowActivated = false,
            ShowInTaskbar = false,
            SizeToContent = SizeToContent.Height,
            Width = 340,
            Left = Appearance.Rtl ? owner.Left + 24 : owner.Left + Math.Max(24, owner.ActualWidth - 364),
            Top = owner.Top + 52,
            Content = content
        };
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        timer.Tick += (_, _) => popup.Close();
        popup.Closed += (_, _) => timer.Stop();
        popup.Show();
        timer.Start();
    }
}
