using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using Screen=System.Windows.Forms.Screen;

// All rectangles here are physical screen pixels. Only the WPF view uses DIPs.
sealed class Pet
{
    public IntPtr Handle;
    public Rect Bar, Work, Activity;
    public bool Running, Editing;
    public double Scale;
    const int ExtendedStyle=-20, Through=0x20, NoActivate=0x08000000;
    delegate bool EnumProc(IntPtr h,IntPtr param);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc callback,IntPtr param);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h,out int pid);
    [DllImport("user32.dll")] static extern int GetClassName(IntPtr h,StringBuilder name,int size);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h,int index);
    [DllImport("user32.dll",SetLastError=true)] static extern int SetWindowLong(IntPtr h,int index,int value);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);

    // A layered window with WS_EX_TRANSPARENT passes clicks to the native window,
    // including across processes. Never change styles on the companion itself.
    public static void PassThrough(IntPtr orb,bool on) {
        int old=GetWindowLong(orb,ExtendedStyle);
        int next=on ? old | Through | NoActivate : old & ~(Through | NoActivate);
        if(old!=next && SetWindowLong(orb,ExtendedStyle,next)==0)
            throw new Win32Exception(Marshal.GetLastWin32Error());
    }
    public static bool Visible(IntPtr h) {
        return IsWindowVisible(h) && !IsIconic(h);
    }
    static bool Candidate(IntPtr h) {
        const int topTool=0x88;
        if(!Visible(h) || (GetWindowLong(h,ExtendedStyle)&topTool)!=topTool)return false;
        var name=new StringBuilder(64);
        GetClassName(h,name,name.Capacity);
        if(name.ToString()!="Chrome_WidgetWin_1")return false;
        int id;
        GetWindowThreadProcessId(h,out id);
        try {
            using(var p=Process.GetProcessById(id))
                return (p.ProcessName=="ChatGPT" || p.ProcessName=="Codex") && OrbLink.DesktopPath(p.MainModule.FileName);
        } catch(ArgumentException){return false;} // Window owner has just exited.
          catch(Win32Exception e){if(e.NativeErrorCode!=5)throw;return false;}
    }
    public static Pet Read() {
        var windows=new System.Collections.Generic.List<IntPtr>();
        EnumWindows((h,p)=>{windows.Add(h);return true;},IntPtr.Zero);
        foreach(var h in windows) {
            if(!Candidate(h))continue;
            var pet=Inspect(h);
            if(pet!=null)return pet;
        }
        return null;
    }
    static Pet Inspect(IntPtr h) {
        var root=AutomationElement.FromHandle(h);
        var request=new CacheRequest();
        request.Add(AutomationElement.ClassNameProperty);
        request.Add(AutomationElement.ControlTypeProperty);
        request.Add(AutomationElement.BoundingRectangleProperty);
        request.Add(AutomationElement.HasKeyboardFocusProperty);
        AutomationElementCollection nodes;
        using(request.Activate())
            nodes=root.FindAll(TreeScope.Descendants,System.Windows.Automation.Condition.TrueCondition);
        Rect avatar=Rect.Empty, controls=Rect.Empty, buttons=Rect.Empty;
        int count=0;
        var pet=new Pet {Handle=h,Scale=GetDpiForWindow(h)/96.0,Activity=Rect.Empty};
        if(pet.Scale<=0)return null;
        foreach(AutomationElement node in nodes) {
            var info=node.Cached;
            var rect=info.BoundingRectangle;
            string cls=info.ClassName??"";
            if(cls.Contains("codex-avatar-button"))avatar=rect;
            if(cls.Contains("barMaterial-") && cls.Contains("controls-"))controls=rect;
            if(info.ControlType==ControlType.List)pet.Activity.Union(rect);
            if(info.HasKeyboardFocus && (info.ControlType==ControlType.Edit || info.ControlType==ControlType.Button))
                pet.Editing=true;
            if(info.ControlType==ControlType.Image && cls.Contains("sr-only")) {
                string status=node.Current.Name;
                if(status=="正在运行" || status=="运行中" || status=="Running" || status=="Working")pet.Running=true;
            }
        }
        if(avatar.IsEmpty || controls.IsEmpty)return null;
        foreach(AutomationElement node in nodes) {
            var info=node.Cached;
            Rect r=info.BoundingRectangle;
            if(info.ControlType==ControlType.Button && !r.IsEmpty && controls.Contains(r)) {
                buttons.Union(r);count++;
            }
        }
        // The accessibility group spans the invisible expanded composer. The three
        // small button centres, not the full group width, identify the resting pill.
        double s=pet.Scale, x=avatar.Left+avatar.Width/2;
        if(count!=3 || controls.Height/s<35 || controls.Height/s>45 ||
           buttons.Width/s<90 || buttons.Width/s>106 || buttons.Height/s>25 ||
           Math.Abs(buttons.Left+buttons.Width/2-x)>4*s || Math.Abs(controls.Top-avatar.Bottom)>10*s)
            pet.Editing=true;
        pet.Bar=new Rect(x-63*s,controls.Top,126*s,controls.Height);
        var work=Screen.FromPoint(new System.Drawing.Point((int)x,(int)controls.Top)).WorkingArea;
        pet.Work=new Rect(work.X,work.Y,work.Width,work.Height);
        return pet;
    }
    public Rect Details() {
        double w=214*Scale,h=58*Scale,gap=2*Scale;
        if(Work.Width<w || Work.Height<h)return Rect.Empty;
        double x=Math.Max(Work.Left,Math.Min(Work.Right-w,Bar.Left+(Bar.Width-w)/2));
        double y=Math.Max(Work.Top,Math.Min(Work.Bottom-h,Bar.Top));
        foreach(Rect r in new[]{new Rect(x,Bar.Bottom+gap,w,h),
                new Rect(Bar.Left-gap-w,y,w,h),new Rect(Bar.Right+gap,y,w,h)}) {
            if(Work.Contains(r) && !Activity.IntersectsWith(r))return r;
        }
        return Rect.Empty;
    }

    public enum View { Ball, Native, Meter, Details }
    public View Choose(Point cursor,bool expanded,bool pinned) {
        if(Editing || !Work.Contains(Bar) || Activity.IntersectsWith(Bar))return View.Native;
        Rect near=Bar;
        near.Inflate(15*Scale,12*Scale);
        if((pinned || expanded) && !Details().IsEmpty)return View.Details;
        return Running || near.Contains(cursor) ? View.Native : View.Meter;
    }
}
