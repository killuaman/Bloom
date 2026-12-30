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
#if TEST
partial class Bloom {
    void Soak(){
        Init(true);
        profiles.Clear();
        profiles["*"]="Monitor only";
        library=Discover();
        Draw();
        Update(true);
        using(var self=Process.GetCurrentProcess()){
            var start=self.TotalProcessorTime;
            var duration=Stopwatch.StartNew();
            for(int i=0;i<=80;i++){
                CheckExit();
                Detect();
                Update(false);
                Nvidia.Poll(sensor);
                QueryCpu();
                ReadTraffic();
                RenderStats();
                self.Refresh();
                var line=String.Format("{0:F1}s | {1} | {2} | {3} | {4:F2}% CPU | {5:F1} MB | {6} C | thermal {7} | {8}",
                    duration.Elapsed.TotalSeconds,Label("title").Text,Label("info").Text,Label("load").Text,
                    100*(self.TotalProcessorTime-start).TotalSeconds/Math.Max(1,duration.Elapsed.TotalSeconds)/Environment.ProcessorCount,
                    self.WorkingSet64/1048576.0,sensor.Temp,sensor.Thermal,Label("traffic").Text.Replace("\n"," "));
                File.AppendAllText("work/soak.txt",line+Environment.NewLine);
                if(i<80)System.Threading.Thread.Sleep(3000);
            }
            End();
        }
    }

    void Test(){
        Init(true);
        library=Discover();
        Draw();
        Update(false);
        Nvidia.Poll(sensor);
        ReadTraffic();
        QueryCpu();
        RenderStats();
        var log=new List<string>{Label("details").Text,Label("insight").Text,Label("traffic").Text};
        profiles["*"]="Custom";
        custom=new[]{false,true,false};
        for(int index=0;index<7;index++){
            if(index==6){Find<CheckBox>("light").IsChecked=true;Theme();}
            Page(index%6);
            window.Width=1130;
            window.Height=775;
            var content=(FrameworkElement)window.Content;
            content.Measure(new Size(1130,785));
            content.Arrange(new Rect(0,0,1130,785));
            content.UpdateLayout();
            var shot=new System.Windows.Media.Imaging.RenderTargetBitmap(1130,785,96,96,PixelFormats.Pbgra32);
            shot.Render(content);
            var png=new System.Windows.Media.Imaging.PngBitmapEncoder();
            png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(shot));
            using(var stream=File.Create("work/view"+index+".png"))png.Save(stream);

        }
            File.WriteAllLines("work/library.txt",library.Select(e=>e.Title+" "+e.Roots.Count+" "+File.Exists(e.Art)));
            foreach(var entry in library)
                foreach(var root in entry.Roots)
                    if(!entry.Matches(Path.Combine(root,"Win64","game.exe")) || entry.Matches(root+"2/game.exe") || entry.Matches(Path.Combine(root,"CrashReporter.exe")))throw new Exception("matching");

            Find<CheckBox>("power").IsChecked=false;
            Find<CheckBox>("priority").IsChecked=true;
            if(!Eligible(@"C:\Apps\chrome.exe") || Eligible(@"C:\Windows\System32\chrome.exe") || Eligible("svchost.exe"))throw new Exception("approval rules");
            using(var child=Process.Start(new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location,"--test-child"){UseShellExecute=false,CreateNoWindow=true})){
                try{
                    var before=child.PriorityClass;
                    Begin(Resolve(new Row{Id=child.Id,Started=child.StartTime.Ticks}));
                    child.Refresh();
                    if(child.PriorityClass!=ProcessPriorityClass.AboveNormal)throw new Exception("priority");
                    if(!Recover())throw new Exception("recovery");
                    child.Refresh();
                    if(child.PriorityClass!=before)throw new Exception("recovery priority");
                    if(ImagePath(child).Length==0)throw new Exception("process path");
                    if(!End())throw new Exception("restore");
                    child.Refresh();
                    if(child.PriorityClass!=before)throw new Exception("priority restore");
                    library=new List<Entry>{new Entry{Title="Test game",Target=ImagePath(child)}};
                    Detect(child.Id);
                    if(game==null || game.Id!=child.Id)throw new Exception("auto detection");
                    Btn("stop").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Detect(child.Id);
                    if(game!=null)throw new Exception("reattached");
                    ignored=0;
                    Detect(child.Id);
                    child.Refresh();
                    if(child.PriorityClass!=ProcessPriorityClass.AboveNormal)throw new Exception("second session");
                    child.Kill();
                    child.WaitForExit();
                    CheckExit();
                    if(game!=null)throw new Exception("exit cleanup");
                    Update(false);
                }finally{if(!child.HasExited)child.Kill();}
            }

        File.WriteAllLines(Store("test.csv"),new[]{"Application,MsBetweenPresents,SwapChainAddress"}.Concat(Enumerable.Repeat("game.exe,10,A",990)).Concat(Enumerable.Repeat("game.exe,50,A",10)).Concat(Enumerable.Repeat("game.exe,80,B",50)));
        var result=Analyze(Store("test.csv"),"Test");
        if(result.One!=20 || result.Frames!=1000 || Math.Abs(result.Average-1000/10.4)>.001)throw new Exception("benchmark");
        using(var one=Process.Start(new ProcessStartInfo(exe,"--test-child"){UseShellExecute=false,CreateNoWindow=true}))
        using(var two=Process.Start(new ProcessStartInfo(exe,"--test-child"){UseShellExecute=false,CreateNoWindow=true})){
            try{
                if(!LowerProcess(two,new List<string>()) || CurrentPriority(two)!=ProcessPriorityClass.BelowNormal)throw new Exception("background priority");
                var restarted=new Bloom{folder=folder};
                if(!restarted.Recover() || CurrentPriority(two)!=ProcessPriorityClass.Normal)throw new Exception("background recovery");
                var item=new Entry{Target=ImagePath(two),Title="Second game"};
                library=new List<Entry>{item};
                Begin(Process.GetProcessById(one.Id),new Entry{Title="First game",Target="test"});
                ConsiderSwitch(two.Id);
                if(game.Id!=one.Id)throw new Exception("transient foreground");
                ConsiderSwitch(two.Id);
                if(game.Id!=two.Id || CurrentPriority(one)!=ProcessPriorityClass.Normal || CurrentPriority(two)!=ProcessPriorityClass.AboveNormal)throw new Exception("handoff");
                End();
                if(CurrentPriority(two)!=ProcessPriorityClass.Normal)throw new Exception("end after handoff");
                Save("restore.txt",two.Id.ToString(),(two.StartTime.Ticks-1).ToString(),"True",Guid.Empty.ToString());
                two.PriorityClass=ProcessPriorityClass.AboveNormal;
                if(!Recover() || CurrentPriority(two)!=ProcessPriorityClass.AboveNormal)throw new Exception("PID reuse");
                two.PriorityClass=ProcessPriorityClass.Normal;
                Save("restore.txt",two.Id.ToString(),two.StartTime.Ticks.ToString(),"True",Guid.Empty.ToString());
                two.PriorityClass=ProcessPriorityClass.AboveNormal;
                if(!restarted.Recover() || CurrentPriority(two)!=ProcessPriorityClass.Normal)throw new Exception("relaunch");
            }finally{
                if(!one.HasExited)one.Kill();
                if(!two.HasExited)two.Kill();
            }
        }
        log.Add("Checks passed. Synthetic benchmark: "+result.Summary());
        File.WriteAllLines("work/result.txt",log);
    }
}
#endif

