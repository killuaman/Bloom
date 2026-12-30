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
    class Entry {
        public string Title,Target,Art,Source;
        public string Key {get{return Target??Roots.FirstOrDefault()??Title;}}
        public override string ToString(){return Title;}
        public List<string> Roots=new List<string>();
        public bool Matches(string path){
            if(String.Equals(Target,path,StringComparison.OrdinalIgnoreCase))return true;
            if(Regex.IsMatch(Path.GetFileName(path),"launcher|bootstrap|start_protected|easyanti|crash|helper|anticheat|setup|unins|reporter|redist|battleye|_BE.exe",RegexOptions.IgnoreCase))return false;
            return Roots.Any(root=>path.StartsWith(root+"\\",StringComparison.OrdinalIgnoreCase));
        }
    }
    List<Entry> library=new List<Entry>();
    string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"BloomSessions");
    string Store(string file){return Path.Combine(folder,file);}
    string[] Read(string file){
        try{return File.ReadAllLines(Store(file));}catch{return new string[0];}
    }
    void Save(string file,params string[] lines){
        try{
            Directory.CreateDirectory(folder);
            var path=Store(file);
            File.WriteAllLines(path+".tmp",lines);
            if(File.Exists(path))File.Replace(path+".tmp",path,null);
            else File.Move(path+".tmp",path);
        }catch(Exception error){
            Label("history").Text="Could not save "+file;
            if(!testing && file!="restore.txt" && file!="background.txt")
                MessageBox.Show(window,"Could not save "+file+". "+error.Message,"Bloom");
        }
    }
    static string Field(string data,string key){
        return Regex.Match(data,"\""+key+"\"\\s+\"([^\"]+)\"",RegexOptions.IgnoreCase).Groups[1].Value;
    }
    static string[] Files(string path,string mask){
        try{return Directory.GetFiles(path,mask);}catch{return new string[0];}
    }
    static string[] Dirs(string path){
        try{return Directory.GetDirectories(path);}catch{return new string[0];}
    }
    static string Cover(string steam,string id){
        string cache=Path.Combine(steam,@"appcache\librarycache",id);
        return new[]{cache}.Concat(Dirs(cache)).SelectMany(d=>new[]{"library_header.jpg","header.jpg"}.Select(f=>Path.Combine(d,f))).FirstOrDefault(File.Exists);
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
    static extern bool QueryFullProcessImageName(IntPtr handle,int flags,System.Text.StringBuilder path,ref int size);
    [DllImport("kernel32.dll")]
    static extern IntPtr OpenProcess(int access,bool inherit,int pid);
    [DllImport("kernel32.dll")]
    static extern bool CloseHandle(IntPtr handle);
    static string ImagePath(Process process){
        var handle=OpenProcess(0x1000,false,process.Id);
        if(handle==IntPtr.Zero)return "";
        try{
            int length=32768;
            var path=new System.Text.StringBuilder(length);
            return QueryFullProcessImageName(handle,0,path,ref length)?path.ToString():"";
        }finally{CloseHandle(handle);}
    }
    List<Entry> Discover(){
        var result=new List<Entry>();
        string steam=null; try{steam=Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam","SteamPath",null) as string;}catch(System.Security.SecurityException){}
        if(String.IsNullOrEmpty(steam))steam=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Steam");
        var roots=new HashSet<string>(StringComparer.OrdinalIgnoreCase){steam};
        try{
            foreach(string line in File.ReadLines(Path.Combine(steam,@"steamapps\libraryfolders.vdf"))){
                string path=Field(line,"path").Replace(@"\\",@"\");
                if(path.Length>0)roots.Add(path);
            }
        }catch{}
        foreach(var drive in DriveInfo.GetDrives().Where(d=>d.DriveType==DriveType.Fixed)){
            roots.Add(drive.Name+"SteamLibrary");
            foreach(string dir in Dirs(drive.Name+"Games").Concat(Dirs(drive.Name+"XboxGames")).Concat(Dirs(drive.Name+"Xbox"))){
                var candidates=Files(dir,"*.exe").Concat(Files(Path.Combine(dir,"Content"),"*.exe"))
                    .Where(f=>!Regex.IsMatch(Path.GetFileName(f),"crash|helper|unins|installer|setup|launcher|redist",RegexOptions.IgnoreCase)).ToArray();
                if(candidates.Length==0)continue;
                string exe=candidates.Length==1?candidates[0]:null;
                bool xbox=dir.IndexOf("Xbox",StringComparison.OrdinalIgnoreCase)>=0;
                var item=new Entry{Title=Path.GetFileName(dir),Source=xbox?"Xbox • auto detect":"Local",Target=xbox?null:exe};
                item.Roots.Add(dir);
                result.Add(item);
            }
        }
        foreach(string root in roots){
            string apps=Path.Combine(root,"steamapps");
            foreach(string file in Files(apps,"appmanifest_*.acf")){
                try{
                    string data=File.ReadAllText(file),id=Field(data,"appid"),dir=Field(data,"installdir");
                    if(!Regex.IsMatch(id,@"^\d+$") || id=="228980" || dir=="" || dir==".." || dir=="." || Path.GetFileName(dir)!=dir)continue;
                    string path=Path.Combine(apps,"common",dir);
                    if(!Directory.Exists(path))continue;
                    string uri="steam://rungameid/"+id;
                    var entry=result.FirstOrDefault(e=>e.Target==uri);
                    if(entry==null){
                        entry=new Entry{Title=Field(data,"name"),Target=uri,Source="Steam",Art=Cover(steam,id)};
                        result.Add(entry);
                    }
                    entry.Roots.Add(path);
                }catch{}
            }
        }
        foreach(var manifest in Files(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),@"Epic\EpicGamesLauncher\Data\Manifests"),"*.item")){
            try{
                var json=new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Dictionary<string,object>>(File.ReadAllText(manifest));
                var path=(string)json["InstallLocation"];
                if(!Directory.Exists(path)||String.IsNullOrEmpty((string)json["LaunchExecutable"]))continue;
                var entry=new Entry{Title=(string)json["DisplayName"],Source="Epic Games",Target="com.epicgames.launcher://apps/"+Uri.EscapeDataString((string)json["AppName"])+"?action=launch&silent=true"};
                entry.Roots.Add(path.TrimEnd('\\'));
                result.Add(entry);
            }catch{}
        }
        ScanStores(result);
        foreach(string path in Read("games.txt").Where(File.Exists))
            {
                var entry=result.FirstOrDefault(e=>e.Matches(path));
                if(entry==null)result.Add(new Entry{Title=Path.GetFileNameWithoutExtension(path),Target=path,Source="Added"});
                else if(entry.Source=="Local")entry.Target=path;
            }
        return result.OrderBy(e=>e.Title).ToList();
    }
    static void ScanStores(List<Entry> games){
        var locations=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(var drive in DriveInfo.GetDrives().Where(d=>d.DriveType==DriveType.Fixed)){
            foreach(var emulator in Files(drive.Name+"Emulators","*.exe")){
                if(Regex.IsMatch(Path.GetFileName(emulator),@"^(dolphin|pcsx2|rpcs3|retroarch|duckstation|cemu|xenia|ppsspp)",RegexOptions.IgnoreCase))
                    games.Add(new Entry{Title=Path.GetFileNameWithoutExtension(emulator),Source="Emulator",Target=emulator});
            }
            foreach(var store in new[]{"Riot Games","EA Games","Origin Games","GOG Games","Battle.net",@"Ubisoft Game Launcher\games","Emulators","Epic Games"}){
                foreach(string root in new[]{"","Program Files\\","Program Files (x86)\\","Program Files (x86)\\Ubisoft\\"}){
                    foreach(var path in Dirs(Path.Combine(drive.Name,root,store))){
                        if(!Regex.IsMatch(Path.GetFileName(path),"Client|Launcher|Cache|\\.old|^DirectX|^_"))locations[path]=store.Split('\\')[0];
                    }
                }
            }
        }
        foreach(string key in new[]{@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",@"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"}){
            try{
                using(var parent=Registry.LocalMachine.OpenSubKey(key)){
                    if(parent==null)continue;
                    foreach(string sub in parent.GetSubKeyNames())try{
                        using(var k=parent.OpenSubKey(sub)){
                            string pub=k.GetValue("Publisher") as string;
                            string path=k.GetValue("InstallLocation") as string;
                            if(!String.IsNullOrEmpty(pub) && Regex.IsMatch(pub,"Blizzard|Ubisoft|GOG.com|Electronic Arts|Riot Games",RegexOptions.IgnoreCase)
                                && !String.IsNullOrEmpty(path) && Directory.Exists(path) && path.Length>8
                                && !Regex.IsMatch(Path.GetFileName(path.TrimEnd('\\')),"Client|Launcher|Battle.net|Ubisoft Connect|EA Desktop|GOG Galaxy"))locations[path.TrimEnd('\\')]=pub;
                        }
                    }catch{}
                }
            }catch{}
        }
        foreach(var pair in locations){
            if(games.Any(e=>e.Roots.Contains(pair.Key,StringComparer.OrdinalIgnoreCase)))continue;
            if(!Files(pair.Key,"*.exe").Concat(Files(Path.Combine(pair.Key,"Game"),"*.exe"))
                .Any(f=>!Regex.IsMatch(Path.GetFileName(f),"install|unins|crash|setup",RegexOptions.IgnoreCase))
                && !Directory.Exists(Path.Combine(pair.Key,"live")))continue;
            var found=new Entry{Title=Path.GetFileName(pair.Key),Source=pair.Value};
            found.Roots.Add(pair.Key);
            games.Add(found);
        }
    }
    Brush ColorOf(string hex){return (Brush)new BrushConverter().ConvertFromString(hex);}
    void Draw(){
        var panel=Find<System.Windows.Controls.Primitives.UniformGrid>("cards");
        panel.Children.Clear();
        FillGames();
        panel.Columns=window.ActualWidth>1270?4:3;
        Label("count").Text=library.Count==0?"Add your first game":"Installed  ·  "+library.Count;
        foreach(var item in library){
            var tile=new StackPanel();
            var art=new Border{Height=94,CornerRadius=new CornerRadius(14),Background=ColorOf(new[]{"#51456F","#305958","#784A52"}[panel.Children.Count%3])};
            art.Child=new TextBlock{Text=String.Concat(item.Title.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries).Take(2).Select(word=>word[0])).ToUpperInvariant(),FontSize=32,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            if(File.Exists(item.Art))try{
                var bitmap=new System.Windows.Media.Imaging.BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption=System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                bitmap.UriSource=new Uri(item.Art);
                bitmap.DecodePixelWidth=420;
                bitmap.EndInit();
                art.Background=new ImageBrush(bitmap){Stretch=Stretch.UniformToFill};
                art.Child=null;
            }catch{}
            tile.Children.Add(art);
            tile.Children.Add(new TextBlock{Text=item.Title,FontSize=16,TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(6,9,5,3)});
            tile.Children.Add(new TextBlock{Text=item.Source+(item.Target==null?"":"    •    Play  ▶"),Foreground=ColorOf("#D0BBFF"),Margin=new Thickness(6,0,0,5)});
            var button=new Button{Content=tile,HorizontalContentAlignment=HorizontalAlignment.Stretch,Padding=new Thickness(9),Margin=new Thickness(0,0,10,10),Background=ColorOf("#292631"),ToolTip=item.Title};
            button.Click+=delegate{
                try{
                    if(game!=null){Page(0);Label("info").Text="End the current session to start another.";return;}
                    Page(0);
                    deadline=DateTime.UtcNow.AddMinutes(3);
                    if(item.Target==null){Label("info").Text="Start "+item.Title+" from its launcher. Bloom will watch for it.";pending=item;return;}
                    
                    var start=new ProcessStartInfo(item.Target){UseShellExecute=true};
                    if(Path.IsPathRooted(item.Target))start.WorkingDirectory=Path.GetDirectoryName(item.Target);
                    var launched=Process.Start(start);
                    if(launched!=null)launched.Dispose();
                    pending=item;
                    Label("info").Text="Waiting for "+item.Title+" to open…";
                }catch(Exception ex){MessageBox.Show(window,ex.Message,"Bloom");}
            };
            button.Foreground=Brushes.White;
            var group=new StackPanel();
            group.Children.Add(button);
            var edit=new Button{Content="Profile   ·   "+Mode(item)+"   ›",Margin=new Thickness(0,0,10,15),Padding=new Thickness(6,6,6,6)};
            edit.Click+=delegate{Choice("which").SelectedItem=item;Page(2);};
            group.Children.Add(edit);
            panel.Children.Add(group);
        }
    }
    async void Scan(){
        if(!Btn("scan").IsEnabled)return;
        Btn("launch").IsEnabled=false;
        Btn("scan").IsEnabled=false;
        try{
            library=await System.Threading.Tasks.Task.Run(()=>Discover());
            Draw();
            if(!testing && window.IsLoaded)Detect();
        }catch(Exception e){Label("history").Text=e.Message;}
        finally{Btn("scan").IsEnabled=true;Btn("launch").IsEnabled=true;}
    }
    DateTime deadline;
    Entry pending;
    long ignored;
    Stopwatch elapsed=new Stopwatch();
    delegate bool EnumProc(IntPtr window,IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc callback,IntPtr data);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out int pid);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    static IEnumerable<Process> Candidates(int testPid){
        var ids=new HashSet<int>();
        int foreground;
        GetWindowThreadProcessId(GetForegroundWindow(),out foreground);
        if(testPid!=0)ids.Add(testPid);
        else EnumWindows(delegate(IntPtr w,IntPtr data){
            int id;
            if(IsWindowVisible(w) && GetWindowThreadProcessId(w,out id)!=0)ids.Add(id);
            return true;
        },IntPtr.Zero);
        foreach(int id in ids.OrderByDescending(i=>i==foreground)){
            Process p;
            try{p=Process.GetProcessById(id);}catch{continue;}
            yield return p;
        }
    }
    void Detect(int testPid=0){
        if(pending!=null && DateTime.UtcNow>deadline){
            pending=null;
            if(game==null)Label("info").Text="Game window not detected. Try Monitor to attach manually.";
        }
        if(game!=null || (pending==null && Find<CheckBox>("auto").IsChecked!=true))return;
        using(var self=Process.GetCurrentProcess()){
            foreach(var p in Candidates(testPid)){
                try{
                    if(game!=null)break;
                    if(p.Id==self.Id || (testPid==0 ? p.MainWindowHandle==IntPtr.Zero : p.Id!=testPid) || p.SessionId!=self.SessionId || p.StartTime.Ticks==ignored)continue;
                    string path=ImagePath(p);
                    if(path.Length==0)continue;
                    var item=pending!=null && pending.Matches(path)?pending:Find<CheckBox>("auto").IsChecked==true?library.FirstOrDefault(e=>e.Matches(path)):null;
                    if(item==null)continue;
                    Begin(p,item);
                    if(game==null)continue;
                    Label("title").Text=item.Title;
                    pending=null;
                }catch{}
                finally{if(p!=game)p.Dispose();}
            }
        }
    }
}
