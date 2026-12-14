using System.IO;
using System.Text.Json.Serialization;

namespace MarkLite.Models;

public sealed record HistoryItem(string FullPath, DateTimeOffset LastOpened, bool IsPinned = false)
{
    [JsonIgnore] public string Name => Path.GetFileName(FullPath);
    [JsonIgnore] public string? Folder => Path.GetDirectoryName(FullPath);
    [JsonIgnore] public bool Missing { get; init; }
    [JsonIgnore] public bool Current { get; init; }
    [JsonIgnore] public string PinLabel => IsPinned ? "取消置顶" : "置顶";
    [JsonIgnore] public string Hint => Missing ? FullPath + "\n文件不可用，可右键移除记录" : FullPath;
}
