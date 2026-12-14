using System.IO;
using System.Text.RegularExpressions;
using System.Text;

namespace MarkLite.Services;

internal static class Assets
{
    internal static readonly string Home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"MarkLite");
    internal static string DraftPath() => Path.Combine(Home,"Drafts",Guid.NewGuid().ToString("N"),"未命名.md");
    internal static bool Draft(MarkdownFile.Document d) => d.Hash.Length==0;
    internal static async Task<string> Add(string document,string extension,byte[] bytes)
    {
        extension=extension.ToLowerInvariant();
        if(extension is not (".png" or ".jpg" or ".jpeg" or ".webp" or ".gif" or ".bmp" or ".avif" or ".svg"))
            throw new IOException("不支持的图片格式。");
        var folder=Path.Combine(Path.GetDirectoryName(document)!,"assets");
        Directory.CreateDirectory(folder);
        var name=$"img-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..8]}{extension}";
        await using var file=new FileStream(Path.Combine(folder,name),FileMode.CreateNew,FileAccess.Write,FileShare.None,8192,true);
        await file.WriteAsync(bytes);
        return "assets/"+name;
    }
    internal static async Task<MarkdownFile.Document> Publish(string source,string path,string text)
    {
        var paths=new Dictionary<string,string>();
        var rx=new Regex(@"(?<=\()assets/img-\d{8}-\d{6}-[a-f0-9]{8}\.[a-z]+(?=[\s)])");
        try
        {
            foreach(Match m in rx.Matches(text))
            {
                if(paths.ContainsKey(m.Value))continue;
                var file=Path.Combine(Path.GetDirectoryName(source)!,m.Value);
                if(!File.Exists(file))throw new IOException("草稿图片缺失："+m.Value);
                paths[m.Value]=await Add(path,Path.GetExtension(file),await File.ReadAllBytesAsync(file));
            }
            return await MarkdownFile.CreateAsync(path,rx.Replace(text,m=>paths[m.Value]));
        }
        catch
        {
            if(!File.Exists(path))foreach(var item in paths.Values)File.Delete(Path.Combine(Path.GetDirectoryName(path)!,item));
            throw;
        }
    }
    internal static void Cleanup(string file)
    {
        var dir=Path.GetDirectoryName(file)!;
        if(Path.GetDirectoryName(dir)!=Path.Combine(Home,"Drafts")||!Guid.TryParseExact(Path.GetFileName(dir),"N",out _))return;
        try{
            var folder=Path.Combine(dir,"assets");
            if(Directory.Exists(folder)){
                foreach(var item in Directory.EnumerateFiles(folder,"img-*"))File.Delete(item);
                Directory.Delete(folder);
            }
            if(Directory.Exists(dir))Directory.Delete(dir);
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
}
