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
using System.Windows.Markup;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Reflection;
using Forms=System.Windows.Forms;
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
[assembly: AssemblyVersion("3.0.0.0")]
[assembly: AssemblyProduct("Bloom")]
partial class Bloom {
    Window window;
    Window compact;
    TextBlock widget;
    Forms.NotifyIcon tray;
    bool testing;
    int page;
    string[] toggles={"auto","notify","rescan","light","accent","motion"};
    static string exe=Assembly.GetExecutingAssembly().Location;
    static string StartupLink(){
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup),"Bloom3.lnk");
    }
    static void ConfigureStartup(bool enabled){
        string path=StartupLink();
        if(!enabled){File.Delete(path);return;}
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        dynamic link=shell.CreateShortcut(path);
        try{
            link.TargetPath=exe;
            link.Arguments="--tray";
            link.WorkingDirectory=Path.GetDirectoryName(exe);
            link.Save();
        }finally{
            Marshal.FinalReleaseComObject(link);
            Marshal.FinalReleaseComObject(shell);
        }
    }
    static string[] colors={"#15141B","#1E1C26","#272431","#F6F2FF","#C8BFD7","#373342","#ECE5FC","#676271"};
    static string[] lightColors={"#F8F6FF","#ECE7F6","#EAE6F3","#231D32","#51485F","#DED4F3","#39275F","#685A7B"};
    static string Resource(int index){return "tone"+index;}
    void Theme(){
        bool light=On("light");
        for(int i=0;i<colors.Length;i++)window.Resources[Resource(i)]=ColorOf(light?lightColors[i]:colors[i]);
        Page(page);
    }
    void Tint(){
        var hero=Find<Border>("hero");
        hero.Background=ColorOf("#DACBFF");
        if(sessionItem==null || !On("accent") || !File.Exists(sessionItem.Art))return;
        try{
            var bitmap=new BitmapImage();
            bitmap.BeginInit();
            bitmap.UriSource=new Uri(sessionItem.Art);
            bitmap.DecodePixelWidth=1;
            bitmap.CacheOption=BitmapCacheOption.OnLoad;
            bitmap.EndInit();
            var pixel=new byte[4];
            new FormatConvertedBitmap(bitmap,PixelFormats.Bgra32,null,0).CopyPixels(new Int32Rect(0,0,1,1),pixel,4,0);
            hero.Background=new SolidColorBrush(Color.FromRgb((byte)(176+pixel[2]*.30),(byte)(176+pixel[1]*.30),(byte)(176+pixel[0]*.30)));
        }catch{}
    }
    void Page(int index){
        page=index;
        for(int i=0;i<6;i++){
            var selected=i==index;
            Find<StackPanel>("page"+i).Visibility=selected?Visibility.Visible:Visibility.Collapsed;
            Btn("nav"+i).Background=selected?ColorOf(On("light")?"#DACBFF":"#544478"):Brushes.Transparent;
        }
        Label("heading").Text=new[]{"Dashboard","Game library","Boost","Monitor","Benchmarks","Settings"}[index];
        Find<Border>("hero").Visibility=index==0 || game!=null && index==1?Visibility.Visible:Visibility.Collapsed;
        Find<ScrollViewer>("scroll").ScrollToTop();
        if(index==3)Update(true);
        if(On("motion") && !testing)Find<StackPanel>("page"+index).BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(.45,1,TimeSpan.FromMilliseconds(175)));
    }
    void Notify(string title,string text){
        if(tray==null || !tray.Visible || !On("notify"))return;
        tray.ShowBalloonTip(3500,title,text,Forms.ToolTipIcon.Info);
    }
    void Widget(){
        if(compact!=null){compact.Activate();return;}
        widget=new TextBlock{Text=Label("load").Text,Foreground=Brushes.White,Padding=new Thickness(16),FontSize=16,TextWrapping=TextWrapping.Wrap};
        compact=new Window{Title="Bloom • Live",Background=ColorOf("#272431"),Width=310,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,Topmost=true,Content=widget};
        compact.Closed+=delegate{compact=null;widget=null;};
        compact.Show();
    }
    void Preferences(){
        var saved=Read("preferences.txt");
        if(saved.Length==toggles.Length){
            for(int i=0;i<saved.Length;i++)Find<CheckBox>(toggles[i]).IsChecked=saved[i]=="True";
        }else if(Read("settings.txt").Length==3)Find<CheckBox>("auto").IsChecked=Read("settings.txt")[0]=="True";
        foreach(string name in toggles)Find<CheckBox>(name).Click+=delegate{
            Save("preferences.txt",toggles.Select(n=>On(n).ToString()).ToArray());
            if(name=="light")Theme();
            if(name=="accent")Tint();
            Active(game!=null);
        };
        var startup=Find<CheckBox>("startup");
        startup.IsChecked=File.Exists(StartupLink());
        startup.Click+=delegate{
            try{ConfigureStartup(On("startup"));}
            catch(Exception e){startup.IsChecked=File.Exists(StartupLink());MessageBox.Show(window,e.Message,"Bloom");}
        };
    }
    void Init(bool test){
        testing=test;
        if(test)folder=Path.GetFullPath("work/test-"+Guid.NewGuid().ToString("N"));
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Bloom.xaml"))window=(Window)XamlReader.Load(stream);
        list=Find<ListView>("apps");
        if(!Recover())Label("info").Text="Could not restore the previous session. Check the power plan and restart Bloom.";
        Preferences();
        SetupProfiles();
        SetupBench();
        Recent();
        Active(false);
        Theme();
        for(int i=0;i<6;i++){int n=i;Click("nav"+n,()=>Page(n));}
        Click("browse",()=>Page(1));
        Click("watch",()=>Page(3));
        Click("manage",()=>Page(3));
        Click("tune",()=>Page(2));
        Click("scan",Scan);
        Click("mini",Widget);
        Click("recording",()=>Process.Start("ms-settings:gaming-gamedvr"));
        Click("launch",delegate{
            var file=new OpenFileDialog{Filter="Game executable|*.exe",Title="Add a game to Bloom"};
            if(file.ShowDialog(window)!=true)return;
            Save("games.txt",Read("games.txt").Concat(new[]{file.FileName}).Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
            Scan();
        });
        Click("attach",delegate{
            var selected=Resolve(list.SelectedItem as Row);
            try{Begin(selected);Page(0);}
            finally{if(selected!=game)selected.Dispose();}
        });
        Click("stop",delegate{
            pending=null;
            if(game!=null && !game.HasExited)ignored=game.StartTime.Ticks;
            End();
        });
        Click("refresh",()=>Update(true));
        Click("graphics",()=>Process.Start("ms-settings:display-advancedgraphics"));
        Click("mode",()=>Process.Start("ms-settings:gaming-gamemode"));
        Click("close",delegate{
            using(var p=Resolve(list.SelectedItem as Row)){
                if(game!=null && game.Id==p.Id)throw new Exception("End the session before closing this game.");
                if(MessageBox.Show(window,"Ask "+p.ProcessName+" to close? Save your work first.","Bloom",MessageBoxButton.YesNo)==MessageBoxResult.Yes && !p.CloseMainWindow())throw new Exception("The app declined the close request.");
            }
        });

        SensorsInit();
        Update(false);
    }
    void Run(bool hidden){
        Init(testing);
        if(testing){
            profiles.Clear();
            profiles["*"]="Monitor only";
            window.ShowActivated=false;
        }
        tray=new Forms.NotifyIcon{Icon=System.Drawing.Icon.ExtractAssociatedIcon(exe),Text="Bloom • Game center"};
        tray.Click+=delegate{window.Show();window.WindowState=WindowState.Normal;window.Activate();tray.Visible=false;};
        Click("tray",delegate{tray.Visible=true;window.Hide();});
        bool loaded=false;
        window.Loaded+=delegate{
            if(loaded)return;
            loaded=true;
            if(hidden){tray.Visible=true;window.Hide();}
            Scan();
            SampleHardware();
        };
        var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(3)};
        int ticks=0;
        timer.Tick+=delegate{
            try{
                ticks++;
#if TEST
                if(testing && ticks==1)Page(3);
                if(testing && ticks==2)Page(0);
                if(testing && ticks==3){window.Close();return;}
#endif
                CheckExit();
                FollowForeground();
                Detect();
                if(game!=null)Label("eyebrow").Text=sessionMode.ToUpperInvariant()+"    "+elapsed.Elapsed.ToString(@"hh\:mm\:ss");
                if(ticks%100==0 && On("rescan") && game==null)Scan();
                if((window.IsVisible && window.WindowState!=WindowState.Minimized) || game!=null || widget!=null){
                    Update(false);
                    SampleHardware();
                    if(ticks%5==0 && page==3)OverlayCheck();
                }
            }catch(Exception e){Label("info").Text=e.Message;}
        };
        window.Closing+=(s,e)=>{
            if(capturing && MessageBox.Show(window,"A frame capture is running. Close Bloom and leave the raw CSV in Captures?","Bloom",MessageBoxButton.YesNo)!=MessageBoxResult.Yes){e.Cancel=true;return;}
            if(!End())e.Cancel=MessageBox.Show(window,"Restore failed. Exit and retry recovery next time?","Bloom",MessageBoxButton.YesNo)!=MessageBoxResult.Yes;
            if(!e.Cancel && compact!=null)compact.Close();
        };
        timer.Start();
        try{new Application().Run(window);}
        finally{
            timer.Stop();
            tray.Dispose();
            if(!polling)Nvidia.Shutdown();
            if(pages!=null && !polling)pages.Dispose();
        }
    }
    [STAThread] static int Main(string[] args){
        try{
#if TEST
            if(args.Contains("--smoke")){new Bloom{testing=true}.Run(true);return 0;}
            if(args.Contains("--soak")){new Bloom().Soak();return 0;}
            if(args.Contains("--test-child")){System.Threading.Thread.Sleep(30000);return 0;}
            if(args.Contains("--test")){new Bloom().Test();return 0;}
#endif
            bool created;
            using(var mutex=new System.Threading.Mutex(true,@"Local\BloomGameSessions",out created)){
                if(created)new Bloom().Run(args.Contains("--tray"));
                else MessageBox.Show("Bloom is already open. Check the notification area.");
            }
            return 0;
        }catch(Exception e){
#if TEST
            File.WriteAllText("work/error.log",e.ToString());
#else
            MessageBox.Show(e.Message,"Bloom");
#endif
            return 1;
        }
    }
}
