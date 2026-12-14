using System.IO;
using System.Text.Json;
using MarkLite.Services;
using Microsoft.Win32;
namespace MarkLite;

public partial class MainWindow
{
    private async Task ImportImage(int pane,JsonElement data)
    {
        if(documents[pane] is not {} doc)return;
        var id=data.GetProperty("id").GetInt32();
        try
        {
            string ext;
            byte[] bytes;
            if(data.TryGetProperty("bytes",out var buffer)){
                bytes=buffer.GetBytesFromBase64();
                ext=data.GetProperty("ext").GetString()!;
            }else{
                var picker=new OpenFileDialog{Title="插入图片",Filter="图片|*.png;*.jpg;*.jpeg;*.webp;*.gif;*.bmp;*.avif;*.svg"};
                if(picker.ShowDialog(this)!=true)return;
                ext=Path.GetExtension(picker.FileName);bytes=await File.ReadAllBytesAsync(picker.FileName);
            }
            var url=await Assets.Add(doc.Path,ext,bytes);
            if(documents[pane]==doc)editor.Send(new{type="asset",pane,id,url});
        }
        finally{editor.Send(new{type="assetEnd",pane,id});}
    }
    private async Task<bool> SaveDraft(int pane,MarkdownFile.Document draft,string text)
    {
        var save=new SaveFileDialog{Title="另存为 Markdown",Filter="Markdown 文件|*.md",DefaultExt=".md",FileName="未命名.md",OverwritePrompt=false};
        if(save.ShowDialog(this)!=true)return false;
        if(File.Exists(save.FileName)||!MarkdownFile.Accepts(save.FileName))throw new IOException("请选择未占用的 .md 文件名。");
        var saved=await Assets.Publish(draft.Path,save.FileName,text);
        Forget(pane);documents[pane]=saved;Watch(pane);editor.Map(pane,saved.Path);
        editor.Send(new{type="bound",pane,path=saved.Path,name=Path.GetFileName(saved.Path),text=saved.Content});
        if(Assets.Draft(draft))Assets.Cleanup(draft.Path);
        ShowHistory(await store.OpenedAsync(saved.Path));
        return true;
    }
}
