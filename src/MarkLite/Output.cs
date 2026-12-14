using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using Microsoft.Win32;
using MarkLite.Services;

namespace MarkLite;
public partial class MainWindow
{
    private async Task Peek(int pane,JsonElement data)
    {
        if(documents[pane] is not {} d)return;
        try{
            var href=data.GetProperty("href").GetString()!;
            var raw=Uri.UnescapeDataString(href.Split('#','?')[0]);
            if(Uri.TryCreate(raw,UriKind.Absolute,out var uri)){
                if(!uri.IsFile||uri.IsUnc)return;
                raw=uri.LocalPath;
            }
            var path=Path.GetFullPath(raw,Path.GetDirectoryName(d.Path)!);
            if(path.StartsWith(@"\\")||!MarkdownFile.Accepts(path)||string.Equals(path,d.Path,StringComparison.OrdinalIgnoreCase))return;
            using var reader=new StreamReader(new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete),Encoding.UTF8,true);
            var chars=new char[4096];
            int n=await reader.ReadBlockAsync(chars);
            if(d==documents[pane])editor.Send(new{type="peeked",pane,id=data.GetProperty("id").GetInt32(),text=new string(chars,0,n),name=Path.GetFileName(path)});
        }catch(Exception e) when(e is IOException or ArgumentException or UnauthorizedAccessException or NotSupportedException){}
    }
    private async Task Export(int pane,bool pdf)
    {
        if(documents[pane] is not {} d)return;
        var picker=new SaveFileDialog{Title="导出为 PDF",Filter="PDF 文件|*.pdf",DefaultExt=".pdf",FileName=Path.GetFileNameWithoutExtension(d.Path)+".pdf"};
        if(pdf&&picker.ShowDialog(this)!=true)return;
        if(pdf&&Path.GetExtension(picker.FileName).ToLowerInvariant()!=".pdf")throw new IOException("请选择 PDF 文件名。");
        try{
            var result=await editor.Request("output",pane,new{pdf});
            if(pdf){
                var path=picker.FileName;
                var temp=Path.Combine(Path.GetDirectoryName(path)!,Guid.NewGuid()+".pdf");
                try{
                    var settings=Browser.CoreWebView2.Environment.CreatePrintSettings();
                    settings.ShouldPrintBackgrounds=true;settings.ShouldPrintHeaderAndFooter=false;
                    if(!await Browser.CoreWebView2.PrintToPdfAsync(temp,settings))throw new IOException("PDF 导出失败。");
                    File.Move(temp,path,true);
                }finally{File.Delete(temp);}
            }else{
                var html=result.GetProperty("html").GetString()!;
                var text=result.GetProperty("text").GetString()!;
                var baseDir=Path.GetDirectoryName(d.Path)!;
                html=await Task.Run(()=>Regex.Replace(html,
                    $@"(<img\b[^>]*?\bsrc="")https://pane{pane}\.local/([^""?]+)(?:\?[^""]*)?""",
                    match=>{
                        try{
                            var relative=Uri.UnescapeDataString(match.Groups[2].Value).Replace('/','\\');
                            if(Path.IsPathRooted(relative)||relative.Contains(':')||relative.Split('\\').Contains(".."))return match.Value;
                            var path=Path.GetFullPath(relative,baseDir);
                            var mime=Path.GetExtension(path).ToLowerInvariant() switch{
                                ".png"=>"png",".jpg" or ".jpeg"=>"jpeg",".gif"=>"gif",".webp"=>"webp",".bmp"=>"bmp",_=>null};
                            if(mime==null||!File.Exists(path))return match.Value;
                            return match.Groups[1].Value+"data:image/"+mime+";base64,"+Convert.ToBase64String(File.ReadAllBytes(path))+"\"";
                        }catch(Exception e) when(e is IOException or UnauthorizedAccessException or ArgumentException){return match.Value;}
                    },RegexOptions.IgnoreCase));
                var clip=new DataObject();
                clip.SetText(text,TextDataFormat.UnicodeText);
                clip.SetData(DataFormats.Html,new MemoryStream(Encoding.UTF8.GetBytes(ClipboardHtml(html))));
                Clipboard.SetDataObject(clip,true);
            }
            editor.Send(new{type="hint",pane,text=pdf?"已导出 PDF":"已复制富文本"});
        }finally{editor.Send(new{type="outputEnd",pane});}
    }
    private static string ClipboardHtml(string fragment)
    {
        const string header="Version:1.0\r\nStartHTML:{0:D10}\r\nEndHTML:{1:D10}\r\nStartFragment:{2:D10}\r\nEndFragment:{3:D10}\r\n";
        const string before="<html><head><meta charset=\"utf-8\"></head><body><!--StartFragment-->";
        const string after="<!--EndFragment--></body></html>";
        int start=string.Format(header,0,0,0,0).Length;
        int first=start+before.Length,last=first+Encoding.UTF8.GetByteCount(fragment);
        return string.Format(header,start,last+after.Length,first,last)+before+fragment+after;
    }
}
