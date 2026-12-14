using System.IO;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace MarkLite.Services;

public sealed class EditorBridge
{
    private const string Page = "https://mdlite.local/web/editor.html";
    private readonly TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Dictionary<int, TaskCompletionSource<JsonElement>> pending = [];
    private CoreWebView2? core;
    private int sequence;
    private readonly Dictionary<string,string> folders = new();

    public event Action<int,JsonElement>? Payload;
    public event Action<string,int>? Command;
    public event Action<string[],int,int>? Dropped;
    public event Action<int,string>? Link;
    public event Action<int,int>? Reorder;
    public event Action<string>? Copy;
    public event Action<string>? Error;

    public async Task StartAsync(WebView2 view, ThemeService theme)
    {
        var profile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "MarkLite", "WebView2");
        var env = await CoreWebView2Environment.CreateAsync(null, profile);
        await view.EnsureCoreWebView2Async(env);
        core = view.CoreWebView2;
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.AreBrowserAcceleratorKeysEnabled = false;
        core.Settings.AreHostObjectsAllowed = false;
        core.Settings.IsStatusBarEnabled = false;
        var root = AppContext.BaseDirectory;
#if EXTRACT_ALL
        // IncludeAllContentForSelfExtract puts the assembly beside the web assets.
#pragma warning disable IL3000
        root = Path.GetDirectoryName(typeof(EditorBridge).Assembly.Location) ?? root;
#pragma warning restore IL3000
#endif
        if (!File.Exists(Path.Combine(root, "Web", "editor.html")))
            throw new FileNotFoundException("缺少 Web/editor.html，请检查安装文件。");
        core.SetVirtualHostNameToFolderMapping("mdlite.local", root, CoreWebView2HostResourceAccessKind.Deny);
        // WebView2 may retain the virtual folder table from navigation time.
        // Resolve image requests against the current pane even after remapping.
        for (int i = 1; i <= 3; i++)
            core.AddWebResourceRequestedFilter($"https://pane{i}.local/*", CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += ImageRequested;
        bool initial = true;
        core.NavigationStarting += (_, e) =>
        {
            e.Cancel = !initial || e.Uri != Page;
            initial = false;
        };
        core.NavigationCompleted += (_, e) =>
        {
            if (!e.IsSuccess) ready.TrySetException(new IOException($"无法加载编辑器：{e.WebErrorStatus}"));
        };
        core.NewWindowRequested += (_, e) => e.Handled = true;
        core.DownloadStarting += (_, e) => e.Cancel = true;
        core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
        core.WebMessageReceived += Receive;
        await core.AddScriptToExecuteOnDocumentCreatedAsync("window.__appearance=" + JsonSerializer.Serialize(theme.Message));
        core.Navigate(Page);
        await ready.Task.WaitAsync(TimeSpan.FromSeconds(30));
        Send(theme.Message);
    }

    private void Receive(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (e.Source != Page) return;
        var data = JsonSerializer.Deserialize<JsonElement>(e.WebMessageAsJson);
        if (data.ValueKind != JsonValueKind.Object || !data.TryGetProperty("type", out var kind)
            || kind.ValueKind != JsonValueKind.String) return;
        var type = kind.GetString()!;
        if (type == "ready") { ready.TrySetResult(); return; }
        if (type == "reply")
        {
            if (pending.TryGetValue(data.GetProperty("id").GetInt32(), out var task))
            {
                if (data.TryGetProperty("error", out var error)) task.TrySetException(new IOException(error.GetString()));
                else task.TrySetResult(data);
            }
            return;
        }
        if (type == "error") { Error?.Invoke(data.GetProperty("message").GetString()!); return; }
        if (!data.TryGetProperty("pane", out var p) || !p.TryGetInt32(out int pane) || pane is < 1 or > 3) return;
        if(type is "image" or "peek" or "rich" or "cache") Payload?.Invoke(pane,data);
        else if (type == "reorder" && data.TryGetProperty("target", out var to) && to.TryGetInt32(out int target))
            Reorder?.Invoke(pane,target);
        else if (type == "drop")
            Dropped?.Invoke(e.AdditionalObjects.OfType<CoreWebView2File>().Select(f => f.Path).ToArray(), pane,
                data.TryGetProperty("side", out var edge) ? Math.Sign(edge.GetInt32()) : 0);
        else if (type == "link") Link?.Invoke(pane, data.GetProperty("href").GetString()!);
        else if (type == "copy") Copy?.Invoke(data.GetProperty("text").GetString()!);
        else Command?.Invoke(type, pane);
    }

    public void Map(int pane, string path)
    {
        var host = $"pane{pane}.local";
        folders[host] = Path.GetDirectoryName(path)!;
        core!.SetVirtualHostNameToFolderMapping(host, folders[host], CoreWebView2HostResourceAccessKind.DenyCors);
    }

    public void Unmap(int pane)
    {
        var host = $"pane{pane}.local";
        folders.Remove(host);
        core!.ClearVirtualHostNameToFolderMapping(host);
    }

    private void ImageRequested(object? sender, CoreWebView2WebResourceRequestedEventArgs e)
    {
        var uri = new Uri(e.Request.Uri);
        if (!uri.Host.StartsWith("pane", StringComparison.Ordinal)) return;
        var env = core!.Environment;
        e.Response = env.CreateWebResourceResponse(null, 404, "Not Found", "");
        if (e.ResourceContext != CoreWebView2WebResourceContext.Image ||
            !folders.TryGetValue(uri.Host, out var folder)) return;
        try
        {
            var relative = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/')).Replace('/', '\\');
            if (relative.Contains(':') || relative.Split('\\').Contains("..") || Path.IsPathRooted(relative)) return;
            var path = Path.GetFullPath(relative, folder);
            var mime = Path.GetExtension(path).ToLowerInvariant() switch
            {
                ".png" or ".apng" => "png", ".jpg" or ".jpeg" or ".jfif" => "jpeg",
                ".gif" => "gif", ".svg" => "svg+xml", ".webp" => "webp", ".bmp" => "bmp",
                ".ico" => "x-icon", ".avif" => "avif", _ => null
            };
            if (mime == null) return;
            var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            e.Response = env.CreateWebResourceResponse(stream, 200, "OK", $"Content-Type: image/{mime}\r\nCache-Control: no-store");
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { }
    }

    public void Send(object message) => core?.PostWebMessageAsJson(JsonSerializer.Serialize(message));

    public async Task<JsonElement> Request(string type, int pane,object? payload=null)
    {
        var id = ++sequence;
        var task = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        pending.Add(id, task);
        try
        {
            Send(new { type, pane, id,payload });
            return await task.Task.WaitAsync(TimeSpan.FromSeconds(15));
        }
        finally { pending.Remove(id); }
    }
}
