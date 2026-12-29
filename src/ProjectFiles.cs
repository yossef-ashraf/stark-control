using System.Windows;
using System.Windows.Controls;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;
namespace Stark;
record FileEntry(string Name, string Type, long? Bytes, DateTime Modified)
{
    public static FileEntry From(FileSystemInfo f) => new(f.Name, f.Attributes.HasFlag(FileAttributes.ReparsePoint) ? "Link" : f is DirectoryInfo ? "Folder" : f.Extension, f is FileInfo file ? file.Length : null, f.LastWriteTime);
}
static class TextConfig
{
    public static void Validate(string root, string path)
    {
        if (!Inventory.Inside(path, root) || !Regex.IsMatch(Path.GetFileName(path), @"\A(?:Gemfile|\.(?:gitignore|editorconfig|htaccess)|[\w.-]+\.(rb|py|go|rs|java|cs|csproj|json|ini|toml|txt|yaml|yml|conf|md|xml|php|ts|tsx|js|jsx|mjs|cjs|css|scss|html|htm|sql|sh|ps1|bat|cmd|htaccess|editorconfig|gitignore|example|sample))\z", RegexOptions.IgnoreCase)) throw new IOException("Choose a supported project text file.");
        for (string? p = path; p != null && !p.Equals(root, StringComparison.OrdinalIgnoreCase); p = Path.GetDirectoryName(p))
            if (File.GetAttributes(p).HasFlag(FileAttributes.ReparsePoint)) throw new IOException("Editing through links is disabled.");
        var info = new FileInfo(path);
        if (info.Length > 524288 || Regex.IsMatch(info.Name, "secret|credential|password|private|^\\.env(?!\\.(example|sample)$)", RegexOptions.IgnoreCase)) throw new IOException("Large or sensitive file. Use your external editor.");
    }
    public static string Read(string root, string path)
    {
        Validate(root, path);
        var bytes = File.ReadAllBytes(path);
        string text = new UTF8Encoding(false, true).GetString(bytes);
        CheckText(text);
        return text;
    }
    static void CheckText(string text)
    {
        if (Encoding.UTF8.GetByteCount(text) > 524288) throw new IOException("Content exceeds 512 KiB. Use your external editor.");
        if (text.Contains('\0') || Regex.IsMatch(text, @"(?i)password|secret|token|api[_-]?key|private key|://[^/\s]+@")) throw new IOException("Binary or potentially sensitive content. Use your external editor.");
    }
    public static string Save(string root, string path, string original, string next)
    {
        CheckText(next);
        if (Read(root, path) != original) throw new IOException("Changed on disk. Reopen before editing.");
        if (path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) { using var json = JsonDocument.Parse(next.TrimStart('\uFEFF')); }
        var target = Path.Combine(Inventory.Home, "Backups", "edit-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(target);
        var backup = Path.Combine(target, Path.GetFileName(path) + ".bak");
        File.Copy(path, backup);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, next, new UTF8Encoding(false, true));
            if (Read(root, path) != original) throw new IOException("File changed during save.");
            File.Replace(temp, path, null);
        }
        finally { File.Delete(temp); }
        return backup;
    }
}
partial class Desktop
{
    void ProjectFiles(object s, RoutedEventArgs e) => Safe(() =>
    {
        var p = Selected!;
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(p.Folder)), current = root;
        var layout = new DockPanel { Margin = new Thickness(18) };
        var win = new Window { Title = p.Name + "   /   Files", Owner = this, Background = Background, Icon = Icon, Content = layout, Width = 880, Height = 560, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var address = new TextBlock { Margin = new Thickness(0, 0, 0, 12), TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold };
        DockPanel.SetDock(address, Dock.Top); layout.Children.Add(address);
        var bar = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) }; DockPanel.SetDock(bar, Dock.Top); layout.Children.Add(bar);
        var query = new TextBox { Width = 160, Padding = new Thickness(6), Margin = new Thickness(0, 0, 8, 0), ToolTip = "Filter names" }; bar.Children.Add(query);
        var grid = new DataGrid { IsReadOnly = true, CanUserAddRows = false, GridLinesVisibility = DataGridGridLinesVisibility.Horizontal, HorizontalGridLinesBrush = ColorOf("#EFE9E2"), RowHeight = 32, SelectionMode = DataGridSelectionMode.Single, HeadersVisibility = DataGridHeadersVisibility.Column, ColumnWidth = new DataGridLength(1, DataGridLengthUnitType.Star) };
        layout.Children.Add(grid);
        void ButtonFor(string name, Action action)
        {
            var b = new Button { Content = name, Style = (Style)FindResource(typeof(Button)) };
            b.Click += (_, _) => Safe(action); bar.Children.Add(b);
        }
        FileEntry[] rows = [];
        void FilterFiles() => grid.ItemsSource = rows.Where(x => x.Name.Contains(query.Text, StringComparison.OrdinalIgnoreCase)).ToList();
        int listing = 0;
        void ShowFolder(string dir) => Discover(async () =>
        {
            var request = ++listing;
            if (dir != root && (!Inventory.Inside(dir, root) || File.GetAttributes(dir).HasFlag(FileAttributes.ReparsePoint))) throw new IOException("Links stay outside this view.");
            var result = await Task.Run(() => new DirectoryInfo(dir).EnumerateFileSystemInfos().Select(FileEntry.From).OrderByDescending(x => x.Type == "Folder").ThenBy(x => x.Name).ToArray());
            if (request != listing || !win.IsVisible) return;
            rows = result;
            current = dir; address.Text = current; query.Clear(); FilterFiles();
        });
        query.TextChanged += (_, _) => FilterFiles();
        string SelectedPath() => grid.SelectedItem is FileEntry f ? Path.Combine(current, f.Name) : current;
        void OpenEntry()
        {
            if (grid.SelectedItem is not FileEntry row) return;
            var path = SelectedPath();
            if (row.Type == "Folder") { ShowFolder(path); return; }
            var before = TextConfig.Read(root, path);
            var edit = new DockPanel { Margin = new Thickness(16) };
            var dialog = new Window { Owner = win, Title = row.Name, Background = Background, Icon = Icon, Content = edit, Width = 750, Height = 500, WindowStartupLocation = WindowStartupLocation.CenterOwner };
            var actions = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) }; DockPanel.SetDock(actions, Dock.Top); edit.Children.Add(actions);
            var box = new TextBox { FlowDirection = FlowDirection.LeftToRight, AcceptsReturn = true, AcceptsTab = true, Text = before.TrimStart('\uFEFF'), FontFamily = new System.Windows.Media.FontFamily("Consolas"), HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(10) };
            edit.Children.Add(box);
            bool changed = false;
            box.TextChanged += (_, _) => { changed = true; dialog.Title = row.Name + " *"; };
            dialog.Closing += (_, args) => { if (changed && Notice.Show(dialog, "Discard edits?", row.Name, MessageBoxButton.YesNo) != MessageBoxResult.Yes) args.Cancel = true; };
            var search = new TextBox { Width = 180, Padding = new Thickness(5), Margin = new Thickness(0, 0, 8, 0) }; actions.Children.Add(search);
            void Tool(string title, Action action)
            {
                var b = new Button { Content = title, Style = (Style)FindResource(typeof(Button)) }; b.Click += (_, _) => Safe(action); actions.Children.Add(b);
            }
            Tool("Find next", () =>
            {
                var pos = box.Text.IndexOf(search.Text, box.SelectionStart + box.SelectionLength, StringComparison.OrdinalIgnoreCase);
                if (pos < 0) pos = box.Text.IndexOf(search.Text, StringComparison.OrdinalIgnoreCase);
                if (pos >= 0) { box.Focus(); box.Select(pos, search.Text.Length); box.ScrollToLine(box.GetLineIndexFromCharacterIndex(pos)); }
            });
            Tool("Revert", () => { box.Text = before.TrimStart('\uFEFF'); changed = false; dialog.Title = row.Name; });
            Tool("Save with backup", () =>
            {
                if (!changed) return;
                var next = (before.StartsWith('\uFEFF') ? "\uFEFF" : "") + box.Text.ReplaceLineEndings(before.Contains("\r\n") ? "\r\n" : "\n");
                if (Notice.Show(dialog, "Back up and replace " + path + "?", row.Name, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                var backup = TextConfig.Save(root, path, before, next);
                changed = false; dialog.Close(); ShowFolder(current); Notice.Show(win, "Saved. Original at " + backup);
            });
            dialog.ShowDialog();
        }
        grid.MouseDoubleClick += (_, _) => Safe(OpenEntry);
        ButtonFor("Up", () => { if (current != root) ShowFolder(Path.GetDirectoryName(current)!); });
        ButtonFor("Open", OpenEntry);
        ButtonFor("VS Code", () => Shell("vscode://file/" + SelectedPath().Replace('\\', '/')));
        ButtonFor("Explorer", () => Shell(current));
        ButtonFor("Copy path", () => Clipboard.SetText(SelectedPath()));
        ButtonFor("Terminal", () => Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/D") { UseShellExecute = true, WorkingDirectory = current }));
        ButtonFor("Warp", () =>
        {
            using var entry = Registry.ClassesRoot.OpenSubKey("warp");
            if (entry?.GetValue("URL Protocol") == null) throw new IOException("Warp URI handler unavailable.");
            Shell("warp://action/new_tab?path=" + Uri.EscapeDataString(current));
        });
        ShowFolder(root); win.ShowDialog();
    });
}
