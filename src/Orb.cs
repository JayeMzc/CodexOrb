using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Threading;
using System.Diagnostics;
using Microsoft.Win32;
using Screen=System.Windows.Forms.Screen;
using Shape=System.Windows.Shapes.Path;
using Path=System.IO.Path;

sealed class Orb
{
    static readonly string Dir=AppDomain.CurrentDomain.BaseDirectory;
    static readonly string Settings=Path.Combine(Dir,"position.txt");
    static readonly string Sessions=Path.Combine(Environment.GetEnvironmentVariable("CODEX_HOME") ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex"),"sessions");
    readonly Window win;
    readonly Popup fly;
    readonly Grid ball,hit;
    bool pinned, down, busy;
    Point origin;
    Usage data;
    string error;
    int mode;
    bool firstValid, secondValid;
    double dpi;
    readonly DispatcherTimer hover=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(330)};
    readonly DispatcherTimer hide=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(320)};
    readonly DispatcherTimer update=new DispatcherTimer {Interval=TimeSpan.FromSeconds(8)};
    T Get<T>(string name) where T:class {return (T)win.FindName(name);}
    Brush ColorOf(string key) {return (Brush)win.Resources[key];}

    static void Log(Exception e) {
        string path=Path.Combine(Dir,"orb.log");
        if (File.Exists(path) && new FileInfo(path).Length>32768) File.WriteAllText(path,"");
        File.AppendAllText(path,DateTime.Now.ToString("s")+" "+e.GetType().Name+" "+e.Message+Environment.NewLine);
    }

    Orb() {
        using(var x=Assembly.GetExecutingAssembly().GetManifestResourceStream("Orb.xaml"))
            win=(Window)XamlReader.Load(x);
        fly=Get<Popup>("Flyout"); ball=Get<Grid>("Ball"); hit=Get<Grid>("HitArea");
        fly.PlacementTarget=ball;
        win.SourceInitialized+=delegate{
            dpi=PresentationSource.FromVisual(win).CompositionTarget.TransformToDevice.M11;
            Restore();
        };
        hover.Tick+=delegate{hover.Stop();if(ball.IsMouseOver && !down) Open();};
        hide.Tick+=delegate{hide.Stop();if(!pinned && !ball.IsMouseOver && !hit.IsMouseOver)fly.IsOpen=false;};
        ball.MouseEnter+=delegate{hide.Stop();hover.Start();};
        ball.MouseLeave+=delegate{hover.Stop();hide.Start();};
        hit.MouseEnter+=delegate{hide.Stop();};
        hit.MouseLeave+=delegate{hide.Start();};
        ball.MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){
            origin=e.GetPosition(ball);down=true;ball.CaptureMouse();hover.Stop();
        };
        ball.MouseMove+=delegate(object sender,MouseEventArgs e){
            if(!down || e.LeftButton!=MouseButtonState.Pressed || (e.GetPosition(ball)-origin).Length<4)return;
            down=false;ball.ReleaseMouseCapture();fly.IsOpen=false;
            if(Mouse.LeftButton==MouseButtonState.Pressed)win.DragMove();
            Clamp();Save();if(pinned)Open();
        };
        ball.MouseLeftButtonUp+=delegate{
            if(!down)return;
            down=false;ball.ReleaseMouseCapture();pinned=!pinned;
            if(pinned) Open();else fly.IsOpen=false;
        };
        ball.LostMouseCapture+=delegate{down=false;};
        Get<Border>("Refresh").MouseLeftButtonUp+=delegate{Refresh();};
        win.KeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.Escape){pinned=false;fly.IsOpen=false;}};
        var menu=new ContextMenu();
        MenuItem refresh=new MenuItem {Header="刷新额度"};
        MenuItem theme=new MenuItem {Header="切换深浅外观"};
        MenuItem reset=new MenuItem {Header="恢复默认位置"};
        MenuItem quit=new MenuItem {Header="本次退出悬浮球"};
        refresh.Click+=delegate{Refresh();};
        theme.Click+=delegate{mode=Dark()?1:2;Theme();Render();Save();};
        reset.Click+=delegate{pinned=false;fly.IsOpen=false;DefaultPosition();Save();};
        quit.Click+=delegate{win.Close();};
        menu.Items.Add(refresh);menu.Items.Add(theme);menu.Items.Add(reset);menu.Items.Add(new Separator());menu.Items.Add(quit);
        ball.ContextMenu=menu;
        menu.Opened+=delegate{hover.Stop();pinned=false;fly.IsOpen=false;};
        update.Tick+=delegate{Refresh();};
        win.Closed+=delegate{fly.IsOpen=false;update.Stop();hover.Stop();hide.Stop();Application.Current.Shutdown();};
    }
    bool Dark() {
        return mode==2 || (mode==0 && Convert.ToInt32(Registry.GetValue(
            @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1))==0);
    }
    void Theme() {
        string[] keys={"Surface","Line","Ink","Soft","Track","Blue","Sea"};
        string[] colors=Dark()?new[]{"#242527","#404145","#F5F6F7","#B0B4BB","#414349","#76ADFF","#4AD1B6"}:
            new[]{"#FEFEFF","#DFE2E8","#17191F","#636B78","#E9EDF3","#2769E8","#11967F"};
        for(int i=0;i<keys.Length;i++)win.Resources[keys[i]]=new SolidColorBrush((Color)ColorConverter.ConvertFromString(colors[i]));
    }
    void DefaultPosition(){
        var area=Screen.PrimaryScreen.WorkingArea;
        win.Left=area.Right/dpi-104;win.Top=(area.Top+area.Height*.59)/dpi-43;
    }
    void Clamp() {
        var area=Screen.FromPoint(new System.Drawing.Point((int)((win.Left+43)*dpi),(int)((win.Top+43)*dpi))).WorkingArea;
        win.Left=Math.Max(area.Left/dpi,Math.Min(win.Left,area.Right/dpi-86));
        win.Top=Math.Max(area.Top/dpi,Math.Min(win.Top,area.Bottom/dpi-86));
    }
    void Restore() {
        DefaultPosition();
        if(File.Exists(Settings)) {
            string[] a=File.ReadAllText(Settings).Split(',');
            int x,y,m;
            if(a.Length==3 && Int32.TryParse(a[0],out x) && Int32.TryParse(a[1],out y) && Int32.TryParse(a[2],out m)){
                win.Left=x/dpi;win.Top=y/dpi;mode=m;
            }
        }
        Clamp();Theme();Render();
    }
    void Save() {
        try{File.WriteAllText(Settings,(int)(win.Left*dpi)+","+(int)(win.Top*dpi)+","+mode);}
        catch(IOException e){Log(e);}
        catch(UnauthorizedAccessException e){Log(e);}
    }
    void Open() {
        fly.IsOpen=true;
        hit.UpdateLayout();
        fly.VerticalOffset=(66-hit.ActualHeight)/2;
        Get<TextBlock>("Pin").Text=pinned?"已固定":"单击固定";
    }
    static Geometry Arc(int pct,double r) {
        if(pct<=0)return null;
        Point center=new Point(33,33);
        if(pct>=100)return new EllipseGeometry(center,r,r);
        double theta=2*Math.PI*pct/100;
        var end=new Point(33+r*Math.Sin(theta),33-r*Math.Cos(theta));
        var geo=new StreamGeometry();
        using(var ctx=geo.Open()){
            ctx.BeginFigure(new Point(33,33-r),false,false);
            ctx.ArcTo(end,new Size(r,r),0,pct>50,SweepDirection.Clockwise,true,false);
        }
        return geo;
    }
    void Row(Limit entry,int index) {
        Brush tone=ColorOf(index==0?"Blue":"Sea");
        Shape arc=Get<Shape>(index==0?"Outer":"Inner");
        int value=entry!=null && entry.Current?entry.Left:0;
        if(entry!=null && entry.Current && value<=10)tone=Dark()?Brushes.LightSalmon:Brushes.IndianRed;
        arc.Stroke=tone;arc.Data=Arc(value,index==0?25.25:20);
        if(entry==null && index==1)return;
        var rows=Get<StackPanel>("Rows");
        if(entry==null){
            rows.Children.Add(new TextBlock {Text=error??"等待 Codex 产生额度记录",Margin=new Thickness(0,18,0,4),Foreground=ColorOf("Soft")});
            return;
        }
        var header=new Grid {Margin=new Thickness(0,14,0,7)};
        header.Children.Add(new TextBlock{Text=entry.Title,FontWeight=FontWeights.Medium});
        header.Children.Add(new TextBlock{Text=entry.Value,HorizontalAlignment=HorizontalAlignment.Right,FontWeight=FontWeights.SemiBold,FontSize=15});
        rows.Children.Add(header);
        var track=new Border{Background=ColorOf("Track"),Height=6,CornerRadius=new CornerRadius(3)};
        track.Child=new Border{Background=tone,CornerRadius=new CornerRadius(3),HorizontalAlignment=HorizontalAlignment.Left,Width=260.0*value/100};
        rows.Children.Add(track);
        rows.Children.Add(new TextBlock{Text=entry.Next,FontSize=12,Foreground=ColorOf("Soft"),Margin=new Thickness(0,5,0,0)});
    }
    void Render() {
        firstValid=data!=null && data.First.Current;
        secondValid=data!=null && data.Second!=null && data.Second.Current;
        Get<StackPanel>("Rows").Children.Clear();
        Row(data==null?null:data.First,0);Row(data==null?null:data.Second,1);
        Get<TextBlock>("Number").Text=data==null?"—":data.First.Value;
        Get<TextBlock>("Pin").Text=pinned?"已固定":"单击固定";
        Get<TextBlock>("Time").Text=error!=null?"读取失败 · 保留上次记录":data==null?"本地快照":
            "本地快照  "+data.Stamp.ToString(data.Stamp.Date==DateTime.Today?"HH:mm:ss":"M 月 d 日 HH:mm");
        if(fly.IsOpen){hit.UpdateLayout();fly.VerticalOffset=(66-hit.ActualHeight)/2;}
    }
    async void Refresh() {
        if(busy)return;
        busy=true;
        var prior=data;string before=error;
        try { data=await Task.Run(()=>Usage.Read(Sessions));error=null; }
        catch(Exception e) {
            if(!(e is IOException || e is UnauthorizedAccessException))throw;
            if(error==null)Log(e);
            error="暂时无法读取本地额度";
        } finally {busy=false;}
        if(prior!=data || before!=error || firstValid!=(data!=null && data.First.Current) ||
            secondValid!=(data!=null && data.Second!=null && data.Second.Current))Render();
    }
    [STAThread]
    public static int Main(string[] args) {
        try{
            if(args.Length>0 && args[0]=="--check") {
                var u=Usage.Read(Sessions);
                if(u==null)return 2;
                Console.WriteLine("{0:s} primary={1}min {2} secondary={3}",u.Stamp,u.First.Minutes,u.First.Value,u.Second==null?"-":u.Second.Value);
                return 0;
            }
            bool first;
            using(var instance=new Mutex(true,@"Local\CodexOrb.Display",out first)){
                if(!first)return 0;
                // Small, infrequently repainted surfaces don't need a dedicated GPU context.
                RenderOptions.ProcessRenderMode=System.Windows.Interop.RenderMode.SoftwareOnly;
                var app=new Application();
                var orb=new Orb();
                var exit=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\CodexOrb.Close");
                var close=ThreadPool.RegisterWaitForSingleObject(exit,(s,t)=>app.Dispatcher.BeginInvoke(new Action(orb.win.Close)),null,Timeout.Infinite,true);
                orb.win.Loaded+=delegate {orb.Refresh();orb.update.Start();};
                app.Run(orb.win);
                close.Unregister(null); exit.Dispose();
            }
            return 0;
        } catch(Exception e){Log(e);return 1;}
    }
}
