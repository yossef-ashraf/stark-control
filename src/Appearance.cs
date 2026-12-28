using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
namespace Stark;

static class Appearance
{
    public static bool Dark { get; private set; }
    public static bool Rtl { get; private set; }
    internal static event Action? Changed;

    static readonly Dictionary<string, string> Arabic = new()
    {
        ["Dashboard"] = "لوحة التحكم",
        ["Applications"] = "التطبيقات",
        ["Create project"] = "إنشاء مشروع",
        ["Services & containers"] = "الخدمات والحاويات",
        ["Running"] = "قيد التشغيل",
        ["Logs"] = "السجلات",
        ["Runtimes"] = "بيئات التشغيل",
        ["Databases"] = "قواعد البيانات",
        ["Ports"] = "المنافذ",
        ["DNS & HTTPS"] = "النطاقات والشهادات",
        ["Mail"] = "البريد",
        ["Packages"] = "الحزم",
        ["Backups"] = "النسخ الاحتياطية",
        ["Diagnostics"] = "التشخيص",
        ["ENVIRONMENT"] = "البيئة",
        ["Drivers"] = "المشغّلات",
        ["Settings"] = "الإعدادات",
        ["Close"] = "إغلاق",
        ["Yes"] = "نعم",
        ["No"] = "لا",
        ["Cancel"] = "إلغاء",
        ["Copy"] = "نسخ",
        ["Start"] = "تشغيل",
        ["Stop"] = "إيقاف",
        ["Restart"] = "إعادة التشغيل",
        ["Open"] = "فتح",
        ["Files"] = "الملفات",
        ["Terminal"] = "الطرفية",
        ["Editor"] = "المحرر",
        ["Notifications"] = "الإشعارات",
        ["System health"] = "حالة النظام",
        ["Export report"] = "تصدير التقرير",
        ["Share profiles"] = "مشاركة الإعدادات",
        ["JSON formatter"] = "تنسيق JSON",
        ["Save project"] = "حفظ المشروع",
        ["＋  Add project"] = "＋  إضافة مشروع",
        ["Confirm action"] = "تأكيد الإجراء",
        ["Appearance"] = "المظهر واللغة",
        ["Theme"] = "المظهر",
        ["Language"] = "اللغة",
        ["Direct"] = "مباشر",
        ["Refresh"] = "تحديث",
        ["Remove"] = "إزالة",
        ["Scan folder"] = "فحص مجلد",
        ["Folder"] = "المجلد",
        ["Search projects…"] = "ابحث عن مشروع…",
        ["Filter by name, path, or port…"] = "التصفية بالاسم أو المسار أو المنفذ…",
        ["Start projects…"] = "تشغيل المشاريع…",
        ["Stop all"] = "إيقاف الكل",
        ["▶  Start"] = "▶  تشغيل",
        ["▶ Start"] = "▶ تشغيل",
        ["■ Stop"] = "■ إيقاف",
        ["Start All"] = "تشغيل الكل",
        ["Stop All"] = "إيقاف الكل",
        ["Show logs"] = "عرض السجلات",
        ["Hide logs"] = "إخفاء السجلات",
        ["Open ↗"] = "فتح ↗",
        ["SYSTEM"] = "النظام",
        ["WORKSPACE"] = "مساحة العمل",
        ["Select all"] = "تحديد الكل",
        ["Clear"] = "مسح",
        ["Find a project or framework"] = "ابحث عن مشروع أو إطار عمل",
        ["No matching projects"] = "لا توجد مشاريع مطابقة",
        ["Add a project folder to get started."] = "أضف مجلد مشروع للبدء.",
        ["No running applications"] = "لا توجد تطبيقات قيد التشغيل",
        ["Windows services"] = "خدمات Windows",
        ["Services   /   Containers"] = "الخدمات والحاويات",
        ["Start Docker"] = "تشغيل Docker",
        ["Discover"] = "اكتشاف",
        ["Compose"] = "Compose",
        ["Resources"] = "الموارد",
        ["Health"] = "الحالة",
        ["Create"] = "إنشاء",
        ["Open UI ↗"] = "فتح الواجهة ↗",
        ["Copy Address"] = "نسخ العنوان",
        ["Instance name"] = "اسم النسخة",
        ["Image and version"] = "الصورة والإصدار",
        ["Loopback port"] = "المنفذ المحلي",
        ["Database password • visible to Docker administrators"] = "كلمة مرور قاعدة البيانات • يمكن لمسؤولي Docker الاطلاع عليها",
        ["Docker Desktop • Linux containers • local engine only"] = "Docker Desktop • حاويات لينكس على المحرك المحلي",
        ["Removal keeps named volumes. Use the instance name without the stark- prefix."] = "تظل وحدات التخزين بعد الإزالة. أدخل اسم النسخة دون بادئة stark-.",
        ["Runtime drivers"] = "مشغلات بيئات التطوير",
        ["Runtime"] = "بيئة التشغيل",
        ["Framework / template"] = "إطار العمل أو القالب",
        ["Action"] = "الإجراء",
        ["Run in terminal"] = "تنفيذ في الطرفية",
        ["Initialize Git after creation"] = "تهيئة Git بعد الإنشاء",
        ["Open driver folder"] = "فتح مجلد المشغلات",
        ["Edit custom drivers • restart to reload"] = "تعديل المشغلات المخصصة • أعد التشغيل لتحديثها",
        ["Project settings"] = "إعدادات المشروع",
        ["Project name"] = "اسم المشروع",
        ["Local domain (.test)"] = "النطاق المحلي (.test)",
        ["Additional .test domains (comma separated)"] = "نطاقات إضافية مفصولة بفواصل",
        ["Category (optional)"] = "التصنيف (اختياري)",
        ["Project type / stack"] = "نوع المشروع",
        ["Preferred port (0 = Auto)"] = "المنفذ المفضل (0 للاختيار التلقائي)",
        ["Package manager"] = "مدير الحزم",
        ["Set variable"] = "حفظ المتغير",
        ["Remove variable"] = "حذف المتغير",
        ["Environment variables • encrypted for this Windows account"] = "متغيرات البيئة • مشفرة لحساب Windows الحالي",
        ["Save"] = "حفظ",
        ["Error"] = "خطأ",
        ["Retry"] = "إعادة المحاولة",
        ["Browse…"] = "استعراض…",
        ["Stark Control   /   Dashboard"] = "Stark Control   /   لوحة التحكم",
        ["Working…"] = "جارٍ التنفيذ…",
        ["Preferences saved"] = "تم حفظ التفضيلات",
        ["No notifications this session."] = "لا توجد إشعارات في هذه الجلسة.",
        ["Report exported"] = "تم تصدير التقرير",
        ["System"] = "النظام",
        ["Light"] = "فاتح",
        ["Dark"] = "داكن",
        ["Port"] = "المنفذ",
        ["Set default"] = "تعيين افتراضي",
        ["Assign…"] = "تعيين…",
        ["Extensions"] = "الإضافات",
        ["Base port"] = "المنفذ الأساسي",
        ["Format JSON"] = "تنسيق JSON",
        ["Stopped"] = "متوقف",
        ["Failed"] = "فشل",
        ["Starting"] = "جارٍ التشغيل",
        ["Stopping"] = "جارٍ الإيقاف",
        ["Stopping…"] = "جارٍ الإيقاف…",
        ["Start after creation"] = "تشغيل بعد الإنشاء",
        ["Local Database Services"] = "خدمات قواعد البيانات المحلية",
        ["Local DNS & HTTPS"] = "النطاقات المحلية وHTTPS",
        ["Enable HTTPS"] = "تفعيل HTTPS",
        ["Disable HTTPS"] = "تعطيل HTTPS",
        ["Trust Local CA"] = "تثبيت الشهادة المحلية",
        ["Remove Local CA"] = "إزالة الشهادة المحلية",
        ["Sync hosts"] = "مزامنة hosts",
        ["View hosts"] = "عرض hosts",
        ["Copy URL"] = "نسخ الرابط",
        ["Config"] = "الإعدادات",
        ["Data folder"] = "مجلد البيانات",
        ["Restore dump"] = "استعادة نسخة",
        ["Back up"] = "نسخ احتياطي",
        ["Start Mailpit"] = "تشغيل Mailpit",
        ["Open Inbox ↗"] = "فتح الصندوق ↗",
        ["Send Test"] = "إرسال تجريبي",
        ["Copy .env"] = "نسخ .env",
        ["Create snapshot"] = "إنشاء لقطة",
        ["Restore catalog"] = "استعادة القائمة",
        ["Download ↗"] = "تحميل ↗",
        ["TablePlus ↗"] = "TablePlus ↗",
        ["Inbox ↗"] = "الصندوق ↗"
    };
    static readonly Dictionary<string, string> Reverse = Arabic.GroupBy(x => x.Value).ToDictionary(g => g.Key, g => g.First().Key);
    public static string T(string key) => Rtl ? Arabic.GetValueOrDefault(key, key) : Reverse.GetValueOrDefault(key, key);
    static string mode = "System";

    public static string Color(string value) => !Dark ? value : value.ToUpperInvariant() switch
    {
        "#FFFFFF" or "#FFFDF9" or "#FCFBF9" or "#FAF7F2" => "#1D2531",
        "#F7F3EE" or "#F7F2EC" or "#F4EFE9" or "#F3EFE9" or "#EDE7DF" or "#F1EBE3" => "#242E3D",
        "#EFDCD1" or "#FFF9F5" or "#FFF7F2" => "#3E2C25",
        "#1C1917" or "#39322D" or "#2F2925" or "#1A1816" or "#413933" => "#F1F5FA",
        "#655B53" or "#776358" or "#6F655C" or "#857B72" or "#796F67" or "#82756A" or "#57504A" => "#BCC6D6",
        "#9F523B" or "#A4573F" or "#9A5038" => "#F4B092",
        "#DDD5CA" or "#E6DFD6" or "#E5DED6" or "#E4DCD2" or "#E7DED3" => "#364457",
        "#B9D7BE" => "#2B5E45",
        "#E6F4EC" or "#E3F2E8" or "#E0F0E4" or "#E2F2E8" => "#1A382B",
        "#1F6E4A" or "#23704F" or "#1F6B48" => "#6CD6A2",
        "#FCECEB" or "#FCE8E6" => "#3E2226",
        "#EFC5C2" => "#6B3439",
        "#B13932" => "#F28B82",
        "#FBF0DF" or "#F8EAD8" or "#F2E6DA" => "#3B2E1E",
        "#E9CFA9" => "#6A5030",
        "#9A5B13" or "#81582C" => "#F4C27A",
        "#E1ECF8" or "#E3ECF7" or "#E0F2FE" or "#DCF0F5" => "#1E3248",
        "#2B5E9E" or "#2A5885" or "#0369A1" or "#1B6B82" => "#88C0F7",
        "#E6E4F5" or "#F3E5F5" => "#2D2742",
        "#4A438A" or "#6A3287" => "#C6B7FA",
        "#F5E4DC" => "#3B2721",
        "#9A4226" => "#F4A484",
        _ => value
    };

    public static void Initialize(Application app)
    {
        Apply(AppSettings.Load());
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((sender, _) => Refresh((Window)sender)), true);
        EventManager.RegisterClassHandler(typeof(Button), FrameworkElement.LoadedEvent, new RoutedEventHandler((sender, _) => Paint((Button)sender)), true);
        EventManager.RegisterClassHandler(typeof(TextBlock), FrameworkElement.LoadedEvent, new RoutedEventHandler((sender, _) => Paint((TextBlock)sender)), true);
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += (_, _) =>
        {
            if (mode == "System" && !app.Dispatcher.HasShutdownStarted)
                app.Dispatcher.InvokeAsync(() => { Palette(app); Changed?.Invoke(); });
        };
    }

    static void Paint(DependencyObject node)
    {
        if (node is Window w)
        {
            w.FlowDirection = Rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            w.SetResourceReference(Control.BackgroundProperty, "BgCanvas");
            w.SetResourceReference(Control.ForegroundProperty, "TextPrimary");
            w.Title = T(w.Title);
        }
        if (node is Button { Content: string label } b && !System.Windows.Data.BindingOperations.IsDataBound(b, ContentControl.ContentProperty))
        {
            var next = T(label);
            if (next != label) b.Content = next;
        }
        if (node is TextBlock t && !System.Windows.Data.BindingOperations.IsDataBound(t, TextBlock.TextProperty))
        {
            var next = T(t.Text);
            if (next != t.Text) t.Text = next;
        }
    }

    internal static void Refresh(DependencyObject node)
    {
        var seen = new HashSet<DependencyObject>();
        void Walk(DependencyObject current)
        {
            if (!seen.Add(current)) return;
            Paint(current);
            if (current is Visual)
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(current); i++)
                    Walk(VisualTreeHelper.GetChild(current, i));
            foreach (var child in LogicalTreeHelper.GetChildren(current).OfType<DependencyObject>())
                Walk(child);
        }
        Walk(node);
    }

    internal static void Apply(AppSettings prefs)
    {
        mode = prefs.Theme;
        Rtl = prefs.Language == "ar";
        var app = Application.Current;
        Palette(app);
        foreach (var w in app.Windows.OfType<Window>().ToArray()) Refresh(w);
        Changed?.Invoke();
    }

    static void Palette(Application app)
    {
        Dark = mode == "Dark" || (mode == "System" && Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0);
        foreach (var (key, value) in new Dictionary<string, string>
        {
            ["BgCanvas"] = "#11161E",
            ["BgSidebar"] = "#161C26",
            ["BgCard"] = "#1D2531",
            ["BgSurfaceSubtle"] = "#242E3D",
            ["BgHover"] = "#2C3748",
            ["BgSelected"] = "#3E2C25",
            ["BorderSubtle"] = "#2F3C4E",
            ["BorderStrong"] = "#49586E",
            ["TextPrimary"] = "#F1F5FA",
            ["TextSecondary"] = "#C5CFE0",
            ["TextMuted"] = "#95A3B8",
            ["AccentTextBrush"] = "#F4B092"
        })
        {
            if (Dark) app.Resources[key] = new BrushConverter().ConvertFromString(value);
            else app.Resources.Remove(key);
        }
    }

    public static void Choose(Window owner, AppSettings prefs)
    {
        var layout = new StackPanel { Margin = new Thickness(24) };
        var w = new Window { Title = "Appearance", Owner = owner, Content = layout, Width = 400, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        layout.Children.Add(new TextBlock { Text = "Theme", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
        var theme = new ComboBox { ItemsSource = new[] { "Light", "Dark", "System" }, SelectedItem = prefs.Theme };
        layout.Children.Add(theme);
        layout.Children.Add(new TextBlock { Text = "Language", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 14, 0, 6) });
        var language = new ComboBox { ItemsSource = new[] { "English", "العربية" }, SelectedIndex = prefs.Language == "ar" ? 1 : 0 };
        layout.Children.Add(language);
        var save = new Button { Content = "Save", Style = (Style)Application.Current.FindResource("Primary"), Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 18, 0, 0) };
        layout.Children.Add(save);
        save.Click += (_, _) =>
        {
            try
            {
                prefs.Theme = (string)theme.SelectedItem;
                prefs.Language = language.SelectedIndex == 1 ? "ar" : "en";
                prefs.Save();
                Apply(prefs);
                w.Close();
                Notice.Toast(owner, "Preferences saved");
            }
            catch (Exception ex) { Notice.Error(w, ex.Message); }
        };
        w.ShowDialog();
    }
}
