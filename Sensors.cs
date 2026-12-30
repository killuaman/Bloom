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
using System.Management;
using System.Net.NetworkInformation;
using System.Text;
using System.Reflection;

partial class Bloom {
    static class Nvidia {
        [StructLayout(LayoutKind.Sequential)]
        struct Memory { public ulong Total,Free,Used; }
        [StructLayout(LayoutKind.Sequential)]
        struct Util { public uint Gpu,Memory; }
        [DllImport("nvml.dll")] static extern int nvmlInit_v2();
        [DllImport("nvml.dll")] static extern int nvmlShutdown();
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetHandleByIndex_v2(uint index,out IntPtr handle);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetName(IntPtr dev,StringBuilder name,uint length);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetTemperature(IntPtr dev,int sensor,out uint value);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetUtilizationRates(IntPtr dev,out Util util);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetMemoryInfo(IntPtr dev,out Memory mem);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetCurrentClocksThrottleReasons(IntPtr dev,out ulong flags);
        static IntPtr handle;
        static bool initialized,tried;
        public static string Name="GPU sensors unavailable";
        public static void Shutdown(){if(initialized)nvmlShutdown();}
        public static void Poll(Sample s){
            try{
                if(!tried){
                    tried=true;
                    initialized=nvmlInit_v2()==0;
                    if(!initialized || nvmlDeviceGetHandleByIndex_v2(0,out handle)!=0)return;
                    var name=new StringBuilder(128);
                    if(nvmlDeviceGetName(handle,name,128)==0)Name=name.ToString();
                }
                if(handle==IntPtr.Zero)return;
                uint degrees;
                Util util;
                Memory mem;
                ulong flags;
                if(nvmlDeviceGetUtilizationRates(handle,out util)==0)s.Gpu=util.Gpu;
                if(nvmlDeviceGetMemoryInfo(handle,out mem)==0 && mem.Total>0){
                    s.Vram=100.0*mem.Used/mem.Total;
                    s.Memory=String.Format("{0:F1} / {1:F0} GB",mem.Used/1073741824.0,mem.Total/1073741824.0);
                }
                if(nvmlDeviceGetTemperature(handle,0,out degrees)==0)s.Temp=degrees;
                if(nvmlDeviceGetCurrentClocksThrottleReasons(handle,out flags)==0)s.Thermal=(flags&0x60)!=0;
            }catch(ExternalException){}catch(DllNotFoundException){}catch(EntryPointNotFoundException){}catch(BadImageFormatException){}
        }
    }
    class Sample {
        public double Gpu=-1,Vram=-1,Temp=-1;
        public bool Thermal;
        public string Memory="—";
    }
    double cpu=-1,ram=-1,totalGB,freeGB,cpuTemp=-1;
    string processor="CPU",network="Measuring network traffic…",paging="";
    long bytes=-1;
    double lastNetwork;
    bool polling,thermalWarning;
    int busyGPU,busyRAM;
    string sensorScope;
    DateTime sensorRetry;
    PerformanceCounter pages;
    Sample sensor=new Sample();
    static string FormatValue(double value,string unit){return value<0?"—":value.ToString("0")+unit;}
    void QueryCpu(){
        if(DateTime.UtcNow<sensorRetry)return;
        cpuTemp=-1;
        foreach(var scope in sensorScope==null?new[]{@"root\LibreHardwareMonitor",@"root\OpenHardwareMonitor"}:new[]{sensorScope}){
            try{
                using(var search=new ManagementObjectSearcher(scope,"SELECT Name,Value FROM Sensor WHERE SensorType='Temperature'"))
                using(var data=search.Get()){
                    foreach(ManagementObject obj in data)using(obj){
                        if(!Regex.IsMatch(Convert.ToString(obj["Name"]),"CPU Package|CPU Core|CPU CCD|Tctl|Tdie",RegexOptions.IgnoreCase))continue;
                        var v=Convert.ToDouble(obj["Value"]);
                        if(v>0 && v<150)cpuTemp=Math.Max(v,cpuTemp);
                    }
                }
                if(cpuTemp>=0){sensorScope=scope;return;}
            }catch{}
        }
        sensorScope=null;
        sensorRetry=DateTime.UtcNow.AddMinutes(5);
    }
    void ReadTraffic(){
        try{
            long now=NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.OperationalStatus==OperationalStatus.Up &&
                (n.NetworkInterfaceType==NetworkInterfaceType.Ethernet || n.NetworkInterfaceType==NetworkInterfaceType.Wireless80211))
                .Sum(n=>n.GetIPStatistics().BytesReceived);
            double time=clock.Elapsed.TotalSeconds;
            if(bytes>=0 && now>=bytes && time-lastNetwork>.1){
                double rate=(now-bytes)/(time-lastNetwork)/1048576;
                network=String.Format("Download   {0:F2} MB/s",rate)+(rate>4?"   •   Check background downloads":"");
            }
            bytes=now;
            lastNetwork=time;
        }catch{network="Network data unavailable";}
        if(pages!=null)try{paging=String.Format("   •   Page reads   {0:0}/s",pages.NextValue());}catch{pages.Dispose();pages=null;}
    }
    async void SampleHardware(){
        if(polling)return;
        polling=true;
        var next=new Sample();
        try{
            await Task.Run(delegate{
                Nvidia.Poll(next);
                ReadTraffic();
                QueryCpu();
            });
            sensor=next;
            RenderStats();
        }catch(Exception e){Label("insight").Text=e.Message;}
        finally{polling=false;}
    }
    void SensorsInit(){
        try{processor=Convert.ToString(Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0","ProcessorNameString","CPU")).Trim();}catch{}
        try{pages=new PerformanceCounter("Memory","Page Reads/sec",true);pages.NextValue();}catch{pages=null;}
    }
    void RenderStats(){
        SessionStats();
        var vals=new[]{sensor.Gpu,sensor.Vram,sensor.Temp};
        for(int i=0;i<3;i++){
            Label("metric"+i).Text=i==1?sensor.Memory:FormatValue(vals[i],i==0?"%":" °C");
            Find<ProgressBar>("meter"+i).Value=Math.Max(0,vals[i]);
        }
        var values=new[]{cpu,ram,sensor.Gpu,sensor.Vram,sensor.Temp,cpuTemp};
        for(int i=0;i<values.Length;i++){
            var line=Find<System.Windows.Shapes.Polyline>("line"+i).Points;
            if(values[i]<0){line.Clear();continue;}
            if(line.Count>=100)line.RemoveAt(0);
            line.Add(new Point(0,82-Math.Min(100,values[i])*.8));
            for(int j=0;j<line.Count;j++)line[j]=new Point(j*495.0/Math.Max(1,line.Count-1),line[j].Y);
        }
        busyGPU=sensor.Gpu>=95?busyGPU+1:0;
        busyRAM=ram>=90?busyRAM+1:0;
        var hints=new List<string>();
        if(sensor.Thermal)hints.Add("NVIDIA reports thermal slowdown. Try a lower in-game frame cap and check airflow.");
        else if(sensor.Temp>=85)hints.Add("GPU temperature is elevated. Compare a lower FPS cap in the same scene.");
        if(sensor.Vram>=94)hints.Add("VRAM is nearly full. Test one lower texture preset.");
        if(busyGPU>=3)hints.Add("Sustained GPU load. Test a lower render scale or supported upscaling.");
        if(busyRAM>=3)hints.Add("Memory is nearly full. Check page reads and unused apps in Monitor.");
        if(cpu>=90)hints.Add("High CPU load. Check other apps or lower simulation detail.");
        if(hints.Count==0)hints.Add(game==null?"Waiting for a game. Compare repeated runs in Benchmarks.":"No sustained pressure detected by available sensors. Check frame times in Benchmarks.");
        Label("insight").Text=String.Join("\n",hints);
        if(sensor.Thermal && !thermalWarning && game!=null)Notify("GPU thermal slowdown",hints.First());
        thermalWarning=game!=null && sensor.Thermal;
        Label("hardware").Text=processor+"   ·   "+Nvidia.Name+"   ·   "+totalGB.ToString("0")+" GB RAM";
        Label("details").Text=Label("hardware").Text+"\nGPU "+FormatValue(sensor.Gpu,"%")+"   ·   "+FormatValue(sensor.Temp," °C")+"   ·   VRAM "+sensor.Memory+
            "   ·   "+freeGB.ToString("F1")+" GB RAM available\nCPU temperature   "+(cpuTemp<0?"Unavailable • requires a running LibreHardwareMonitor or OpenHardwareMonitor sensor provider":FormatValue(cpuTemp," °C"));
        Label("traffic").Text=network+paging+overlay;
        if(widget!=null)widget.Text=Label("title").Text+"\n"+Label("load").Text+"\nGPU "+FormatValue(sensor.Gpu,"%")+"    "+FormatValue(sensor.Temp," °C")+(sensor.Thermal?"    • Thermal limit":"");
    }
}
