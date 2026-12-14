using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
using MarkLite.Models;
using MarkLite.Services;
using Microsoft.Win32;

namespace MarkLite;

public partial class MainWindow : Window
{
    private readonly UserStore store = new();
    private readonly string[] arguments;
    private readonly SemaphoreSlim queue = new(1, 1);
    private HistoryItem[] items = [];
    private readonly EditorBridge editor = new();
    private readonly MarkdownFile.Document?[] documents = new MarkdownFile.Document?[4];
    private int active = 1;
    private bool closing, allowClose;
    private readonly HashSet<int> unsaved = [];
    private Mutex? upgradeGuard;
    private string? current => documents[active]?.Path;
    private bool started;
    private bool reporting;
    private bool wasMaximized;

    public MainWindow(string[] arguments)
    {
        this.arguments = arguments;
        AppSettings settings;
        Exception? settingsError = null;
        try { settings = store.Settings(); }
        catch (Exception ex) { settings = new(); settingsError = ex; }
        autoSave=settings.AutoSave;
        theme.Tables = Enum.IsDefined(settings.Tables) ? settings.Tables : TableLayout.Auto;
        theme.Layout = settings.Layout?.Validated() ?? new();
        theme.Apply(settings.Theme);
        InitializeComponent();
        SizeChanged += (_, _) => SyncLabel.Visibility = ActualWidth < 870 ? Visibility.Collapsed : Visibility.Visible;
        SetTheme(settings.Theme, false);
        if (settingsError != null) Report(settingsError);
        using (var stream = Application.GetResourceStream(new Uri("pack://application:,,,/MDLite;component/MDLite.ico")).Stream)
        {
            var icon = new System.Windows.Media.Imaging.IconBitmapDecoder(stream,
                System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
            Brand.Source = icon.Frames.MaxBy(frame => frame.PixelWidth);
        }
        try
        {
            Width = Math.Clamp(settings.Width, MinWidth, Math.Max(MinWidth, SystemParameters.WorkArea.Width));
            Height = Math.Clamp(settings.Height, MinHeight, Math.Max(MinHeight, SystemParameters.WorkArea.Height));
            if (settings.Maximized) WindowState = WindowState.Maximized;
        }
        catch (Exception ex) { Report(ex); }
        StateChanged += (_, _) => SyncFrame();
        SyncFrame();
    }

    private readonly ThemeService theme = new();
    private static readonly (ThemeMode Mode, string Label, string Icon)[] Modes =
    [
        (ThemeMode.Light, "浅色", "M11.2 8A3.2 3.2 0 1 1 4.8 8A3.2 3.2 0 1 1 11.2 8 M8 1V2 M8 14V15 M1 8H2 M14 8H15 M3 3L3.8 3.8 M12.2 12.2L13 13 M3 13L3.8 12.2 M12.2 3.8L13 3"),
        (ThemeMode.Dark, "暗色", "M14.5 9.5A6.6 6.6 0 1 1 6.5 1.5A5.8 5.8 0 0 0 14.5 9.5Z"),
        (ThemeMode.System, "跟随系统", "M2 2H14Q15 2 15 3V10Q15 11 14 11H2Q1 11 1 10V3Q1 2 2 2Z M8 11V14M5 14H11")
    ];

    private void ChooseTheme(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu
        {
            PlacementTarget = ThemeButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
            VerticalOffset = 5, Style = (Style)FindResource(typeof(ContextMenu)), MinWidth = 154
        };
        void Option(string label, string icon, bool selected, Action choose)
        {
            var row = new DockPanel();
            row.Children.Add(new System.Windows.Shapes.Path
            {
                Data = System.Windows.Media.Geometry.Parse(icon), Style = (Style)FindResource("Icon"),
                Margin = new Thickness(0,0,10,0)
            });
            if (selected)
            {
                var check = new System.Windows.Shapes.Path
                {
                    Data = System.Windows.Media.Geometry.Parse("M2 8L6 12L14 4"), Style = (Style)FindResource("Icon")
                };
                check.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Sage");
                DockPanel.SetDock(check, Dock.Right);
                row.Children.Add(check);
            }
            row.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0,0,14,0) });
            var item = new MenuItem { Header = row, Style = (Style)FindResource(typeof(MenuItem)) };
            System.Windows.Automation.AutomationProperties.SetName(item, label);
            item.Click += (_, _) => choose();
            menu.Items.Add(item);
        }
        foreach (var option in Modes)
            Option(option.Label, option.Icon, option.Mode == theme.Mode, () => SetTheme(option.Mode));
        menu.IsOpen = true;
    }

    private event Action? RefreshLayoutOptions;
    private Button? selectedWidth;

    private void ChooseLayout(object sender, RoutedEventArgs e)
    {
        if (LayoutRows.Children.Count == 0) BuildLayoutOptions();
        RefreshLayoutOptions?.Invoke();
        LayoutPopup.IsOpen = true;
        selectedWidth?.Focus();
    }

    private void LayoutKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        LayoutPopup.IsOpen = false;
        LayoutButton.Focus();
        e.Handled = true;
    }

    private void ResetLayout(object sender, RoutedEventArgs e) => SetLayout(new(), TableLayout.Auto);

    private void SetLayout(DocumentLayout layout, TableLayout? tables = null)
    {
        theme.Layout = layout.Validated();
        theme.Tables = tables ?? theme.Tables;
        RefreshLayoutOptions?.Invoke();
        if (started) editor.Send(theme.Message);
        try { SavePreferences(); }
        catch (Exception ex) { Report(ex); }
    }

    private void BuildLayoutOptions()
    {
        Panel Row(string label)
        {
            var row = new DockPanel { Margin = new Thickness(0, 7, 0, 0) };
            row.Children.Add(new TextBlock { Text = label, Width = 72, VerticalAlignment = VerticalAlignment.Center });
            var options = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 };
            var frame = new Border { Child = options, Padding = new Thickness(2), CornerRadius = new CornerRadius(9) };
            frame.SetResourceReference(Border.BackgroundProperty, "Stone");
            row.Children.Add(frame);
            LayoutRows.Children.Add(row);
            return options;
        }
        Button Add(Panel panel, string text, Action click)
        {
            var button = new Button { Content = text, Height = 29, Padding = new Thickness(1,0,1,0),
                Style = (Style)FindResource("Control") };
            button.Click += (_, _) => click();
            panel.Children.Add(button);
            return button;
        }
        void Options(string label, string[] names, Func<int> selected, Action<int> apply, bool initialFocus = false)
        {
            var panel = Row(label);
            foreach (var (name, index) in names.Select((name, i) => (name, i)))
            {
                var button = Add(panel, name, () => apply(index));
                RefreshLayoutOptions += () =>
                {
                    bool on = selected() == index;
                    if (on && initialFocus) selectedWidth = button;
                    button.SetResourceReference(BackgroundProperty, on ? "Card" : "Stone");
                    button.SetResourceReference(ForegroundProperty, on ? "Sage" : "Muted");
                    button.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
                    System.Windows.Automation.AutomationProperties.SetName(button, label + " " + name + (on ? " 已选" : ""));
                };
            }
        }
        Options("正文宽度", ["专注","标准","宽屏","铺满"], () => theme.Layout.Width, i => SetLayout(theme.Layout with { Width = i }), true);
        Options("正文字体", ["默认","宋体","楷体"], () => theme.Layout.Font, i => SetLayout(theme.Layout with { Font = i }));
        var sizes = Row("字号");
        var less = Add(sizes, "A−", () => SetLayout(theme.Layout with { Size = theme.Layout.Size - 1 }));
        var size = new TextBlock { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        sizes.Children.Add(size);
        var more = Add(sizes, "A+", () => SetLayout(theme.Layout with { Size = theme.Layout.Size + 1 }));
        less.ToolTip = "减小字号";
        more.ToolTip = "增大字号";
        RefreshLayoutOptions += () =>
        {
            size.Text = theme.Layout.Size + " px";
            less.IsEnabled = theme.Layout.Size > 12;
            more.IsEnabled = theme.Layout.Size < 26;
        };
        Options("行距", ["1.5","1.85","2.2"], () => theme.Layout.Line, i => SetLayout(theme.Layout with { Line = i }));
        Options("段距", ["紧凑","标准","舒展"], () => theme.Layout.Paragraph, i => SetLayout(theme.Layout with { Paragraph = i }));
        Options("代码块", ["横向滚动","自动换行"], () => theme.Layout.WrapCode ? 1 : 0, i => SetLayout(theme.Layout with { WrapCode = i == 1 }));
        Options("表格", ["自适应","宽松","紧凑","均分"], () => (int)theme.Tables, i => SetLayout(theme.Layout, (TableLayout)i));
    }

    private void ToggleTheme() => SetTheme(theme.Dark ? ThemeMode.Light : ThemeMode.Dark);

    private void SetTheme(ThemeMode mode, bool persist = true)
    {
        if (!Enum.IsDefined(mode)) mode = ThemeMode.Light;
        bool changed = theme.Apply(mode);
        var option = Modes[(int)mode];
        ThemeIcon.Data = System.Windows.Media.Geometry.Parse(option.Icon);
        ThemeButton.ToolTip = $"颜色模式 · {option.Label}  (Ctrl+Shift+D 切换明暗)";
        Browser.DefaultBackgroundColor = theme.Background;
        if (changed && started) editor.Send(theme.Message);
        if (persist)
        {
            try { SavePreferences(); }
            catch (Exception ex) { Report(ex); }
        }
    }

    private void SavePreferences()
    {
        var bounds = RestoreBounds;
        store.SaveSettings(new(bounds.IsEmpty ? Width : bounds.Width, bounds.IsEmpty ? Height : bounds.Height,
            wasMaximized, theme.Mode, theme.Tables, theme.Layout,autoSave));
    }

    private void PreferenceChanged(object sender, UserPreferenceChangedEventArgs e) =>
        Dispatcher.InvokeAsync(RefreshSystemTheme);

    private void RefreshSystemTheme()
    {
        if (IsLoaded && theme.Mode == ThemeMode.System) SetTheme(ThemeMode.System, false);
    }

    private void MinClick(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);
    private void ExitClick(object sender, RoutedEventArgs e) => Close();
    private void MaxClick(object sender, RoutedEventArgs e)
    {
        if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this);
        else SystemCommands.MaximizeWindow(this);
    }

    private void SyncFrame()
    {
        if (WindowState == WindowState.Minimized) return;
        wasMaximized = WindowState == WindowState.Maximized;
        FrameBorder.BorderThickness = new Thickness(wasMaximized ? 0 : 1);
        // Leave the resize band to WPF, outside the WebView2 child HWND.
        Browser.Margin = wasMaximized ? new Thickness() : new Thickness(0, 0, 5, 5);
        MaxGlyph.Data = System.Windows.Media.Geometry.Parse(wasMaximized
            ? "M2 5H11V14H2Z M5 5V2H14V11H11" : "M3 3H13V13H3Z");
        MaxButton.ToolTip = wasMaximized ? "还原" : "最大化";
        System.Windows.Automation.AutomationProperties.SetName(MaxButton, (string)MaxButton.ToolTip);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        base.OnSourceInitialized(e);
        _ = Dispatcher.InvokeAsync(() => HwndSource.FromHwnd(hwnd)?.AddHook(WindowMessage));
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
        {
            int smallCorners = 3;
            DwmSetWindowAttribute(hwnd, 33, ref smallCorners, sizeof(int));
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo { public int Size; public NativeRect Screen, Work; public int Flags; }
    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo
    {
        public System.Drawing.Point Reserved, MaxSize, MaxPosition, MinTrack, MaxTrack;
    }
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private IntPtr WindowMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        // Resolve the outer corners before WindowChrome tests the full-height caption buttons.
        if (message == 0x0084 && WindowState == WindowState.Normal)
        {
            long xy = lParam.ToInt64();
            var mouse = PointFromScreen(new Point((short)xy, (short)(xy >> 16)));
            bool left = mouse.X < 6, right = mouse.X >= ActualWidth - 6;
            bool top = mouse.Y < 6, bottom = mouse.Y >= ActualHeight - 6;
            if (top || bottom || left || right)
            {
                handled = true;
                return top ? (left ? 13 : right ? 14 : 12) :
                       bottom ? (left ? 16 : right ? 17 : 15) : left ? 10 : 11;
            }
        }
        if (message == 0x001A && theme.Mode == ThemeMode.System)
            _ = Dispatcher.InvokeAsync(RefreshSystemTheme);
        if (message == 0x0024) // WM_GETMINMAXINFO uses physical monitor pixels.
        {
            var monitor = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (GetMonitorInfo(MonitorFromWindow(hwnd, 2), ref monitor))
            {
                var bounds = Marshal.PtrToStructure<MinMaxInfo>(lParam);
                var work = monitor.Work;
                bounds.MaxPosition = new(work.Left - monitor.Screen.Left, work.Top - monitor.Screen.Top);
                bounds.MaxSize = new(work.Right - work.Left, work.Bottom - work.Top);
                Marshal.StructureToPtr(bounds, lParam, false);
                handled = true;
            }
        }
        return IntPtr.Zero;
    }

    private MessageBoxResult Prompt(string message, string title, MessageBoxButton choices,string? positive=null,string? negative=null)
    {
        var result = MessageBoxResult.Cancel;
        var body = new StackPanel { Margin = new Thickness(22) };
        var dialog = new Window
        {
            Title = title, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false, Width = 408, SizeToContent = SizeToContent.Height,
            WindowStartupLocation = IsVisible ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
            FontFamily = FontFamily, FontSize = 13,
            Content = new Border { Child = body, BorderThickness = new Thickness(1) }
        };
        if (IsVisible) dialog.Owner = this;
        dialog.SetResourceReference(BackgroundProperty, "Popup");
        dialog.SetResourceReference(ForegroundProperty, "Ink");
        ((Border)dialog.Content).SetResourceReference(Border.BorderBrushProperty, "Line");
        body.Children.Add(new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.SemiBold });
        body.Children.Add(new ScrollViewer
        {
            MaxHeight = 240, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Margin = new Thickness(0, 14, 0, 20),
            Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, LineHeight = 22 }
        });
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        body.Children.Add(actions);
        void ActionButton(string label, MessageBoxResult answer, bool primary = false)
        {
            var button = new Button
            {
                Content = label, Style = (Style)FindResource("Control"), MinWidth = 68,
                Margin = new Thickness(6, 0, 0, 0), IsDefault = answer is MessageBoxResult.Cancel or MessageBoxResult.OK,
                Tag = primary ? "primary" : null
            };
            button.SetResourceReference(BackgroundProperty, primary ? "Primary" : "Hover");
            button.SetResourceReference(ForegroundProperty, primary ? "OnPrimary" : "Ink");
            button.Click += (_, _) => { result = answer; dialog.Close(); };
            actions.Children.Add(button);
        }
        if (choices == MessageBoxButton.OK) ActionButton("知道了", MessageBoxResult.OK, true);
        else
        {
            bool save = choices == MessageBoxButton.YesNoCancel;
            ActionButton("取消", MessageBoxResult.Cancel);
            if (save) ActionButton(negative??"不保存", MessageBoxResult.No);
            ActionButton(positive??(save ? "保存" : "覆盖保存"), MessageBoxResult.Yes, true);
        }
        dialog.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) dialog.Close(); };
        dialog.ShowDialog();
        return result;
    }

    private void Report(Exception ex)
    {
        reporting = true;
        try { Prompt(ex.Message, "MDLite", MessageBoxButton.OK); }
        finally { reporting = false; }
    }

    private async Task RunAsync(Func<Task> action)
    {
        await queue.WaitAsync();
        try { await action(); }
        catch (Exception ex) { Report(ex); }
        finally { queue.Release(); }
    }

    private async void Start(object sender, RoutedEventArgs e)
    {
        SystemEvents.UserPreferenceChanged += PreferenceChanged;
        editor.Payload += (pane,data) => Dispatcher.InvokeAsync(()=>RunAsync(async ()=>{
            if(data.GetProperty("type").GetString()=="image")await ImportImage(pane,data);
            else if(data.GetProperty("type").GetString()=="peek")await Peek(pane,data);
        }));
        editor.Command += (type, pane) => Dispatcher.InvokeAsync(() => {try{Command(type,pane);}catch(Exception ex){Report(ex);}});
        editor.Dropped += (files, pane, side) => Dispatcher.InvokeAsync(() => OpenFiles(files, pane, side));
        editor.Link += (pane, href) => Dispatcher.InvokeAsync(() => FollowLink(pane, href));
        editor.Reorder += (pane, target) => Dispatcher.InvokeAsync(() => RunAsync(() =>
        {
            int dest = order.IndexOf(target);
            if (!closing && pane != target && dest >= 0 && order.Remove(pane))
            {
                order.Insert(dest, pane);
                ActivatePane(pane);
            }
            Layout();
            return Task.CompletedTask;
        }));
        editor.Copy += text => Dispatcher.InvokeAsync(() =>
        {
            try { Clipboard.SetText(text); }
            catch (Exception ex) { Report(ex); }
        });
        editor.Error += message => Dispatcher.InvokeAsync(() => Report(new IOException(message)));
        try { await editor.StartAsync(Browser, theme); }
        catch (Exception ex) { Report(ex); Close(); return; }
        started = true;
        Layout();
        await RunAsync(async () => ShowHistory(await store.HistoryAsync()));
        await BeginRecovery();
        if (arguments.Length > 0) await OpenFiles(arguments);
    }

    private async void Refresh(object? sender, EventArgs e)
    {
        if (started && !reporting && queue.CurrentCount > 0)
            await RunAsync(async () => ShowHistory(await store.HistoryAsync()));
    }

    private async void ClosingWindow(object? sender, CancelEventArgs e)
    {
        if (started && !allowClose)
        {
            e.Cancel = true;
            if (closing) return;
            closing = true;
            await RunAsync(async () =>
            {
                try
                {
                    for (int i = 1; i <= 3; i++)
                        if (!await CanReplace(i)) return;
                    for(int i=1;i<=3;i++){Forget(i,true);watches[i]?.Dispose();signals[i]++;}
                    recoveryTimer.Stop();
                    allowClose = true;
                }
                finally { editor.Send(new { type = "unlock" }); }
            });
            closing = false;
            if (allowClose) _ = Dispatcher.InvokeAsync(Close);
            return;
        }
        SystemEvents.UserPreferenceChanged -= PreferenceChanged;
        upgradeGuard?.Dispose();
        Browser.Dispose();
        try { SavePreferences(); }
        catch (Exception ex) { Report(ex); }
    }

    private void ShowHistory(HistoryItem[] history)
    {
        items = history;
        ApplyFilter();
    }

    private void Search(object sender, TextChangedEventArgs e) => ApplyFilter();

    private void ToggleSidebar(object sender, RoutedEventArgs e)
    {
        bool collapse = Sidebar.IsEnabled;
        Sidebar.IsEnabled = !collapse;
        ((Button)sender).ToolTip = collapse ? "展开侧边栏" : "折叠侧边栏";
        Sidebar.BeginAnimation(WidthProperty, new DoubleAnimation(collapse ? 0 : 240, TimeSpan.FromMilliseconds(150))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        });
    }

    private void ApplyFilter()
    {
        if (History == null) return;
        var query = Filter.Text.Trim();
        var visible = items.Where(item => item.FullPath.Contains(query, StringComparison.OrdinalIgnoreCase))
            .Select(item => item with { Current = string.Equals(item.FullPath, current, StringComparison.OrdinalIgnoreCase) })
            .ToArray();
        History.ItemsSource = visible;
        CountLabel.Text = visible.Length.ToString();
        HistoryHint.Visibility = visible.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyList.Text = query.Length > 0 ? "没有匹配的文件" : "暂无历史记录";
        HintText.Text = query.Length > 0 ? "试试其他文件名或路径" : "打开的文件会显示在这里";
    }

    // Physical pane IDs own the editor and virtual host. Only the visual order changes.
    private readonly List<int> order = [1];
    private int Number(int pane) => order.IndexOf(pane) + 1;

    private Task<(int pane, int side)?> ChooseTarget(string path, int origin)
    {
        var result = new TaskCompletionSource<(int,int)?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var menu = new ContextMenu
        {
            PlacementTarget = Browser, Placement = System.Windows.Controls.Primitives.PlacementMode.Center,
            Style = (Style)FindResource(typeof(ContextMenu)), MinWidth = 242, MaxWidth = 420
        };
        void Option(string label, int pane, int side)
        {
            var item = new MenuItem { Header = label, Style = (Style)FindResource(typeof(MenuItem)) };
            item.Click += (_, _) => result.TrySetResult((pane,side));
            menu.Items.Add(item);
        }
        menu.Items.Add(new MenuItem { Header = "打开  " + Path.GetFileName(path), IsEnabled = false,
            Foreground = (System.Windows.Media.Brush)FindResource("Muted"), Style = (Style)FindResource(typeof(MenuItem)) });
        if (order.Count < 3) Option("＋  在右侧新建分屏", origin, 1);
        menu.Items.Add(new Separator());
        foreach (var id in order)
            Option($"替换{(id == origin ? "当前" : "")}窗口 {Number(id)}   {Path.GetFileName(documents[id]?.Path)}", id, 0);
        menu.Closed += (_, _) => Dispatcher.InvokeAsync(() => result.TrySetResult(null));
        menu.IsOpen = true;
        return result.Task;
    }

    private Task OpenFiles(string[] paths, int target = 0, int side = 0, string anchor = "", string? template = null, Backup? recovery=null,string? recoveryFile=null) => RunAsync(async () =>
    {
        if (!started || closing) return;
        var files = paths.Where(MarkdownFile.Accepts).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (files.Length == 0) throw new ArgumentException("请选择 .md 文件。");
        var pane = order.Contains(target) ? target : active;
        bool choose = target == 0;
        foreach (var path in files)
        {
            try
            {
                if (documents[pane] == null) side = 0;
                else if (choose || (side != 0 && order.Count == 3))
                {
                    var choice = await ChooseTarget(path, pane);
                    if (choice == null) return;
                    (pane, side) = choice.Value;
                }
                if (side == 0 && !await CanReplace(pane)) return;
                if (closing) return;
                var draft = template!=null && Path.GetDirectoryName(Path.GetDirectoryName(path))==Path.Combine(Assets.Home,"Drafts");
                var document = draft ? new MarkdownFile.Document(path,"",System.Text.Encoding.UTF8,"") : template == null ? await MarkdownFile.ReadAsync(path)
                                                : await MarkdownFile.CreateAsync(path, template);
                var slot = side == 0 ? pane : Enumerable.Range(1,3).First(i => !order.Contains(i));
                Forget(slot,true);
                editor.Map(slot, document.Path);
                if (side != 0) order.Insert(order.IndexOf(pane) + (side > 0 ? 1 : 0), slot);
                pane = slot;
                documents[pane] = document;Watch(pane);
                if(recovery!=null){caches[pane]=recoveryFile;conflicts[pane]=true;}
                ActivatePane(pane);
                Layout();
                editor.Send(new { type = "load", pane, draft, path = draft ? "" : document.Path, name = Path.GetFileName(document.Path), text = document.Content,
                    anchor, restored=recovery?.Text, created = template != null||recovery!=null });
                if (template != null) Browser.Focus();
                choose = false;
                side = 1;
                if(!draft)ShowHistory(await store.OpenedAsync(document.Path));
            }
            catch (Exception ex)
            {
                Report(ex);
                ShowHistory(await store.HistoryAsync());
            }
            finally { editor.Send(new { type = "unlock" }); }
        }
    });

    private async Task FollowLink(int pane, string href)
    {
        if (documents[pane] is not { } doc || string.IsNullOrWhiteSpace(href)) return;
        try
        {
            href = href.Trim();
            if (Uri.TryCreate(href, UriKind.Absolute, out var url) && url.Scheme is "http" or "https" or "mailto")
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true });
                return;
            }
            var parts = href.Split('#', 2);
            var path = Uri.UnescapeDataString(parts[0].Split('?')[0]);
            if (url?.IsFile == true) path = url.LocalPath;
            if (!MarkdownFile.Accepts(path) || path.StartsWith(@"\\") || path.StartsWith("//") ||
                (url != null && !url.IsFile)) throw new IOException("仅支持网页、电子邮件和本机 .md 文档链接。");
            path = Path.GetFullPath(path, Path.GetDirectoryName(doc.Path)!);
            if (Path.GetPathRoot(path)?.StartsWith(@"\\") == true) throw new IOException("请直接打开网络共享文件。");
            await OpenFiles([path], pane, 1, parts.Length > 1 ? parts[1] : "");
        }
        catch (Exception ex) { Report(ex); }
    }

    private async Task ClosePane(int pane)
    {
        await RunAsync(async () =>
        {
            if (!order.Contains(pane) || documents[pane] == null) return;
            try
            {
                if (!await CanReplace(pane)) return;
                Forget(pane,true);editor.Unmap(pane);
                documents[pane] = null;Watch(pane);
                editor.Send(new { type = "clear", pane });
                var index = order.IndexOf(pane);
                order.Remove(pane);
                if (order.Count == 0) order.Add(1);
                ActivatePane(order[Math.Min(index, order.Count-1)]);
                Layout();
            }
            finally { editor.Send(new { type = "unlock" }); }
        });
    }

    private void ActivatePane(int pane)
    {
        if (!order.Contains(pane)) return;
        active = pane;
        Title = current == null ? "MDLite" : $"{Path.GetFileName(current)} — MDLite";
        ApplyFilter();
    }

    private void Layout()
    {
        Sync.Visibility = order.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        editor.Send(new { type = "layout", order, pane = active, sync = order.Count > 1 && Sync.IsChecked == true });
    }

    private void SyncClick(object sender, RoutedEventArgs e) => Layout();

    private Point? dragStart;
    private void BeginHistoryDrag(object sender, MouseButtonEventArgs e) => dragStart = e.GetPosition(this);
    private void DragHistory(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || dragStart is not { } start) return;
        var delta = e.GetPosition(this) - start;
        if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        dragStart = null;
        var item = Item(sender);
        if (item.Missing) return;
        Mouse.Capture(null);
        DragDrop.DoDragDrop((Button)sender, new DataObject(DataFormats.FileDrop, new[] {item.FullPath}), DragDropEffects.Copy);
        e.Handled = true;
    }

    private async Task<bool> CanReplace(int pane)
    {
        if (documents[pane] is not { } doc) return true;
        var state = await editor.Request("snapshot", pane);
        if (!state.GetProperty("dirty").GetBoolean()) return true;
        var choice = Prompt($"窗口 {Number(pane)} 的 {Path.GetFileName(doc.Path)} 有未保存的修改。是否保存？",
            "MDLite", MessageBoxButton.YesNoCancel);
        if (choice == MessageBoxResult.Yes) return await SavePane(pane);
        return choice == MessageBoxResult.No;
    }

    private async Task<bool> SavePane(int pane)
    {
        if (documents[pane] is not { } doc) return true;
        var state = await editor.Request("snapshot", pane);
        if (!Assets.Draft(doc) && !state.GetProperty("dirty").GetBoolean()) return true;
        var text = state.GetProperty("text").GetString()!;
        if(Assets.Draft(doc))return await SaveDraft(pane,doc,text);
        if(conflicts[pane]){
            if(!File.Exists(doc.Path))return await SaveDraft(pane,doc,text);
            var latest=await MarkdownFile.ReadAsync(doc.Path);
            if(latest.Hash!=doc.Hash){
                if(Prompt("磁盘内容已更改。确认用当前编辑内容覆盖磁盘版本？","版本冲突",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return false;
                doc=latest;
            }
        }
        var peers = Enumerable.Range(1, 3).Where(i => i != pane &&
            string.Equals(documents[i]?.Path, doc.Path, StringComparison.OrdinalIgnoreCase)).ToArray();
        foreach (var other in peers)
        {
            var peer = await editor.Request("snapshot", other);
            if (peer.GetProperty("dirty").GetBoolean() && peer.GetProperty("text").GetString() != text &&
                Prompt($"窗口 {Number(other)} 也修改了此文件。保存将覆盖窗口 {Number(other)} 的修改，是否继续？",
                "版本冲突", MessageBoxButton.YesNo) != MessageBoxResult.Yes)
                return false;
        }
        var saved = await MarkdownFile.SaveAsync(doc, text);
        foreach (var i in peers.Append(pane)){documents[i]=saved;conflicts[i]=false;Forget(i);editor.Send(new{type="resolved",pane=i});}
        editor.Send(new { type = "saved", pane, peers, text = saved.Content });
        return true;
    }

    private async void SaveClick(object sender, RoutedEventArgs e)
    {
        int pane = active;
        await RunAsync(async () =>
        {
            try { await SavePane(pane); }
            finally { editor.Send(new { type = "unlock" }); }
        });
    }

    private void Command(string type, int pane)
    {
        switch (type)
        {
            case "pdf": _=RunAsync(()=>Export(pane,true));break;
            case "richCopy": _=RunAsync(()=>Export(pane,false));break;
            case "toggleAuto": autoSave=!autoSave;SavePreferences();editor.Send(new{type="auto",enabled=autoSave});editor.Send(new{type="hint",pane,text=autoSave?"已开启自动保存":"已关闭自动保存"});break;
            case "autosave": _=RunAsync(()=>BackgroundSave(pane,true));break;
            case "reload": _=RunAsync(()=>CheckDisk(pane,true));break;
            case "light": SetTheme(ThemeMode.Light); break;
            case "dark": SetTheme(ThemeMode.Dark); break;
            case "system": SetTheme(ThemeMode.System); break;
            case "sync": Sync.IsChecked=Sync.IsChecked!=true;Layout();break;
            case "draft": _=OpenFiles([Assets.DraftPath()],template:"");break;
            case "copyPath": if(documents[pane] is {} cp) Clipboard.SetText(cp.Path); break;
            case "reveal": if(documents[pane] is {} rp) MarkdownFile.Reveal(rp.Path); break;
            case "theme": ToggleTheme(); break;
            case "pickLink":
                if (documents[pane] is not { } source) break;
                var folder = Path.GetDirectoryName(source.Path)!;
                var picker = new OpenFileDialog
                {
                    Title = "选择链接目标", Filter = "Markdown 文件 (*.md)|*.md",
                    InitialDirectory = folder, CheckFileExists = true
                };
                if (picker.ShowDialog(this) == true)
                {
                    var relative = Path.GetRelativePath(folder, picker.FileName);
                    var href = Path.IsPathRooted(relative) ? new Uri(picker.FileName).AbsoluteUri :
                        string.Join("/", relative.Split('\\').Select(Uri.EscapeDataString));
                    editor.Send(new { type = "pickedLink", pane, href });
                }
                break;
            case "dirty":
                unsaved.Add(pane);
                upgradeGuard ??= new Mutex(false, @"Local\MarkLite.Unsaved");
                break;
            case "clean":
                unsaved.Remove(pane);
                if (unsaved.Count == 0)
                {
                    upgradeGuard?.Dispose();
                    upgradeGuard = null;
                }
                break;
            case "active": ActivatePane(pane); break;
            case "close": _ = ClosePane(pane); break;
            case "new": ActivatePane(pane); NewClick(this, new()); break;
            case "open": ActivatePane(pane); Browse(this, new()); break;
            case "save": ActivatePane(pane); SaveClick(this, new()); break;
        }
    }

    private static (string Name, string Content)[] Templates()
    {
        var date = DateTime.Today.ToString("yyyy-MM-dd");
        return
        [
            ("空白文档", ""),
            ("日常笔记", $"# {date} 日常笔记\n\n## 今日重点\n\n- [ ] \n\n## 随手记\n\n\n## 明日计划\n\n- [ ] \n"),
            ("会议纪要", $"# 会议主题\n\n日期：{date}  \n参会人：\n\n## 讨论要点\n\n- \n\n## 决议\n\n- \n\n## 行动项\n\n| 任务 | 负责人 | 截止日期 |\n| --- | --- | --- |\n| 待办 | 待定 | 待定 |\n"),
            ("项目计划", "# 项目名称\n\n## 目标与验收标准\n\n- \n\n## 里程碑\n\n| 阶段 | 交付物 | 计划日期 |\n| --- | --- | --- |\n| 启动 | 需求清单 | 待定 |\n\n## 下一步\n\n- [ ] 确认范围\n- [ ] 分配任务\n\n## 风险与应对\n\n- \n"),
            ("技术文档", "# 技术方案名称\n\n## 背景与目标\n\n## 设计思路\n\n## 实现步骤\n\n1. \n\n## 验证记录\n\n| 测试项 | 预期 | 实际 |\n| --- | --- | --- |\n| 基本功能 | 通过 | 待验证 |\n\n## 参考资料\n\n- \n")
        ];
    }

    private void NewClick(object sender, RoutedEventArgs e)
    {
        if (!started || closing) return;
        var menu = new ContextMenu
        {
            PlacementTarget = NewButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
            VerticalOffset = 5, Style = (Style)FindResource(typeof(ContextMenu)), MinWidth = 166
        };
        var draftItem=new MenuItem{Header="未命名草稿 · 稍后保存",Style=(Style)FindResource(typeof(MenuItem))};
        draftItem.Click+=async (_,_)=>{menu.IsOpen=false;await OpenFiles([Assets.DraftPath()],template:"");};
        menu.Items.Add(draftItem);
        foreach (var (name, content) in Templates())
        {
            var item = new MenuItem { Header = name, Style = (Style)FindResource(typeof(MenuItem)) };
            item.Click += async (_, _) =>
            {
                menu.IsOpen = false;
                var dialog = new SaveFileDialog
                {
                    Title = "新建 Markdown · " + name, Filter = "Markdown 文件 (*.md)|*.md",
                    AddExtension = true, DefaultExt = ".md", OverwritePrompt = false,
                    FileName = content.Length == 0 ? "未命名.md" : $"{DateTime.Today:yyyy-MM-dd} {name}.md"
                };
                while (dialog.ShowDialog(this) == true)
                {
                    if (MarkdownFile.Accepts(dialog.FileName) && !File.Exists(dialog.FileName))
                    {
                        await OpenFiles([dialog.FileName], template: content);
                        return;
                    }
                    Prompt("请使用尚未占用的 .md 文件名。新建文档不会覆盖原文件。", "新建文档", MessageBoxButton.OK);
                }
            };
            menu.Items.Add(item);
            if (content.Length == 0) menu.Items.Add(new Separator());
        }
        menu.IsOpen = true;
    }

    private async void Browse(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Markdown 文件 (*.md)|*.md", Multiselect = true };
        if (dialog.ShowDialog(this) == true) await OpenFiles(dialog.FileNames);
    }

    private void Shortcut(object sender, KeyEventArgs e)
    {
        if(Keyboard.Modifiers==(ModifierKeys.Control|ModifierKeys.Shift)&&e.Key==Key.P&&started){
            e.Handled=true;Browser.Focus();editor.Send(new{type="palette",pane=active});return;
        }
        if (Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.D)
        {
            if (!e.IsRepeat) ToggleTheme();
            e.Handled = true;
            return;
        }
        if (Keyboard.Modifiers != ModifierKeys.Control) return;
        if (e.Key == Key.N) { if (!e.IsRepeat) NewClick(this, e); }
        else if (e.Key == Key.O) Browse(this, e);
        else if (e.Key == Key.S) SaveClick(this, e);
        else if (e.Key == Key.E) editor.Send(new { type = "mode", pane = active });
        else if (e.Key is >= Key.D1 and <= Key.D3 && e.Key - Key.D0 <= order.Count)
        {
            ActivatePane(order[e.Key - Key.D1]);
            Layout();
        }
        else return;
        e.Handled = true;
    }

    private static string[] DroppedPaths(DragEventArgs e) =>
        e.Data.GetData(DataFormats.FileDrop) as string[] ?? [];

    private void DragFiles(object sender, DragEventArgs e)
    {
        e.Effects = DroppedPaths(e).Any(MarkdownFile.Accepts) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void DropFiles(object sender, DragEventArgs e)
    {
        e.Handled = true;
        var paths = DroppedPaths(e);
        if (paths.Any(MarkdownFile.Accepts)) await OpenFiles(paths);
    }

    private static HistoryItem Item(object sender) => (HistoryItem)((FrameworkElement)sender).DataContext;

    private async void OpenRecent(object sender, RoutedEventArgs e) => await OpenFiles([Item(sender).FullPath]);

    private void Reveal(object sender, RoutedEventArgs e)
    {
        try { MarkdownFile.Reveal(Item(sender).FullPath); }
        catch (Exception ex) { Report(ex); }
    }

    private void CopyPath(object sender, RoutedEventArgs e)
    {
        try { Clipboard.SetText(Item(sender).FullPath); }
        catch (Exception ex) { Report(ex); }
    }

    private async void Pin(object sender, RoutedEventArgs e)
    {
        var item = Item(sender);
        await RunAsync(async () => ShowHistory(await store.PinAsync(item.FullPath, !item.IsPinned)));
    }

    private async void Remove(object sender, RoutedEventArgs e)
    {
        var item = Item(sender);
        await RunAsync(async () => ShowHistory(await store.RemoveAsync(item.FullPath)));
    }
}
