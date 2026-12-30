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

sealed partial class Orb
{
    static readonly string Dir=AppDomain.CurrentDomain.BaseDirectory;
    static readonly string Settings=Path.Combine(Dir,"position.txt");
    static readonly string Sessions=Path.Combine(Environment.GetEnvironmentVariable("CODEX_HOME") ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex"),"sessions");
    readonly Window win;
    readonly Popup fly;
    readonly Grid ball,hit;
    readonly Border island;
    readonly ContextMenu menu=new ContextMenu();
    readonly MenuItem follow=new MenuItem {Header="跟随桌面伙伴",IsCheckable=true,IsChecked=true};
    readonly DispatcherTimer watch=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(40)};
    readonly Stopwatch clock=Stopwatch.StartNew();
    Pet pet;
    Pet.View view=Pet.View.Ball;
    Rect lastBounds=Rect.Empty;
    bool scanning, scanFailed, dragging;
    long nextScan, lastSeen, entered=-1, departed=-1;
    Point savedPosition;
    IntPtr handle;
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
        island=Get<Border>("Island");
        fly.PlacementTarget=ball;
        win.SourceInitialized+=delegate{
            dpi=PresentationSource.FromVisual(win).CompositionTarget.TransformToDevice.M11;
            handle=new System.Windows.Interop.WindowInteropHelper(win).Handle;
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
        win.KeyDown+=delegate(object sender,KeyEventArgs e){
            if(e.Key!=Key.Escape)return;
            pinned=false;fly.IsOpen=false;
            if(view==Pet.View.Details)ShowPet(Pet.View.Native);
        };
        MenuItem refresh=new MenuItem {Header="刷新额度"};
        MenuItem theme=new MenuItem {Header="切换深浅外观"};
        MenuItem reset=new MenuItem {Header="恢复默认位置"};
        MenuItem quit=new MenuItem {Header="本次退出悬浮球"};
        refresh.Click+=delegate{Refresh();};
        theme.Click+=delegate{mode=Dark()?1:2;Theme();Render();Save();};
        reset.Click+=delegate{pinned=false;fly.IsOpen=false;DefaultPosition();Save();};
        quit.Click+=delegate{win.Close();};
        follow.Click+=delegate{
            pinned=false;pet=null;nextScan=0;ShowBall();Save();
            if(follow.IsChecked)watch.Start();else watch.Stop();
        };
        menu.Items.Add(refresh);menu.Items.Add(follow);menu.Items.Add(theme);menu.Items.Add(reset);menu.Items.Add(new Separator());menu.Items.Add(quit);
        ball.ContextMenu=island.ContextMenu=menu;
        menu.Opened+=delegate{
            hover.Stop();pinned=false;fly.IsOpen=false;
            theme.IsEnabled=reset.IsEnabled=view==Pet.View.Ball;
        };
        island.MouseLeftButtonUp+=delegate{
            if(view!=Pet.View.Details)return;
            pinned=!pinned;
            island.BorderBrush=pinned?Brushes.LightSkyBlue:edge;
            if(!pinned){entered=-1;departed=-1;ShowPet(Pet.View.Native);}
        };
        watch.Tick+=delegate{Track();};
        update.Tick+=delegate{Refresh();};
        win.Closed+=delegate{fly.IsOpen=false;watch.Stop();update.Stop();hover.Stop();hide.Stop();Application.Current.Shutdown();};
    }
    readonly Brush edge=new SolidColorBrush(Color.FromArgb(53,255,255,255));
    void RenderIsland() {
        var rows=Get<StackPanel>("Details");
        rows.Children.Clear();
        Limit a=data==null?null:data.First,b=data==null?null:data.Second;
        var second=b==null?Visibility.Collapsed:Visibility.Visible;
        Get<Border>("Divider").Visibility=Get<Grid>("LongRing").Visibility=Get<TextBlock>("LongValue").Visibility=second;
        Meter(a,true,rows);
        if(b!=null)Meter(b,false,rows);
        if(a==null)rows.Children.Add(new TextBlock {Text=error??"等待 Codex 产生额度记录",Foreground=Brushes.White,FontSize=12});
        island.ToolTip=data==null?null:(error??"本地快照  "+data.Stamp.ToString("M/d HH:mm:ss"))+" · 单击固定或收起";
    }
    void Meter(Limit limit,bool first,StackPanel rows) {
        int pct=limit==null?0:limit.DisplayLeft;
        Brush tone=new SolidColorBrush(first?Color.FromRgb(94,185,255):Color.FromRgb(104,226,183));
        if(limit!=null && limit.Current && pct<=10)tone=Brushes.LightSalmon;
        Shape arc=Get<Shape>(first?"ShortArc":"LongArc");
        arc.Stroke=tone;arc.Data=Arc(pct,6.35,7.5);
        Get<TextBlock>(first?"ShortValue":"LongValue").Text=limit==null?"—":limit.Value;
        if(limit==null)return;
        var line=new Grid{Margin=new Thickness(0,first?0:4,0,2)};
        line.Children.Add(new TextBlock {Text=limit.Title,FontSize=12,Foreground=Brushes.White});
        string note=limit.Current?limit.Reset.ToString(limit.Reset.Date==DateTime.Today?"HH:mm 重置":"M/d HH:mm 重置"):
            limit.Estimated?Limit.EstimateNote:"等待更新";
        line.Children.Add(new TextBlock {Text=note,Margin=new Thickness(0,0,6,0),
            HorizontalAlignment=HorizontalAlignment.Center,FontSize=limit.Estimated?10:11,Foreground=Brushes.LightGray});
        line.Children.Add(new TextBlock {Text=limit.Value,FontSize=12,Foreground=Brushes.White,FontWeight=FontWeights.SemiBold,HorizontalAlignment=HorizontalAlignment.Right});
        rows.Children.Add(line);
        var track=new Border {Height=3,CornerRadius=new CornerRadius(2),Background=new SolidColorBrush(Color.FromRgb(77,80,88))};
        track.Child=new Border {Width=186.0*pct/100,HorizontalAlignment=HorizontalAlignment.Left,Background=tone,CornerRadius=new CornerRadius(2)};
        rows.Children.Add(track);
    }
    void ShowBall() {
        if(view==Pet.View.Ball){ball.Visibility=Visibility.Visible;return;}
        Pet.PassThrough(handle,false);
        view=Pet.View.Ball;lastBounds=Rect.Empty;
        pinned=false;entered=departed=-1;
        island.Visibility=Visibility.Collapsed;ball.Visibility=Visibility.Visible;
        win.Width=win.Height=86;
        win.Left=savedPosition.X;win.Top=savedPosition.Y;Clamp();
        win.Show();
    }
    void ShowPet(Pet.View next) {
        Rect bounds=next==Pet.View.Meter?pet.Bar:next==Pet.View.Details?pet.Details():Rect.Empty;
        if(next==view && bounds==lastBounds)return;
        if(view==Pet.View.Ball){
            savedPosition=new Point(win.Left,win.Top);
            hover.Stop();hide.Stop();fly.IsOpen=pinned=false;
            ball.Visibility=Visibility.Collapsed;island.Visibility=Visibility.Visible;
        }
        view=next;lastBounds=bounds;
        if(next==Pet.View.Native){win.Hide();return;}
        bool details=next==Pet.View.Details;
        Pet.PassThrough(handle,!details);
        island.CornerRadius=new CornerRadius(details?14:24);
        island.BorderBrush=pinned?Brushes.LightSkyBlue:edge;
        Get<Viewbox>("Meters").Visibility=details?Visibility.Collapsed:Visibility.Visible;
        Get<StackPanel>("Details").Visibility=details?Visibility.Visible:Visibility.Collapsed;
        win.Width=bounds.Width/dpi;win.Height=bounds.Height/dpi;
        win.Left=Math.Round(bounds.Left)/dpi;win.Top=Math.Round(bounds.Top)/dpi;
        if(!win.IsVisible)win.Show();
    }
    async void Scan() {
        scanning=true;
        Pet found=null;
        try {
            found=await Task.Run(()=>Pet.Read());
            scanFailed=false;
        } catch(Exception e) {
            if(!(e is System.Windows.Automation.ElementNotAvailableException || e is System.Runtime.InteropServices.COMException ||
                e is InvalidOperationException || e is UnauthorizedAccessException || e is System.ComponentModel.Win32Exception))throw;
            if(!scanFailed)Log(e);
            scanFailed=true;
        } finally {scanning=false;}
        if(!watch.IsEnabled || !follow.IsChecked || dragging || menu.IsOpen)return;
        if(found!=null && found.Running && pet!=null && !pet.Running)pinned=false;
        pet=found;
        if(found!=null)lastSeen=clock.ElapsedMilliseconds;
        nextScan=clock.ElapsedMilliseconds+(found==null?1700:850);
    }
    void Track() {
        if(!follow.IsChecked || menu.IsOpen || down)return;
        long now=clock.ElapsedMilliseconds;
        if(pet==null && now<nextScan && view==Pet.View.Ball && ball.IsVisible)return;
        var pos=System.Windows.Forms.Cursor.Position;
        var cursor=new Point(pos.X,pos.Y);
        if(pet!=null && !dragging && (System.Windows.Forms.Control.MouseButtons & System.Windows.Forms.MouseButtons.Left)!=0) {
            Rect zone=pet.Bar;zone.Y-=145*pet.Scale;zone.Height+=145*pet.Scale;
            if(zone.Contains(cursor) && !lastBounds.Contains(cursor))dragging=true;
        }
        if(dragging) {
            if(view!=Pet.View.Ball)ShowPet(Pet.View.Native);
            if(System.Windows.Forms.Control.MouseButtons==System.Windows.Forms.MouseButtons.None && !scanning) {
                dragging=false;pet=null;nextScan=0;
            }
            return;
        }
        if(!scanning && now>=nextScan)Scan();
        if(pet==null || !Pet.Visible(pet.Handle) || now-lastSeen>3000) {
            if(now-lastSeen>3000 || (pet==null && !scanning && view==Pet.View.Ball))ShowBall();
            else if(view!=Pet.View.Ball)ShowPet(Pet.View.Native);
            return;
        }
        if(view==Pet.View.Ball && (pinned || fly.IsOpen || ball.IsMouseOver))return;
        // The compact island never owns mouse input. Uncover native actions on
        // approach, before the pointer reaches them, then open beneath on dwell.
        bool over=pet.Bar.Contains(cursor);
        if(!over || pet.Editing)entered=-1;
        else if(entered<0)entered=now;
        if(over || (view==Pet.View.Details && lastBounds.Contains(cursor)))departed=-1;
        else if(departed<0)departed=now;
        bool expand=(entered>=0 && now-entered>=300) ||
                    (view==Pet.View.Details && (departed<0 || now-departed<240));
        if(pet.Editing)pinned=false;
        ShowPet(pet.Choose(cursor,expand,pinned));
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
            if(a.Length>=3 && Int32.TryParse(a[0],out x) && Int32.TryParse(a[1],out y) && Int32.TryParse(a[2],out m)){
                win.Left=x/dpi;win.Top=y/dpi;mode=m;
                follow.IsChecked=a.Length==3 || a[3]!="ball";
            }
        }
        Clamp();Theme();Render();
    }
    void Save() {
        try{File.WriteAllText(Settings,(int)Math.Round(win.Left*dpi)+","+(int)Math.Round(win.Top*dpi)+","+mode+(follow.IsChecked?"":",ball"));}
        catch(IOException e){Log(e);}
        catch(UnauthorizedAccessException e){Log(e);}
    }
    void Open() {
        fly.IsOpen=true;
        hit.UpdateLayout();
        fly.VerticalOffset=(66-hit.ActualHeight)/2;
        Get<TextBlock>("Pin").Text=pinned?"已固定":"单击固定";
    }
    static Geometry Arc(int pct,double r,double c=33) {
        if(pct<=0)return null;
        Point center=new Point(c,c);
        if(pct>=100)return new EllipseGeometry(center,r,r);
        double theta=2*Math.PI*pct/100;
        var end=new Point(c+r*Math.Sin(theta),c-r*Math.Cos(theta));
        var geo=new StreamGeometry();
        using(var ctx=geo.Open()){
            ctx.BeginFigure(new Point(c,c-r),false,false);
            ctx.ArcTo(end,new Size(r,r),0,pct>50,SweepDirection.Clockwise,true,false);
        }
        return geo;
    }
    void Row(Limit entry,int index) {
        Brush tone=ColorOf(index==0?"Blue":"Sea");
        Shape arc=Get<Shape>(index==0?"Outer":"Inner");
        int value=entry==null?0:entry.DisplayLeft;
        if(entry!=null && entry.Current && value<=10)tone=Dark()?Brushes.LightSalmon:Brushes.IndianRed;
        arc.Stroke=tone;arc.Data=Arc(value,index==0?25.25:20);
        arc.StrokeDashArray=entry!=null && entry.Estimated?new DoubleCollection {2,1.5}:null;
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
        RenderIsland();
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
                // Avoid flashing the old ball while locating an already open companion.
                orb.win.SourceInitialized+=delegate {if(orb.follow.IsChecked)orb.ball.Visibility=Visibility.Hidden;};
                var exit=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\CodexOrb.Close");
                var close=ThreadPool.RegisterWaitForSingleObject(exit,(s,t)=>app.Dispatcher.BeginInvoke(new Action(orb.win.Close)),null,Timeout.Infinite,true);
                orb.win.Loaded+=delegate {orb.Refresh();orb.update.Start();if(orb.follow.IsChecked)orb.watch.Start();};
                app.Run(orb.win);
                close.Unregister(null); exit.Dispose();
            }
            return 0;
        } catch(Exception e){Log(e);return 1;}
    }
}
