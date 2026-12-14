using System.Diagnostics;
using System.IO;
using System.Text;
using System.Security.Cryptography;

namespace MarkLite.Services;

public static class MarkdownFile
{
    public static bool Accepts(string path) =>
        string.Equals(Path.GetExtension(path), ".md", StringComparison.OrdinalIgnoreCase);

    public sealed record Document(string Path, string Content, Encoding Encoding, string Hash);

    public static async Task<Document> CreateAsync(string path, string content)
    {
        if (!Accepts(path)) throw new ArgumentException("请使用 .md 扩展名。");
        var full = Path.GetFullPath(path);
        var temp = Path.Combine(Path.GetDirectoryName(full)!, Path.GetRandomFileName());
        var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, true);
        try
        {
            await using (stream) await stream.WriteAsync(Encoding.UTF8.GetBytes(content));
            File.Move(temp, full, overwrite: false);
        }
        finally { File.Delete(temp); }
        return await ReadAsync(full);
    }

    public static async Task<Document> ReadAsync(string path)
    {
        if (!Accepts(path)) throw new ArgumentException("请选择 .md 文件。");
        var fullPath = Path.GetFullPath(path);
        var bytes = await File.ReadAllBytesAsync(fullPath);
        using var reader = new StreamReader(new MemoryStream(bytes), new UTF8Encoding(false, true), true);
        var text = await reader.ReadToEndAsync();
        return new(fullPath, text, reader.CurrentEncoding, Convert.ToHexString(SHA256.HashData(bytes)));
    }

    public static async Task<Document> SaveAsync(Document original, string text)
    {
        var path = original.Path;
        var bytes = await File.ReadAllBytesAsync(path);
        if (Convert.ToHexString(SHA256.HashData(bytes)) != original.Hash)
            throw new IOException("磁盘文件已被其他程序更改。请先复制保留当前修改，再重新打开文件。");
        if (original.Content.Contains("\r\n")) text = text.ReplaceLineEndings("\r\n");
        var temp = Path.Combine(Path.GetDirectoryName(path)!, Path.GetRandomFileName());
        try
        {
            await File.WriteAllTextAsync(temp, text, original.Encoding);
            File.Replace(temp, path, null);
        }
        finally { File.Delete(temp); }
        return await ReadAsync(path);
    }

    public static void Reveal(string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("文件已移动、删除或暂时不可用。");
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"")
        {
            UseShellExecute = true
        });
    }
}
