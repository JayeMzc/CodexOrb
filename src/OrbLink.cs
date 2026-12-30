using System;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.ComponentModel;

static class OrbLink
{
    static readonly string Root=AppDomain.CurrentDomain.BaseDirectory;
    static readonly string Display=Path.Combine(Root,"CodexOrb.exe");
    static readonly int Session=Process.GetCurrentProcess().SessionId;
    const string EventName=@"Local\CodexOrb.Close";

    public static bool DesktopPath(string path) {
        string parent=Path.GetDirectoryName(path);
        string name=Path.GetFileName(path);
        string prefix=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),@"WindowsApps\OpenAI.Codex_");
        return (String.Equals(name,"ChatGPT.exe",StringComparison.OrdinalIgnoreCase) ||
                String.Equals(name,"Codex.exe",StringComparison.OrdinalIgnoreCase))
            && parent.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)
            && parent.EndsWith(@"__2p2nqsd0c76g0\app",StringComparison.OrdinalIgnoreCase);
    }
    static Process Find(string name,Predicate<string> accept) {
        Process found=null;
        foreach(Process p in Process.GetProcessesByName(name)) {
            try {
                if(found==null && p.SessionId==Session && accept(p.MainModule.FileName))found=p;
            } catch(InvalidOperationException) { if(!p.HasExited) throw; }
              catch(Win32Exception e) { if(e.NativeErrorCode!=5 && !p.HasExited)throw; }
            finally { if(found!=p)p.Dispose(); }
        }
        return found;
    }
    static Process Desktop() {
        return Find("ChatGPT",DesktopPath) ?? Find("Codex",DesktopPath);
    }
    static Process Orb() {
        return Find("CodexOrb",p=>String.Equals(p,Display,StringComparison.OrdinalIgnoreCase));
    }
    static void Start() {
        using(var existing=Orb()) if(existing!=null)return;
        using(var p=Process.Start(new ProcessStartInfo(Display){WorkingDirectory=Root,UseShellExecute=false})) {
            if(p.WaitForExit(1200) && p.ExitCode!=0)throw new InvalidOperationException("Display failed to start");
        }
    }
    static void Stop() {
        using(var display=Orb()) {
            if(display==null || display.HasExited)return;
            EventWaitHandle signal;
            if(!EventWaitHandle.TryOpenExisting(EventName,out signal)) {
                if(display.WaitForExit(1000))return;
                throw new InvalidOperationException("No display signal");
            }
            using(signal)signal.Set();
            if(!display.WaitForExit(5000))throw new TimeoutException("Display did not close");
        }
    }
    public static int Main() {
        bool first;
        using(var guard=new Mutex(true,@"Local\CodexOrb.Monitor",out first)) {
            if(!first)return 0;
            bool active=false;
            int failures=0;
            while(File.Exists(Display)) {
                try {
                    using(var desktop=Desktop()) {
                        if(desktop!=null) {
                            if(!active)Start();
                            active=true;
                            failures=0;
                            // A manual dismissal is respected until the desktop session ends.
                            desktop.WaitForExit();
                            continue;
                        }
                    }
                    if(active) {
                        Thread.Sleep(2000);
                        using(var restarted=Desktop()) if(restarted!=null)continue;
                        Stop();
                        active=false;
                    }
                    failures=0;
                    Thread.Sleep(4000);
                } catch(Exception e) {
                    File.AppendAllText(Path.Combine(Root,"link.log"),DateTime.Now.ToString("s")+" "+e.Message+Environment.NewLine);
                    if(++failures>=3)return 1;
                    Thread.Sleep(4000);
                }
            }
            return 0;
        }
    }
}
