using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace MacLike
{
    public class SearchResult
    {
        public string Title { get; set; }
        public string Subtitle { get; set; }
        public string Kind { get; set; }
        public ImageSource Icon { get; set; }
        public string Glyph { get; set; }
        public string Path { get; set; }
        public string Args { get; set; }
        public Action Run { get; set; }
        internal string Key;   // tên đã bỏ dấu, chữ thường
        internal int Rank;     // ưu tiên loại: app < settings < file
    }

    public partial class SpotlightWindow : Window
    {
        private List<SearchResult> _index = new();
        private DateTime _indexedAt = DateTime.MinValue;
        private bool _indexing;

        public SpotlightWindow()
        {
            InitializeComponent();
            SourceInitialized += (s, e) => Native.MakeToolWindow(new WindowInteropHelper(this).Handle, noActivate: false);
            Deactivated += (s, e) => HideSpotlight();
            _ = BuildIndexAsync();
        }

        public void ShowSpotlight()
        {
            ApplyTheme();
            Query.Text = "";
            Results.ItemsSource = null;
            Results.Visibility = Visibility.Collapsed;
            Divider.Visibility = Visibility.Collapsed;
            Left = (SystemParameters.PrimaryScreenWidth - Width) / 2;
            Top = SystemParameters.PrimaryScreenHeight * 0.2;
            Show();
            Activate();
            Native.SetForegroundWindow(new WindowInteropHelper(this).Handle);
            Query.Focus();
            Keyboard.Focus(Query);
            if ((DateTime.Now - _indexedAt).TotalMinutes > 10) _ = BuildIndexAsync();
        }

        public void HideSpotlight() => Hide();

        private void ApplyTheme()
        {
            bool dark = Config.Current.DarkMode;
            Card.Background = new SolidColorBrush(dark ? Color.FromArgb(0xF0, 0x2A, 0x2A, 0x2E) : Color.FromArgb(0xF2, 0xF5, 0xF5, 0xF7));
            var fg = dark ? Brushes.White : new SolidColorBrush(Color.FromRgb(0x1D, 0x1D, 0x1F));
            Query.Foreground = fg;
            Placeholder.Foreground = fg;
            SearchGlyph.Foreground = fg;
            Results.Foreground = fg;
        }

        // ================== Lập chỉ mục ==================

        private async Task BuildIndexAsync()
        {
            if (_indexing) return;
            _indexing = true;
            var list = await Task.Run(() =>
            {
                var items = new List<SearchResult>();
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                // 1) Ứng dụng trong Start Menu
                foreach (var root in new[]
                         {
                             Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu),
                             Environment.GetFolderPath(Environment.SpecialFolder.StartMenu)
                         })
                {
                    foreach (var f in SafeFiles(root, "*.lnk", 6, 3000))
                    {
                        string name = System.IO.Path.GetFileNameWithoutExtension(f);
                        if (name.Contains("uninstall", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Gỡ cài đặt")) continue;
                        if (!seen.Add(name)) continue;
                        items.Add(new SearchResult { Title = name, Subtitle = "Ứng dụng", Kind = "Ứng dụng", Path = f, Rank = 0 });
                    }
                }

                // 2) Trang cài đặt Windows
                foreach (var (title, uri) in SettingsPages)
                    items.Add(new SearchResult { Title = title, Subtitle = "Cài đặt hệ thống", Kind = "Cài đặt", Path = uri, Glyph = "", Rank = 1 });

                // 3) Thư mục quen thuộc
                foreach (var (title, shell) in new[]
                         {
                             ("Tải về", "shell:Downloads"), ("Tài liệu", "shell:Personal"), ("Màn hình nền", "shell:Desktop"),
                             ("Ảnh", "shell:My Pictures"), ("Nhạc", "shell:My Music"), ("Video", "shell:My Video"),
                             ("Thùng rác", "shell:RecycleBinFolder"), ("Máy tính này", "shell:MyComputerFolder")
                         })
                    items.Add(new SearchResult { Title = title, Subtitle = shell, Kind = "Thư mục", Path = "explorer.exe", Args = shell, Glyph = "", Rank = 1 });

                // 4) File gần đây ở Desktop, Documents, Downloads
                string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                foreach (var dir in new[]
                         {
                             Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
                             Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                             System.IO.Path.Combine(home, "Downloads")
                         })
                {
                    foreach (var f in SafeFiles(dir, "*", 3, 4000))
                        items.Add(new SearchResult { Title = System.IO.Path.GetFileName(f), Subtitle = f, Kind = "Tệp", Path = f, Rank = 2 });
                }

                foreach (var i in items) i.Key = Normalize(i.Title);
                return items;
            });
            _index = list;
            _indexedAt = DateTime.Now;
            _indexing = false;
        }

        private static IEnumerable<string> SafeFiles(string root, string pattern, int depth, int max)
        {
            var result = new List<string>();
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return result;
            var stack = new Stack<(string, int)>();
            stack.Push((root, 0));
            while (stack.Count > 0 && result.Count < max)
            {
                var (dir, d) = stack.Pop();
                try
                {
                    foreach (var f in Directory.EnumerateFiles(dir, pattern))
                    {
                        var fi = new FileInfo(f);
                        if ((fi.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
                        if (fi.Name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                        result.Add(f);
                        if (result.Count >= max) break;
                    }
                    if (d < depth)
                        foreach (var sub in Directory.EnumerateDirectories(dir))
                        {
                            var di = new DirectoryInfo(sub);
                            if ((di.Attributes & (FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint)) != 0) continue;
                            if (di.Name is "node_modules" or ".git") continue;
                            stack.Push((sub, d + 1));
                        }
                }
                catch { }
            }
            return result;
        }

        private static readonly (string, string)[] SettingsPages =
        {
            ("Wi-Fi", "ms-settings:network-wifi"), ("Bluetooth", "ms-settings:bluetooth"), ("Màn hình", "ms-settings:display"),
            ("Âm thanh", "ms-settings:sound"), ("Hình nền", "ms-settings:personalization-background"),
            ("Màu sắc", "ms-settings:colors"), ("Chủ đề", "ms-settings:themes"), ("Pin", "ms-settings:batterysaver"),
            ("Ứng dụng", "ms-settings:appsfeatures"), ("Windows Update", "ms-settings:windowsupdate"),
            ("Ngày và giờ", "ms-settings:dateandtime"), ("Ngôn ngữ", "ms-settings:regionlanguage"),
            ("Chuột", "ms-settings:mousetouchpad"), ("Bàn di chuột (Touchpad)", "ms-settings:devices-touchpad"),
            ("Máy in", "ms-settings:printers"), ("Tài khoản", "ms-settings:yourinfo"), ("Quyền riêng tư", "ms-settings:privacy"),
            ("Nguồn và ngủ", "ms-settings:powersleep"), ("Lưu trữ", "ms-settings:storagesense"),
            ("Thông báo", "ms-settings:notifications"), ("Giới thiệu về máy này", "ms-settings:about"),
            ("Control Panel", "control.exe"), ("Trình quản lý tác vụ (Task Manager)", "taskmgr.exe"),
            ("Trình quản lý thiết bị", "devmgmt.msc"), ("Phông chữ", "ms-settings:fonts"),
        };

        /// <summary>Bỏ dấu tiếng Việt + chữ thường để tìm "cai dat" vẫn ra "Cài đặt".</summary>
        public static string Normalize(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var formD = s.ToLowerInvariant().Replace('đ', 'd').Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(formD.Length);
            foreach (var c in formD)
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
            return sb.ToString();
        }

        // ================== Tìm kiếm ==================

        private static readonly Regex MathRx = new(@"^[\d\s\.\,\+\-\*\/\(\)%x×÷^]+$");

        private void Query_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            string q = Query.Text.Trim();
            Placeholder.Visibility = Query.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (q.Length == 0)
            {
                Results.ItemsSource = null;
                Results.Visibility = Visibility.Collapsed;
                Divider.Visibility = Visibility.Collapsed;
                return;
            }

            var results = new List<SearchResult>();

            // Máy tính bỏ túi
            if (MathRx.IsMatch(q) && q.IndexOfAny("+-*/x×÷%^".ToCharArray()) > 0)
            {
                var val = Calc(q);
                if (val != null)
                    results.Add(new SearchResult
                    {
                        Title = "= " + val, Subtitle = "Enter để sao chép kết quả", Kind = "Máy tính", Glyph = "",
                        Run = () => Clipboard.SetText(val)
                    });
            }

            string nq = Normalize(q);
            var words = nq.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var scored = new List<(SearchResult r, int score)>();
            foreach (var item in _index)
            {
                int score = Score(item.Key, nq, words);
                if (score > 0) scored.Add((item, score - item.Rank * 15));
            }
            foreach (var (r, _) in scored.OrderByDescending(x => x.score).ThenBy(x => x.r.Title.Length).Take(9))
            {
                r.Icon ??= r.Glyph == null ? IconCache.Get(r.Path, 64) : null;
                results.Add(r);
            }

            // Tìm trên web
            results.Add(new SearchResult
            {
                Title = "Tìm \"" + q + "\" trên web", Subtitle = "Google", Kind = "Web", Glyph = "",
                Run = () => RunningApps.Launch("https://www.google.com/search?q=" + Uri.EscapeDataString(q))
            });

            Results.ItemsSource = results;
            Results.SelectedIndex = 0;
            Results.Visibility = Visibility.Visible;
            Divider.Visibility = Visibility.Visible;
        }

        private static int Score(string key, string q, string[] words)
        {
            if (key == q) return 1000;
            if (key.StartsWith(q)) return 800 - key.Length;
            // Khớp đầu từ, ví dụ "vs" -> "Visual Studio"
            var parts = key.Split(new[] { ' ', '-', '_', '.' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Any(p => p.StartsWith(q))) return 600 - key.Length;
            string initials = new string(parts.Where(p => p.Length > 0).Select(p => p[0]).ToArray());
            if (q.Length >= 2 && initials.StartsWith(q)) return 500;
            if (words.All(w => key.Contains(w))) return 300 - key.Length;
            return 0;
        }

        private static string Calc(string expr)
        {
            try
            {
                string e = expr.Replace("×", "*").Replace("x", "*").Replace("÷", "/").Replace(",", ".");
                if (e.Contains('^')) return null;
                e = Regex.Replace(e, @"(\d+(\.\d+)?)%", "($1/100)");
                var v = new DataTable().Compute(e, null);
                double d = Convert.ToDouble(v, CultureInfo.InvariantCulture);
                if (double.IsInfinity(d) || double.IsNaN(d)) return null;
                return d.ToString("#,0.##########", new CultureInfo("vi-VN"));
            }
            catch { return null; }
        }

        // ================== Điều khiển ==================

        private void Query_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            int n = Results.Items.Count;
            switch (e.Key)
            {
                case Key.Escape:
                    if (Query.Text.Length > 0) Query.Text = ""; else HideSpotlight();
                    e.Handled = true;
                    break;
                case Key.Down:
                    if (n > 0) { Results.SelectedIndex = (Results.SelectedIndex + 1) % n; Results.ScrollIntoView(Results.SelectedItem); }
                    e.Handled = true;
                    break;
                case Key.Up:
                    if (n > 0) { Results.SelectedIndex = (Results.SelectedIndex - 1 + n) % n; Results.ScrollIntoView(Results.SelectedItem); }
                    e.Handled = true;
                    break;
                case Key.Enter:
                    if (Results.SelectedItem is SearchResult r)
                    {
                        // Ctrl+Enter: mở thư mục chứa file
                        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && r.Path != null && File.Exists(r.Path))
                            RunningApps.Launch("explorer.exe", "/select,\"" + r.Path + "\"");
                        else Execute(r);
                    }
                    e.Handled = true;
                    break;
            }
        }

        private void Results_MouseUp(object sender, MouseButtonEventArgs e)
        {
            if (Results.SelectedItem is SearchResult r && e.ClickCount == 1) Execute(r);
        }

        private void Execute(SearchResult r)
        {
            HideSpotlight();
            if (r.Run != null) r.Run();
            else if (r.Path != null)
            {
                if (r.Path.EndsWith(".msc", StringComparison.OrdinalIgnoreCase)) RunningApps.Launch("mmc.exe", r.Path);
                else RunningApps.Launch(r.Path, r.Args);
            }
        }
    }
}
