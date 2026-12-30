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
    long nextStart;
    int hits;
    void FollowForeground(){
        if(game==null || !On("auto") || capturing)return;
        int id;
        GetWindowThreadProcessId(GetForegroundWindow(),out id);
        if(id==0 || id==game.Id){hits=0;return;}
        ConsiderSwitch(id);
    }
    void ConsiderSwitch(int id){
        Process candidate=null;
        try{
            candidate=Process.GetProcessById(id);
            if(candidate.SessionId!=game.SessionId)return;
            long started=candidate.StartTime.Ticks;
            if(ignored==started)return;
            string path=ImagePath(candidate);
            var next=library.FirstOrDefault(x=>x.Matches(path));
            if(next==null || next==sessionItem && candidate.StartTime<game.StartTime){hits=0;return;}
            if(nextStart!=started){nextStart=started;hits=1;return;}
            if(++hits<2)return;
            hits=0;
            if(End())Begin(candidate,next);
        }catch(ArgumentException){}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
        finally{if(candidate!=null && candidate!=game)candidate.Dispose();}
    }
    int samples,limited;
    double maxTemp=-1;
    void SessionStats(){
        if(game==null || sensor.Temp<0)return;
        samples++;
        maxTemp=Math.Max(maxTemp,sensor.Temp);
        if(sensor.Thermal)limited++;
    }
    string SessionDetail(){
        if(samples==0)return "";
        return String.Format("   ·   Peak {0:0} °C   ·   Thermal slowdown in {1:P0} of samples",maxTemp,(double)limited/samples);
    }
}
