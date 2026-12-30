using System;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Win32;
partial class Bloom {
    [DllImport("powrprof.dll")] static extern uint PowerGetActiveScheme(IntPtr root,out IntPtr ptr);
    [DllImport("powrprof.dll")] static extern uint PowerSetActiveScheme(IntPtr root,ref Guid scheme);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr ptr);
    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle,out long kernel,out long user);
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx([In,Out] ulong[] data);
    static readonly Guid high = new Guid("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");
    static Guid Plan(){
        IntPtr ptr;
        if(PowerGetActiveScheme(IntPtr.Zero,out ptr)!=0) return Guid.Empty;
        try{return (Guid)Marshal.PtrToStructure(ptr,typeof(Guid));}
        finally{LocalFree(ptr);}
    }
    void Plot(string name,double value){
        var points=Find<System.Windows.Shapes.Polyline>(name).Points;
        if(points.Count==34)points.RemoveAt(0);
        points.Add(new Point(0,44-value*.43));
        for(int i=0;i<points.Count;i++)points[i]=new Point(i*5,points[i].Y);
    }
    T Find<T>(string name) where T:class {return window.FindName(name) as T;}
    Button Btn(string name){return Find<Button>(name);}
    TextBlock Label(string name){return Find<TextBlock>(name);}
    ListView list;
    Process game;
    Guid original;
    ProcessPriorityClass? previous;
    long lastIdle,lastTotal;
    Stopwatch clock=Stopwatch.StartNew();
    public class Row {
        public string Name{get;set;}
        public int Id{get;set;}
        public long Started;
        public string Cpu{get;set;}
        public string Ram{get;set;}
        public double Time,Sample;
    }
    void Update(bool rebuild){
        long idle,kernel,user;
        ulong[] memory=new ulong[8];
        memory[0]=64;
        if(GetSystemTimes(out idle,out kernel,out user) && GlobalMemoryStatusEx(memory)){
            long total=kernel+user;
            if(lastTotal>0 && total>lastTotal)
                Label("load").Text=String.Format("CPU {0:0}%    RAM {1}%",100-100.0*(idle-lastIdle)/(total-lastTotal),memory[0]>>32);
            if(lastTotal>0 && total>lastTotal){
                Plot("cpuLine",100-100.0*(idle-lastIdle)/(total-lastTotal));
                Plot("ramLine",memory[0]>>32);
            }
            if(lastTotal>0 && total>lastTotal)cpu=100-100.0*(idle-lastIdle)/(total-lastTotal);
            ram=memory[0]>>32;
            totalGB=memory[1]/1073741824.0;
            freeGB=memory[2]/1073741824.0;
            lastTotal=total;
            lastIdle=idle;
        }
        Guid current=Plan();
        Label("plan").Text="Power plan · "+(current==high?"High performance":current==Guid.Empty?"Unavailable":current.ToString().StartsWith("381b4222")?"Balanced":current.ToString().StartsWith("a1841308")?"Power saver":"Custom");
        if(!rebuild && !Find<StackPanel>("page3").IsVisible)return;
        var rows=list.Items.Cast<Row>().ToList();
        if(rebuild){
            rows.Clear();
            using(var self=Process.GetCurrentProcess()){
                foreach(var p in Candidates(0)) using(p){
                    try{
                        if(p.Id!=self.Id && p.MainWindowHandle!=IntPtr.Zero && p.SessionId==self.SessionId)
                            rows.Add(new Row{Name=p.ProcessName,Id=p.Id,Started=p.StartTime.Ticks});
                    }catch{}
                }
            }
            list.ItemsSource=rows.OrderBy(r=>r.Name).ToList();
        }
        foreach(var row in rows){
            try{
                using(var p=Resolve(row)){
                    double now=clock.Elapsed.TotalSeconds,time=p.TotalProcessorTime.TotalSeconds;
                    row.Cpu=row.Sample==0?"…":((time-row.Time)*100/(now-row.Sample)/Environment.ProcessorCount).ToString("0.0")+"%";
                    row.Time=time;
                    row.Sample=now;
                    row.Ram=(p.WorkingSet64/1048576)+" MB";
                }
            }catch{row.Cpu="Exited";row.Ram="—";}
        }
        list.Items.Refresh();
        if(rebuild)OverlayCheck();
    }
    Process Resolve(Row row){
        if(row==null)throw new Exception("Select an app in the list first.");
        var p=Process.GetProcessById(row.Id);
        if(p.StartTime.Ticks!=row.Started){p.Dispose();throw new Exception("Refresh the list and select the app again.");}
        return p;
    }
    void Active(bool active){
        foreach(string key in new[]{"attach"})Btn(key).Visibility=active?Visibility.Collapsed:Visibility.Visible;
        Btn("reapply").Visibility=active?Visibility.Visible:Visibility.Collapsed;
        Btn("stop").Visibility=active?Visibility.Visible:Visibility.Collapsed;
        Btn("browse").Visibility=active?Visibility.Collapsed:Visibility.Visible;
        Label("status").Text=active?"Session active":Find<CheckBox>("auto").IsChecked==true?"Watching for games":"Manual mode";
    }
    bool Recover(){
        if(!RestoreBackground())return false;
        var data=Read("restore.txt");
        if(data.Length==0)return true;
        try{
            if(data.Length!=4)return false;
            if(data[2]=="True"){
                Process target=null;
                try{target=Process.GetProcessById(int.Parse(data[0]));}catch(ArgumentException){}
                if(target!=null)using(target){
                    if(!target.HasExited && target.StartTime.Ticks==long.Parse(data[1]) &&
                        target.PriorityClass==ProcessPriorityClass.AboveNormal)
                        target.PriorityClass=ProcessPriorityClass.Normal;
                }
            }
            Guid old=new Guid(data[3]);
            if(old!=Guid.Empty){
                var current=Plan();
                if(current==Guid.Empty || (current==high && PowerSetActiveScheme(IntPtr.Zero,ref old)!=0))return false;
            }
            File.Delete(Store("restore.txt"));
            return true;
        }catch{return false;}
    }
    bool Journal(Process process,bool raised,Guid plan){
        var data=new[]{process.Id.ToString(),process.StartTime.Ticks.ToString(),raised.ToString(),plan.ToString()};
        Save("restore.txt",data);
        return Read("restore.txt").SequenceEqual(data);
    }
    void Begin(Process p,Entry item=null){
        if(p==null || p.HasExited)throw new Exception("Launcher exited. Refresh the list and select the running game.");
        if(!Recover()){
            Label("info").Text="Could not restore the last session. Check Windows power settings and restart Bloom.";
            return;
        }
        if(item==null){
            string path=ImagePath(p);
            item=library.FirstOrDefault(entry=>entry.Matches(path));
        }
        sessionItem=item??new Entry{Title=p.ProcessName,Target=ImagePath(p)};
        string mode=Mode(sessionItem);
        sessionMode=mode;
        ignored=0;
        var settings=Options(mode);
        Label("title").Text=sessionItem.Title;
        Tint();
        game=p;
        Choice("which").SelectedIndex=library.IndexOf(sessionItem)+1;
        samples=limited=0;
        maxTemp=-1;
        elapsed.Restart();
        Label("eyebrow").Text="SESSION   00:00:00";
        Active(true);
        var notes=new List<string>{mode};
        if(settings[1]){
            try{
                var before=p.PriorityClass;
                if(before==ProcessPriorityClass.Normal && Journal(p,true,Guid.Empty)){
                    p.PriorityClass=ProcessPriorityClass.AboveNormal;
                    previous=before;
                    notes.Add("Priority raised");
                }else notes.Add("Existing priority kept");
            }catch{notes.Add("Priority unavailable");}
        }
        if(settings[0]){
            var plan=Plan();
            Guid target=high;
            if(plan==high)notes.Add("High performance already active");
            else if(SystemParameters.PowerLineStatus!=PowerLineStatus.Online)notes.Add("AC power required");
            else if(plan!=Guid.Empty && Journal(p,previous.HasValue,plan) && PowerSetActiveScheme(IntPtr.Zero,ref target)==0){
                original=plan;
                notes.Add("High performance enabled");
            }else notes.Add("Power change unavailable");
        }
        try{if(!p.HasExited)Journal(p,previous.HasValue,original);}catch{}
        if(settings[2])notes.Add(LowerApproved()+" background processes lowered");
        if(mode=="Competitive")notes.Add("See Benchmarks for capture status");
        Label("info").Text=String.Join("  •  ",notes);
        Notify("Session started",sessionItem.Title+" · "+mode);
        if(mode=="Competitive" && !testing)StartCapture(false);
    }
    static ProcessPriorityClass CurrentPriority(Process process){
        process.Refresh();
        return process.PriorityClass;
    }
    bool End(){
        if(game==null)return true;
        if(previous.HasValue){
            try{
                if(!game.HasExited && CurrentPriority(game)==ProcessPriorityClass.AboveNormal)game.PriorityClass=previous.Value;
                previous=null;
            }catch{if(game.HasExited)previous=null;}
        }
        if(original!=Guid.Empty){
            Guid current=Plan();
            if(current!=Guid.Empty && (current!=high || PowerSetActiveScheme(IntPtr.Zero,ref original)==0))original=Guid.Empty;
        }
        if(!RestoreBackground() || original!=Guid.Empty || previous.HasValue){
            Label("info").Text="Restore failed. Click End session to retry.";
            return false;
        }
        Save("restore.txt");
        elapsed.Stop();
        string summary="Last session   •   "+Label("title").Text+"   •   "+elapsed.Elapsed.ToString(@"hh\:mm\:ss");
        Label("history").Text=summary;
        Save("last.txt",summary);
        Save("sessions.txt",new[]{DateTime.Now.ToString("g")+"   ·   "+sessionItem.Title+"   ·   "+sessionMode+"   ·   "+elapsed.Elapsed.ToString(@"hh\:mm\:ss")+SessionDetail()}.Concat(Read("sessions.txt")).Take(100).ToArray());
        Recent();
        Notify("Settings restored",summary);
        sessionItem=null;
        Tint();
        Label("eyebrow").Text="GAME SESSION";
        game.Dispose();
        game=null;
        Active(false);
        Label("title").Text="Ready to play";
        Label("info").Text="Session ended. Open another game to play.";
        return true;
    }
    void Click(string key,Action action){
        Btn(key).Click+=delegate{try{action();}catch(Exception e){MessageBox.Show(window,e.Message,"Bloom");}};
    }
    void CheckExit(){
        if(game!=null && game.HasExited)End();
    }

    string sessionMode,overlay="";
    Entry sessionItem;
    readonly string[] modes={"Monitor only","Balanced","Performance","Competitive","Custom"};
    Dictionary<string,string> profiles=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    ComboBox Choice(string name){return Find<ComboBox>(name);}
    bool On(string name){return Find<CheckBox>(name).IsChecked==true;}
    string Mode(Entry entry){
        string saved;
        if(entry!=null && profiles.TryGetValue(entry.Key,out saved))return saved;
        return profiles.TryGetValue("*",out saved)?saved:"Balanced";
    }
    bool[] Options(string mode){
        if(mode=="Custom")return custom;
        bool boost=mode=="Performance" || mode=="Competitive";
        return new[]{mode!="Monitor only",boost,boost};
    }
    bool[] custom={true,false,false};
    string[] switches={"power","priority","quiet"};
    void Recent(){
        var entries=Read("sessions.txt");
        Label("history").Text=entries.Length>0?String.Join("\n",entries.Take(3)):Read("last.txt").FirstOrDefault()??"Your sessions will appear here.";
    }
    void FillGames(){
        var selected=Choice("which").SelectedItem as Entry;
        Choice("which").ItemsSource=new object[]{"Default for all games"}.Concat(library.Cast<object>()).ToList();
        Choice("which").SelectedIndex=selected==null?0:library.FindIndex(x=>x.Key==selected.Key)+1;
    }
    void ShowOptions(){
        var mode=Choice("profile").SelectedItem as string;
        if(mode==null)return;
        var values=Options(mode);
        for(int i=0;i<3;i++){
            var box=Find<CheckBox>(switches[i]);
            box.IsChecked=values[i];
            box.IsEnabled=mode=="Custom";
        }
        Label("profileInfo").Text=new Dictionary<string,string>{
            {"Balanced","Temporary power plan only. Keeps your game and other apps at their existing priorities."},
            {"Performance","Adds game priority and lowers CPU priority for approved apps."},
            {"Competitive","Performance settings plus an automatic 60-second frame capture after 10 seconds, when permitted. No elevation prompt."},
            {"Custom","Choose your own combination. The Custom preset is shared by all games using it."},
            {"Monitor only","Record a baseline with no changes to power or process priorities."}
        }[mode];
    }
    void SetupProfiles(){
        foreach(var line in Read("profiles.txt")){
            var row=line.Split('\t');
            if(row.Length==2 && modes.Contains(row[1]))profiles[row[0]]=row[1];
        }
        var values=Read("custom.txt");
        if(values.Length==3)custom=values.Select(v=>v=="True").ToArray();
        else if(Read("settings.txt").Length==3){
            var old=Read("settings.txt");
            custom=new[]{old[1]=="True",old[2]=="True",false};
            if(!profiles.ContainsKey("*"))profiles["*"]="Custom";
        }
        Choice("profile").ItemsSource=modes;
        Choice("profile").SelectionChanged+=delegate{ShowOptions();};
        Choice("which").SelectionChanged+=delegate{
            Choice("profile").SelectedItem=Mode(Choice("which").SelectedItem as Entry);
            ShowOptions();
        };
        FillGames();
        RefreshApprovals();
        Click("reapply",delegate{
            if(game==null || game.HasExited)return;
            if(capturing)throw new Exception("Wait for the current benchmark to finish.");
            var active=sessionItem;
            var process=Process.GetProcessById(game.Id);
            try{
                if(process.StartTime==game.StartTime && End()){
                    Begin(process,active);
                    Page(0);
                }
            }finally{if(process!=game)process.Dispose();}
        });
        Click("apply",delegate{
            var item=Choice("which").SelectedItem as Entry;
            string mode=(string)Choice("profile").SelectedItem;
            if(mode=="Custom"){
                custom=switches.Select(On).ToArray();
                Save("custom.txt",custom.Select(v=>v.ToString()).ToArray());
            }
            profiles[item==null?"*":item.Key]=mode;
            Save("profiles.txt",profiles.Select(p=>p.Key+"\t"+p.Value).ToArray());
            Draw();
            Label("saved").Text="Saved for "+(item==null?"the default profile":item.Title)+". Applies to the next session.";
        });
        Click("approve",delegate{
            using(var p=Resolve(list.SelectedItem as Row)){
                var path=ImagePath(p);
                if(!Eligible(path) || (game!=null && game.Id==p.Id))throw new Exception("Choose a browser, Discord, Spotify, OneDrive, Dropbox, Slack or Teams.");
                var updated=Read("approved.txt").Concat(new[]{path}).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                Save("approved.txt",updated);
                RefreshApprovals();
                Choice("allowed").SelectedItem=path;
                Label("processHint").Text=p.ProcessName+" approved. Performance and Competitive will lower its CPU priority during your next session.";
            }
        });
        Click("remove",delegate{
            var path=Choice("allowed").SelectedItem as string;
            var updated=Read("approved.txt").Where(v=>v!=path).ToArray();
            Save("approved.txt",updated);
            RefreshApprovals();
        });
    }
    void RefreshApprovals(){
        var entries=Read("approved.txt");
        Choice("allowed").ItemsSource=entries;
        Choice("allowed").SelectedIndex=entries.Length>0?0:-1;
        Choice("allowed").Visibility=entries.Length>0?Visibility.Visible:Visibility.Collapsed;
        Btn("remove").Visibility=Choice("allowed").Visibility;
    }
    static bool Eligible(string path){
        return !String.IsNullOrEmpty(path) && !path.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows)+"\\",StringComparison.OrdinalIgnoreCase)
            && Regex.IsMatch(Path.GetFileName(path),@"^(chrome|firefox|brave|msedge|opera|Discord|Spotify|OneDrive|Dropbox|Slack|ms-teams)\.exe$",RegexOptions.IgnoreCase);
    }
    int LowerApproved(){
        var allowed=Read("approved.txt").Where(Eligible).ToArray();
        if(allowed.Length==0)return 0;
        int changed=0;
        var log=new List<string>();
        foreach(var p in Process.GetProcesses())using(p){
            try{
                if(p.Id==game.Id || p.SessionId!=game.SessionId || !allowed.Contains(ImagePath(p),StringComparer.OrdinalIgnoreCase))continue;
                if(library.Any(e=>e.Matches(ImagePath(p))))continue;
                if(LowerProcess(p,log))changed++;
            }catch{}
        }
        return changed;
    }
    bool LowerProcess(Process p,List<string> log){
        if(p.PriorityClass!=ProcessPriorityClass.Normal)return false;
        log.Add(p.Id+"\t"+p.StartTime.Ticks);
        Save("background.txt",log.ToArray());
        if(!Read("background.txt").SequenceEqual(log))return false;
        p.PriorityClass=ProcessPriorityClass.BelowNormal;
        return true;
    }
    bool RestoreBackground(){
        var lines=Read("background.txt");
        foreach(string line in lines){
            try{
                var parts=line.Split('\t');
                using(var p=Process.GetProcessById(int.Parse(parts[0]))){
                    if(p.StartTime.Ticks==long.Parse(parts[1]) && p.PriorityClass==ProcessPriorityClass.BelowNormal)
                        p.PriorityClass=ProcessPriorityClass.Normal;
                }
            }catch(ArgumentException){}catch(InvalidOperationException){}catch{return false;}
        }
        if(lines.Length>0)Save("background.txt");
        return true;
    }
    void OverlayCheck(){
        var found=new HashSet<string>();
        foreach(var p in Process.GetProcesses())using(p){
            if(Regex.IsMatch(p.ProcessName,@"^(obs64|NVIDIA Overlay|GameBar|GameBarFTServer|RTSS|Discord|GameOverlayUI|Medal|Overwolf)$",RegexOptions.IgnoreCase))found.Add(p.ProcessName);
        }
        overlay=found.Count==0?"":"\nOverlay or recording apps present   ·   "+String.Join(", ",found);
    }
}
