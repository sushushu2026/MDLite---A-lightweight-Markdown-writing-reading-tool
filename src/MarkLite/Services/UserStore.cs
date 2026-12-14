using System.IO;
using System.Text.Json;
using MarkLite.Models;

namespace MarkLite.Services;

public sealed class UserStore
{
    private readonly string folder;
    private static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;

    public UserStore() : this(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData,
            Environment.SpecialFolderOption.Create), "MarkLite")) { }

    internal UserStore(string directory)
    {
        if (!Path.IsPathFullyQualified(directory)) throw new IOException("无法访问用户配置目录。");
        folder = directory;
    }

    private T Load<T>(string name, T fallback)
    {
        var path = Path.Combine(folder, name);
        if (!File.Exists(path)) return fallback;
        return JsonSerializer.Deserialize<T>(File.ReadAllBytes(path))
            ?? throw new InvalidDataException($"{name} 数据无效。");
    }

    private void Save<T>(string name, T value)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, name);
        var temp = Path.Combine(folder, Path.GetRandomFileName());
        try
        {
            File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(value));
            File.Move(temp, path, true);
        }
        finally { File.Delete(temp); }
    }

    public AppSettings Settings() => Load("settings.json", new AppSettings());
    public void SaveSettings(AppSettings settings) => Save("settings.json", settings);

    public Task<HistoryItem[]> HistoryAsync() => UpdateAsync(null);

    public Task<HistoryItem[]> OpenedAsync(string path) => UpdateAsync(items =>
    {
        var previous = items.Find(item => Paths.Equals(item.FullPath, path));
        items.RemoveAll(item => Paths.Equals(item.FullPath, path));
        items.Add(new(path, DateTimeOffset.UtcNow, previous?.IsPinned ?? false));
    });

    public Task<HistoryItem[]> RemoveAsync(string path) =>
        UpdateAsync(items => items.RemoveAll(item => Paths.Equals(item.FullPath, path)));

    public Task<HistoryItem[]> PinAsync(string path, bool pinned) => UpdateAsync(items =>
    {
        var index = items.FindIndex(item => Paths.Equals(item.FullPath, path));
        if (index >= 0) items[index] = items[index] with { IsPinned = pinned };
    });

    private Task<HistoryItem[]> UpdateAsync(Action<List<HistoryItem>>? change) => Task.Run(() =>
    {
        // 双击文件可能启动多个进程，合并修改时重新读取最新历史。
        using var gate = new Mutex(false, @"Local\MarkLite.History");
        try
        {
            if (!gate.WaitOne(TimeSpan.FromSeconds(5))) throw new IOException("历史记录正在使用中。");
        }
        catch (AbandonedMutexException) { /* 前一进程退出，当前线程已取得锁。 */ }

        List<HistoryItem> items;
        try
        {
            items = Load("history.json", new List<HistoryItem>());
            items.RemoveAll(x => x is null || string.IsNullOrWhiteSpace(x.FullPath)
                || !Path.IsPathFullyQualified(x.FullPath) || !MarkdownFile.Accepts(x.FullPath));
            change?.Invoke(items);
            items = items.OrderByDescending(x => x.IsPinned).ThenByDescending(x => x.LastOpened)
                .DistinctBy(x => x.FullPath, Paths).ToList();
            if (change != null) Save("history.json", items);
        }
        finally { gate.ReleaseMutex(); }

        return items.Select(x => x with { Missing = !File.Exists(x.FullPath) }).ToArray();
    });
}
