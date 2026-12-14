using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using MarkLite.Services;

namespace MarkLite;
public partial class MainWindow
{
    private bool autoSave;
    private readonly FileSystemWatcher?[] watches=new FileSystemWatcher?[4];
    private readonly int[] signals=new int[4];
    private readonly bool[] conflicts=new bool[4];
    private readonly string?[] caches=new string?[4];
    private readonly string?[] lastText=new string?[4];
    private readonly DispatcherTimer recoveryTimer=new(){Interval=TimeSpan.FromSeconds(4)};
    private static readonly string RecoveryDir=Path.Combine(Assets.Home,"Recovery");
    private record Backup(string Path,string Text,string Hash,int ProcessId);
    private void Forget(int i,bool cleanup=false)
    {
        try{
            if(caches[i] is {} file)File.Delete(file);
            if(cleanup&&documents[i] is {} d&&Assets.Draft(d))Assets.Cleanup(d.Path);
        }catch(IOException){}catch(UnauthorizedAccessException){}
        caches[i]=null;lastText[i]=null;
    }
    private void Watch(int i)
    {
        watches[i]?.Dispose();watches[i]=null;signals[i]++;conflicts[i]=false;
        if(documents[i] is not {} doc||Assets.Draft(doc))return;
        try{
            var watcher=new FileSystemWatcher(Path.GetDirectoryName(doc.Path)!,Path.GetFileName(doc.Path));
            watches[i]=watcher;
            void Change(object? sender,EventArgs args)=>Dispatcher.InvokeAsync(async ()=>{
                if(watches[i]!=watcher||closing||allowClose)return;
                int ticket=++signals[i];await Task.Delay(330);
                if(signals[i]==ticket&&!allowClose)await RunAsync(()=>CheckDisk(i,false));
            });
            watcher.Created+=Change;watcher.Changed+=Change;watcher.Deleted+=Change;watcher.Renamed+=Change;watcher.Error+=Change;
            watcher.EnableRaisingEvents=true;
        }catch(Exception ex) when(ex is IOException or ArgumentException or UnauthorizedAccessException){
            editor.Send(new{type="hint",pane=i,text="文件监听暂不可用"});
        }
    }
    private async Task CheckDisk(int i,bool force)
    {
        if(documents[i] is not {} doc||Assets.Draft(doc)||allowClose)return;
        MarkdownFile.Document? next=null;
        for(int retry=0;retry<4;retry++)
        {
            try{next=await MarkdownFile.ReadAsync(doc.Path);break;}
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException){await Task.Delay(120);}
        }
        if(next?.Hash==doc.Hash){
            conflicts[i]=false;editor.Send(new{type="resolved",pane=i});return;
        }
        if(next!=null){
            var reply=await editor.Request("reload",i,new{text=next.Content,force});
            if(reply.GetProperty("ok").GetBoolean()){
                documents[i]=next;conflicts[i]=false;Forget(i);return;
            }
        }
        conflicts[i]=true;
        editor.Send(new{type="conflict",pane=i,missing=next==null});
    }
    private async Task Cache(int i,string text)
    {
        if(documents[i] is not {} d||lastText[i]==text)return;
        Directory.CreateDirectory(RecoveryDir);
        var path=caches[i]??=Path.Combine(RecoveryDir,Guid.NewGuid().ToString("N")+".json");
        var temp=path+".tmp";
        await File.WriteAllBytesAsync(temp,JsonSerializer.SerializeToUtf8Bytes(new Backup(d.Path,text,d.Hash,Environment.ProcessId)));
        File.Move(temp,path,true);lastText[i]=text;
    }
    private async Task BackgroundSave(int i,bool save)
    {
        if(allowClose||closing||documents[i] is not {} d)return;
        var s=await editor.Request("inspect",i);
        if(s.GetProperty("busy").GetBoolean())return;
        if(!s.GetProperty("dirty").GetBoolean()){Forget(i);return;}
        var text=s.GetProperty("text").GetString()!;
        await Cache(i,text);
        if(!save||!autoSave||Assets.Draft(d)||conflicts[i])return;
        var peers=order.Where(j=>j!=i&&string.Equals(documents[j]?.Path,d.Path,StringComparison.OrdinalIgnoreCase)).ToArray();
        foreach(var j in peers){
            var peer=await editor.Request("inspect",j);
            if(peer.GetProperty("dirty").GetBoolean()||peer.GetProperty("busy").GetBoolean()){
                editor.Send(new{type="hint",pane=i,text="同文件多窗编辑，暂停自动保存"});return;
            }
        }
        try{
            var saved=await MarkdownFile.SaveAsync(d,text);
            documents[i]=saved;
            editor.Send(new{type="autoDone",pane=i,text});
            Forget(i);
            foreach(var j in peers)await CheckDisk(j,false);
        }catch(IOException){await CheckDisk(i,false);editor.Send(new{type="hint",pane=i,text="未自动保存，请检查磁盘文件"});}
        catch(UnauthorizedAccessException){editor.Send(new{type="hint",pane=i,text="没有写入权限，已保留草稿"});}
    }
    private bool caching;
    private async Task BeginRecovery()
    {
        editor.Send(new{type="auto",enabled=autoSave});
        recoveryTimer.Tick+=async (_,_)=>{
            if(caching||closing)return;
            caching=true;
            try{await RunAsync(async ()=>{
                foreach(int i in order.ToArray())if(unsaved.Contains(i)||caches[i]!=null)await BackgroundSave(i,false);
            });}finally{caching=false;}
        };
        recoveryTimer.Start();
        if(!Directory.Exists(RecoveryDir))return;
        var pending=new List<(string file,Backup item)>();
        foreach(var file in Directory.GetFiles(RecoveryDir,"*.json").OrderByDescending(File.GetLastWriteTimeUtc))
        {
            try{
                var item=JsonSerializer.Deserialize<Backup>(await File.ReadAllBytesAsync(file));
                if(item==null)continue;
                if(item.ProcessId!=Environment.ProcessId){
                    try{using var proc=System.Diagnostics.Process.GetProcessById(item.ProcessId);if(proc.ProcessName=="MDLite")continue;}
                    catch(ArgumentException){}
                }
                pending.Add((file,item));
            }catch(Exception e) when(e is IOException or JsonException or UnauthorizedAccessException){}
        }
        if(pending.Count==0)return;
        var choice=Prompt($"检测到 {pending.Count} 份未保存内容。恢复后将暂停自动保存，直到手动确认保存。","恢复文档",MessageBoxButton.YesNoCancel,"恢复","放弃");
        if(choice==MessageBoxResult.Cancel)return;
        foreach(var (file,item) in pending){
            if(choice==MessageBoxResult.No){File.Delete(file);if(item.Hash=="")Assets.Cleanup(item.Path);continue;}
            if(order.Count>=3&&documents[active]!=null)break;
            var path=item.Path;
            var draft=item.Hash==""||!File.Exists(path);
            if(draft&&item.Hash!="")path=Assets.DraftPath();
            await OpenFiles([path],active,documents[active]==null?0:1,template:draft?"":null,recovery:item,recoveryFile:file);
        }
    }
}
