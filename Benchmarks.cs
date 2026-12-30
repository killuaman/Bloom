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
using System.Globalization;
using System.Web.Script.Serialization;
using Microsoft.VisualBasic.FileIO;

partial class Bloom {
    public class Result {
        public string App,Profile,Date;
        public int Spikes,Frames;
        public double Average,One,Point,Mean;
        public override string ToString(){return App+"  ·  "+Profile+"  ·  "+Date;}
        public string Summary(){
            return String.Format("{0:F1} FPS   ·   1% low {1:F1}   ·   0.1% low {2}   ·   {3:F2} ms   ·   {4} spikes   ·   {5:N0} frames",Average,One,Frames<1000?"—":Point.ToString("F1"),Mean,Spikes,Frames);
        }
    }
    static double Low(List<double> sorted,double ratio){
        return 1000/sorted.Take((int)Math.Ceiling(sorted.Count*ratio)).Average();
    }
    static Result Analyze(string path,string mode){
        var chains=new Dictionary<string,List<double>>();
        var names=new Dictionary<string,string>();
        using(var csv=new TextFieldParser(path)){
            csv.SetDelimiters(",");
            var header=csv.ReadFields();
            if(header==null)throw new Exception("The capture contains no frames.");
            int interval=Array.FindIndex(header,h=>Regex.IsMatch(h,@"^(MsBetweenPresents|FrameTime|FrameTime \(ms\))$",RegexOptions.IgnoreCase));
            int app=Array.FindIndex(header,h=>h.Equals("Application",StringComparison.OrdinalIgnoreCase));
            int chain=Array.FindIndex(header,h=>h.Equals("SwapChainAddress",StringComparison.OrdinalIgnoreCase));
            int pid=Array.FindIndex(header,h=>h.Equals("ProcessID",StringComparison.OrdinalIgnoreCase));
            if(interval<0)throw new Exception("Use a PresentMon CSV with MsBetweenPresents or FrameTime in milliseconds.");
            int rows=0;
            while(!csv.EndOfData){
                if(++rows>2000000)throw new Exception("Choose a capture under two million rows.");
                var fields=csv.ReadFields();
                if(fields==null || fields.Length<header.Length)continue;
                double value;
                if(!Double.TryParse(fields[interval],NumberStyles.Float,CultureInfo.InvariantCulture,out value) || !(value>0) || Double.IsInfinity(value))continue;
                string name=app<0?Path.GetFileNameWithoutExtension(path):fields[app];
                string id=name+"|"+(pid<0?"":fields[pid])+"|"+(chain<0?"":fields[chain]);
                if(!chains.ContainsKey(id)){chains[id]=new List<double>();names[id]=name;}
                chains[id].Add(value);
            }
        }
        var top=chains.OrderByDescending(x=>x.Value.Count).FirstOrDefault();
        var data=top.Value;
        if(data==null || data.Count<100)throw new Exception("Fewer than 100 usable frames. Check game focus and capture permissions.");
        data.Sort((a,b)=>b.CompareTo(a));
        double mean=data.Average();
        return new Result{App=names[top.Key],Profile=mode,Date=DateTime.Now.ToString("MMM d HH:mm:ss"),Average=1000/mean,
            Mean=mean,One=Low(data,.01),Point=Low(data,.001),Spikes=data.Count(x=>x>50),Frames=data.Count};
    }
    List<Result> runs=new List<Result>();
    JavaScriptSerializer json=new JavaScriptSerializer();
    bool capturing;
    void ShowRuns(){
        Choice("firstRun").ItemsSource=runs.ToArray();
        Choice("lastRun").ItemsSource=runs.ToArray();
        Choice("firstRun").Visibility=runs.Count==0?Visibility.Collapsed:Visibility.Visible;
        Choice("lastRun").Visibility=Choice("firstRun").Visibility;
        if(runs.Count==0)return;
        var latest=runs[0];
        Choice("lastRun").SelectedIndex=0;
        Choice("firstRun").SelectedItem=runs.Skip(1).FirstOrDefault(r=>r.App==latest.App)??latest;
        Label("lastBench").Text=latest.App+"   ·   "+latest.Summary();
        if(latest.One>=30)Label("lastBench").Text+="\nFor steadier pacing, test an in-game limit near "+(Math.Floor(latest.One/5)*5)+" FPS and repeat the same scene.";
        Compare();
    }
    void Compare(){
        var a=Choice("firstRun").SelectedItem as Result;
        var b=Choice("lastRun").SelectedItem as Result;
        if(a==null || b==null)return;
        Label("results").Text="A    "+a.Summary()+"\nB    "+b.Summary();
        if(a==b || !String.Equals(a.App,b.App,StringComparison.OrdinalIgnoreCase)){
            Label("comparison").Text="Choose two different runs of the same application.";
            return;
        }
        double delta=(b.Average/a.Average-1)*100,low=(b.One/a.One-1)*100;
        Label("comparison").Text=String.Format("B versus A     {0:+0.0;-0.0;0}% average FPS     {1:+0.0;-0.0;0}% 1% low",delta,low)
            +(low< -3?"\nFrame consistency fell in B. Repeat on the same route before keeping these settings.":"");
        if(a.Profile==b.Profile || a.Profile=="Imported" || b.Profile=="Imported")return;
        var baseline=runs.Where(r=>r.App==a.App && r.Profile==a.Profile).Take(3).ToArray();
        var variant=runs.Where(r=>r.App==a.App && r.Profile==b.Profile).Take(3).ToArray();
        if(baseline.Length!=3 || variant.Length!=3)return;
        double change=(variant.Average(r=>r.One)/baseline.Average(r=>r.One)-1)*100;
        Label("comparison").Text+=String.Format("\nLast 3 runs per profile   ·   {0:+0.0;-0.0;0}% change in mean 1% low.",change);
        if(change< -3)Label("comparison").Text+=" If conditions matched, switch back to "+a.Profile+".";
    }
    async Task AddRun(string file,string profile){
        var result=await Task.Run(()=>Analyze(file,profile));
        runs.Insert(0,result);
        runs=runs.Take(100).ToList();
        Save("runs.jsonl",runs.Select(r=>json.Serialize(r)).ToArray());
        ShowRuns();
        Label("captureState").Text=result.App+"   ·   "+result.Summary();
    }
    string CaptureExe(){
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),@"NVIDIA Corporation\FrameViewSDK\bin\PresentMon_x64.exe");
    }
    async void StartCapture(bool manual){
        if(capturing)return;
        var state=Label("captureState");
        if(game==null || game.HasExited){state.Text="Open a game first or import an existing PresentMon CSV.";return;}
        string exe=CaptureExe();
        if(!File.Exists(exe)){state.Text="NVIDIA FrameView PresentMon unavailable. Import an existing PresentMon CSV.";return;}
        capturing=true;
        Btn("capture").IsEnabled=false;
        try{
            string mode=sessionMode;
            string dir=Store("Captures");
            Directory.CreateDirectory(dir);
            string key="Bloom"+Guid.NewGuid().ToString("N");
            string file=Path.Combine(dir,key+".csv");
            string args="--process_id "+game.Id+" --session_name "+key+" --delay 10 --timed 60 --terminate_after_timed --terminate_on_proc_exit --no_console_stats --no_track_input --v1_metrics --output_file \""+file+"\"";
            var start=new ProcessStartInfo(exe,args){UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(exe),WindowStyle=ProcessWindowStyle.Hidden};
            if(manual && On("elevate"))start.Verb="runas";
            using(var capture=Process.Start(start)){
                state.Text="Return to the game. Capture begins in 10 seconds and runs for 60 seconds.";
                var timer=Stopwatch.StartNew();
                while(!capture.HasExited && timer.Elapsed.TotalSeconds<95){
                    await Task.Delay(1000);
                    int seconds=(int)timer.Elapsed.TotalSeconds;
                    state.Text=seconds<10?"Return to the game • starts in "+(10-seconds)+" s":seconds<70?"Capturing • "+(70-seconds)+" s left":"Processing frames…";
                }
                if(!capture.HasExited)throw new Exception("Capture is taking longer than expected. Check Show files.");
                if(!File.Exists(file)||new FileInfo(file).Length==0)
                    throw new Exception("PresentMon returned no frames. Try Capture with the permission option enabled or import a CSV.");
            }
            await AddRun(file,mode);
            Notify("Benchmark complete",state.Text);
        }catch(Exception e){
            state.Text=e.Message;
            Label("lastBench").Text=e.Message;
        }finally{capturing=false;Btn("capture").IsEnabled=true;}
    }
    void SetupBench(){
        foreach(string text in Read("runs.jsonl").Take(100)){
            try{var r=json.Deserialize<Result>(text);if(r!=null && r.Average>0 && r.One>0)runs.Add(r);}catch{}
        }
        foreach(string key in new[]{"firstRun","lastRun"})Choice(key).SelectionChanged+=delegate{Compare();};
        ShowRuns();
        Label("captureState").Text=File.Exists(CaptureExe())?"NVIDIA PresentMon detected. The busiest swap chain is analyzed.":"CSV import available. NVIDIA PresentMon was not found.";
        Click("capture",()=>StartCapture(true));
        Click("openData",delegate{Directory.CreateDirectory(Store("Captures"));Process.Start(Store("Captures"));});
        Btn("import").Click+=async delegate{
            var picker=new OpenFileDialog{Filter="PresentMon CSV|*.csv"};
            if(picker.ShowDialog(window)!=true)return;
            try{await AddRun(picker.FileName,"Imported");}catch(Exception e){Label("captureState").Text=e.Message;}
        };
    }
}
