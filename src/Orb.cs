using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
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
    readonly Grid ball,slideArea,capsule;
    readonly Border island;
    readonly Shape shell;
    readonly TranslateTransform slide=new TranslateTransform();
    bool expanding,opensLeft;
    double restingLeft;
    DateTime renderedDay;
    readonly ContextMenu menu=new ContextMenu();
    readonly MenuItem follow=new MenuItem {Header="跟随桌面伙伴",IsCheckable=true,IsChecked=true};
    readonly MenuItem ambient=new MenuItem {Header="环境模式 · 磨砂玻璃",IsCheckable=true,IsChecked=true};
    readonly DispatcherTimer watch=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(40)};
    readonly Stopwatch clock=Stopwatch.StartNew();
    Pet pet;
    Pet.View view=Pet.View.Ball;
    Rect lastBounds=Rect.Empty;
    bool scanning, scanFailed, dragging, movingBall;
    long nextScan, lastSeen;
    Point savedPosition;
    IntPtr handle;
    bool pinned, down, busy;
    Point origin;
    Usage data;
    string error;
    int mode;
    bool firstValid, secondValid;
    double dpi;
    readonly DispatcherTimer hover=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(160)};
    readonly DispatcherTimer hide=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(170)};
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
        ball=Get<Grid>("Ball");slideArea=Get<Grid>("SlideArea");
        capsule=Get<Grid>("Capsule");capsule.RenderTransform=slide;
        shell=Get<Shape>("Shell");
        slide.Changed+=delegate{UpdateShell();};
        UpdateShell();
        island=Get<Border>("Island");
        Get<Shape>("ShortTrack").Data=Segment(true,100);
        Get<Shape>("LongTrack").Data=Segment(false,100);
        Get<Shape>("Frost").Fill=Grain();
        win.SourceInitialized+=delegate{
            dpi=PresentationSource.FromVisual(win).CompositionTarget.TransformToDevice.M11;
            handle=new System.Windows.Interop.WindowInteropHelper(win).Handle;
            Restore();
        };
        hover.Tick+=delegate{hover.Stop();if(ball.IsMouseOver && !down && !movingBall && !menu.IsOpen)Open();};
        hide.Tick+=delegate{hide.Stop();if(!pinned && !ball.IsMouseOver && !capsule.IsMouseOver)Retract();};
        ball.MouseEnter+=delegate{
            hide.Stop();
            if(down || movingBall || menu.IsOpen)return;
            if(slideArea.IsVisible)Open();else hover.Start();
        };
        ball.MouseLeave+=delegate{hover.Stop();hide.Start();};
        capsule.MouseEnter+=delegate{hide.Stop();Open();};
        capsule.MouseLeave+=delegate{hide.Start();};
        ball.MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){
            origin=e.GetPosition(ball);down=true;ball.CaptureMouse();hover.Stop();
        };
        ball.MouseMove+=delegate(object sender,MouseEventArgs e){
            if(!down || e.LeftButton!=MouseButtonState.Pressed || (e.GetPosition(ball)-origin).Length<4)return;
            down=false;ball.ReleaseMouseCapture();
            movingBall=true;
            Collapse();
            try {if(Mouse.LeftButton==MouseButtonState.Pressed)win.DragMove();}
            finally {movingBall=false;}
            Clamp();Save();if(pinned)Open();
        };
        ball.MouseLeftButtonUp+=delegate{
            if(!down)return;
            down=false;ball.ReleaseMouseCapture();pinned=!pinned;
            if(pinned)Open();else Retract();
        };
        ball.LostMouseCapture+=delegate{down=false;};
        capsule.MouseLeftButtonUp+=delegate{Refresh();};
        win.KeyDown+=delegate(object sender,KeyEventArgs e){
            if(e.Key!=Key.Escape)return;
            pinned=false;Retract();
        };
        MenuItem refresh=new MenuItem {Header="刷新额度"};
        MenuItem theme=new MenuItem {Header="切换深浅外观"};
        MenuItem reset=new MenuItem {Header="恢复默认位置"};
        MenuItem quit=new MenuItem {Header="本次退出悬浮球"};
        refresh.Click+=delegate{Refresh();};
        theme.Click+=delegate{mode=Dark()?1:2;Theme();Render();Save();};
        ambient.Click+=delegate{Theme();Save();};
        reset.Click+=delegate{pinned=false;Collapse();DefaultPosition();Save();};
        quit.Click+=delegate{win.Close();};
        follow.Click+=delegate{
            pinned=false;pet=null;nextScan=0;ShowBall();Save();
            if(follow.IsChecked)watch.Start();else watch.Stop();
        };
        menu.Items.Add(refresh);menu.Items.Add(follow);menu.Items.Add(ambient);menu.Items.Add(theme);menu.Items.Add(reset);menu.Items.Add(new Separator());menu.Items.Add(quit);
        capsule.ContextMenu=ball.ContextMenu=menu;
        menu.Opened+=delegate{
            hover.Stop();pinned=false;Collapse();
        };
        watch.Tick+=delegate{Track();};
        update.Tick+=delegate{Refresh();};
        win.Closed+=delegate{watch.Stop();update.Stop();hover.Stop();hide.Stop();Application.Current.Shutdown();};
    }
    void RenderIsland() {
        Limit a=data==null?null:data.First,b=data==null?null:data.Second;
        var second=b==null?Visibility.Collapsed:Visibility.Visible;
        Get<Border>("Divider").Visibility=Get<Grid>("LongRing").Visibility=Get<TextBlock>("LongValue").Visibility=second;
        Meter(a,true);
        if(b!=null)Meter(b,false);
    }
    void Meter(Limit limit,bool first) {
        int pct=limit==null?0:limit.DisplayLeft;
        Brush tone=new SolidColorBrush(first?Color.FromRgb(94,185,255):Color.FromRgb(104,226,183));
        if(limit!=null && limit.Current && pct<=10)tone=Brushes.LightSalmon;
        Shape arc=Get<Shape>(first?"ShortArc":"LongArc");
        arc.Stroke=tone;arc.Data=Arc(pct,6.35,7.5);
        Get<TextBlock>(first?"ShortValue":"LongValue").Text=limit==null?"—":limit.Value;
    }
    void ShowBall() {
        if(view==Pet.View.Ball){ball.Visibility=Visibility.Visible;return;}
        Pet.PassThrough(handle,false);
        view=Pet.View.Ball;lastBounds=Rect.Empty;
        pinned=false;
        island.Visibility=Visibility.Collapsed;ball.Visibility=Visibility.Visible;
        win.Width=win.Height=86;
        win.Left=savedPosition.X;win.Top=savedPosition.Y;Clamp();
        win.Show();
    }
    void ShowPet(Pet.View next) {
        Rect bounds=next==Pet.View.Meter?pet.Bar:Rect.Empty;
        if(next==view && bounds==lastBounds)return;
        if(view==Pet.View.Ball){
            Collapse();
            savedPosition=new Point(win.Left,win.Top);
            hover.Stop();hide.Stop();pinned=false;
            ball.Visibility=Visibility.Collapsed;island.Visibility=Visibility.Visible;
        }
        view=next;lastBounds=bounds;
        if(next==Pet.View.Native){win.Hide();return;}
        Pet.PassThrough(handle,true);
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
        pet=found;
        if(found!=null)lastSeen=clock.ElapsedMilliseconds;
        nextScan=clock.ElapsedMilliseconds+(found==null?1100:850);
    }
    void Track() {
        if(!follow.IsChecked || menu.IsOpen || down || movingBall)return;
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
        if(pet!=null && !Pet.Visible(pet.Handle)) {
            pet=null;nextScan=0;ShowBall();return;
        }
        if(pet==null || now-lastSeen>3000) {
            if(now-lastSeen>1800 || (!scanning && view==Pet.View.Ball))ShowBall();
            else if(view!=Pet.View.Ball)ShowPet(Pet.View.Native);
            return;
        }
        ShowPet(pet.Choose(cursor));
    }
    bool Dark() {
        return mode==2 || (mode==0 && Convert.ToInt32(Registry.GetValue(
            @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1))==0);
    }
    // A static texture avoids continuously sampling the desktop under the ball.
    static Brush Grain() {
        byte[] pixels=new byte[128*128];
        new Random(7).NextBytes(pixels);
        var image=System.Windows.Media.Imaging.BitmapSource.Create(128,128,192,192,PixelFormats.Gray8,null,pixels,128);
        var brush=new ImageBrush(image){TileMode=TileMode.Tile,ViewportUnits=BrushMappingMode.Absolute,
            Viewport=new Rect(0,0,64,64)};
        brush.Freeze();
        return brush;
    }
    static Color Tint(string hex) {return (Color)ColorConverter.ConvertFromString(hex);}
    void Theme() {
        bool dark=Dark(),glass=ambient.IsChecked;
        string[] keys={"Surface","Line","Ink","Soft","Track","Blue","Sea"};
        string[] colors=dark?new[]{"#242527","#404145","#F5F6F7","#B0B4BB","#414349","#76ADFF","#4AD1B6"}:
            new[]{"#FEFEFF","#DFE2E8","#17191F","#636B78","#E9EDF3","#2769E8","#11967F"};
        for(int i=0;i<keys.Length;i++)win.Resources[keys[i]]=new SolidColorBrush(Tint(colors[i]));
        Get<Shape>("Frost").Visibility=glass?Visibility.Visible:Visibility.Collapsed;
        shell.Fill=ColorOf("Surface");shell.Stroke=ColorOf("Line");
        if(glass) {
            var tint=SystemParameters.WindowGlassColor;
            var fill=new LinearGradientBrush {StartPoint=new Point(.5,0),EndPoint=new Point(.5,1)};
            fill.GradientStops.Add(new GradientStop(Tint(dark?"#C2475266":"#EBFFFFFF"),0));
            fill.GradientStops.Add(new GradientStop(Tint(dark?"#DB171D2B":"#DDF1F6FF"),.56));
            var baseColor=Tint(dark?"#BE222B3D":"#C3F8FCFF");
            fill.GradientStops.Add(new GradientStop(Color.FromArgb(baseColor.A,
                (byte)((baseColor.R*6+tint.R)/7),(byte)((baseColor.G*6+tint.G)/7),(byte)((baseColor.B*6+tint.B)/7)),1));
            shell.Fill=fill;
            shell.Stroke=new LinearGradientBrush(Tint("#F2FFFFFF"),Tint("#45FFFFFF"),90);
        }
        var track=glass?new SolidColorBrush(Tint(dark?"#3CDAEAFF":"#26304760")):ColorOf("Track");
        Get<Shape>("ShortTrack").Stroke=Get<Shape>("LongTrack").Stroke=track;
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
                ambient.IsChecked=a.Length<5 || a[4]!="solid";
            }
        }
        Clamp();Theme();Render();
    }
    void Save() {
        try{File.WriteAllText(Settings,(int)Math.Round(win.Left*dpi)+","+(int)Math.Round(win.Top*dpi)+","+mode+
            (follow.IsChecked?",auto":",ball")+(ambient.IsChecked?",glass":",solid"));}
        catch(IOException e){Log(e);}
        catch(UnauthorizedAccessException e){Log(e);}
    }
    // A single outline prevents a second shadow or a moving seam under the glass.
    void UpdateShell() {
        double extension=slideArea.Visibility==Visibility.Visible?capsule.Width-33-Math.Abs(slide.X):0;
        const double radius=32.55;
        if(extension<=0){
            shell.Data=new EllipseGeometry(new Point(33,33),radius,radius);
            return;
        }
        // Grow the rounded shoulders only as far as the moving end cap permits.
        double t=Math.Min(1,extension/32);
        double x=14*t,y=Math.Sqrt(radius*radius-x*x),r=radius-7*t,tip=extension+7*t;
        Func<double,double,Point> at=(u,v)=>new Point(33+(opensLeft?-u:u),33+v);
        var sweep=opensLeft?SweepDirection.Counterclockwise:SweepDirection.Clockwise;
        var shape=new StreamGeometry();
        using(var g=shape.Open()) {
            g.BeginFigure(at(x,y),true,true);
            g.ArcTo(at(x,-y),new Size(radius,radius),0,true,sweep,true,true);
            double tangent=8*t*x/y;
            g.BezierTo(at(x+8*t,-y+tangent),at(26*t,-r),at(35*t,-r),true,true);
            g.LineTo(at(tip,-r),true,true);
            g.ArcTo(at(tip,r),new Size(r,r),0,false,sweep,true,true);
            g.LineTo(at(35*t,r),true,true);
            g.BezierTo(at(26*t,r),at(x+8*t,y-tangent),at(x,y),true,true);
        }
        shape.Freeze();
        shell.Data=shape;
    }
    void Open() {
        if(view!=Pet.View.Ball || expanding)return;
        if(slideArea.Visibility!=Visibility.Visible){
            restingLeft=win.Left;
            var area=Screen.FromPoint(new System.Drawing.Point((int)((win.Left+43)*dpi),(int)((win.Top+43)*dpi))).WorkingArea;
            double extra=slideArea.Width-43;
            opensLeft=(win.Left+86+extra)*dpi>area.Right;
            // Extend the layered window only while the capsule is in use.
            ball.HorizontalAlignment=opensLeft?HorizontalAlignment.Right:HorizontalAlignment.Left;
            ball.Margin=new Thickness(10,0,10,0);
            slideArea.HorizontalAlignment=opensLeft?HorizontalAlignment.Left:HorizontalAlignment.Right;
            // Keep reset labels outside the ball even halfway through a slide.
            slideArea.Clip=new CombinedGeometry(GeometryCombineMode.Exclude,
                new RectangleGeometry(new Rect(0,0,slideArea.Width,slideArea.Height)),
                new EllipseGeometry(new Point(opensLeft?slideArea.Width:0,43),33,33));
            capsule.HorizontalAlignment=ball.HorizontalAlignment;
            Get<StackPanel>("Rows").Margin=opensLeft?new Thickness(0,0,28,0):new Thickness(28,0,0,0);
            slide.X=HiddenOffset;
            win.Width=86+extra;
            if(opensLeft)win.Left=restingLeft-extra;
            slideArea.Visibility=Visibility.Visible;
        }
        Animate(true);
    }
    double HiddenOffset {get{return opensLeft?capsule.Width:-capsule.Width;}}
    void Retract() {
        hover.Stop();
        if(expanding)Animate(false);
    }
    void Animate(bool show) {
        expanding=show;
        // Sample the current animated position so reversing never jumps to an endpoint.
        double from=slide.X,to=show?0:HiddenOffset;
        slide.BeginAnimation(TranslateTransform.XProperty,null);
        slide.X=from;
        if(!SystemParameters.ClientAreaAnimation || Math.Abs(to-from)<.5){
            slide.X=to;
            if(!show)Collapse();
            return;
        }
        double ms=(show?245:190)*Math.Sqrt(Math.Abs(to-from)/capsule.Width);
        var motion=new DoubleAnimation(from,to,TimeSpan.FromMilliseconds(ms)){
            EasingFunction=show?(IEasingFunction)new CubicEase{EasingMode=EasingMode.EaseOut}:
                new QuadraticEase{EasingMode=EasingMode.EaseInOut}
        };
        motion.Completed+=delegate{
            if(show!=expanding || !slideArea.IsVisible || win.Dispatcher.HasShutdownStarted)return;
            slide.X=to;
            slide.BeginAnimation(TranslateTransform.XProperty,null);
            if(!show)Collapse();
        };
        slide.BeginAnimation(TranslateTransform.XProperty,motion);
    }
    void Collapse() {
        if(slideArea.Visibility!=Visibility.Visible)return;
        expanding=false;
        slide.BeginAnimation(TranslateTransform.XProperty,null);
        slideArea.Visibility=Visibility.Collapsed;
        UpdateShell();
        ball.HorizontalAlignment=HorizontalAlignment.Center;ball.Margin=new Thickness(0);
        win.Width=86;win.Left=restingLeft;
    }
    static Geometry Arc(int pct,double r,double c,double start=0,double span=360) {
        if(pct<=0)return null;
        double sweep=span*pct/100;
        if(sweep>=360)return new EllipseGeometry(new Point(c,c),r,r);
        Func<double,Point> at=deg=>new Point(c+r*Math.Sin(deg*Math.PI/180),c-r*Math.Cos(deg*Math.PI/180));
        var geo=new StreamGeometry();
        using(var ctx=geo.Open()){
            ctx.BeginFigure(at(start),false,false);
            ctx.ArcTo(at(start+sweep),new Size(r,r),0,sweep>180,SweepDirection.Clockwise,true,false);
        }
        return geo;
    }
    static Geometry Segment(bool upper,int pct) {
        // Clockwise from 10 to 2 and from 2 back to 10, with room for rounded caps.
        const double inset=7;
        return Arc(pct,27,33,(upper?-60:60)+inset,(upper?120:240)-2*inset);
    }
    void DrawSegment(bool upper,Limit entry) {
        var arc=Get<Shape>(upper?"ShortSegment":"LongSegment");
        var label=Get<TextBlock>(upper?"Number":"WeeklyNumber");
        bool low=entry!=null && entry.Current && entry.Left<=10;
        arc.Stroke=low?(Dark()?Brushes.LightSalmon:Brushes.IndianRed):ColorOf(upper?"Blue":"Sea");
        arc.Data=Segment(upper,entry==null?0:entry.DisplayLeft);
        arc.StrokeDashArray=entry!=null && entry.Estimated?new DoubleCollection {1.6,1}:null;
        label.Text=entry==null?"—":entry.Value;
        label.Foreground=low?arc.Stroke:ColorOf(entry==null?"Soft":"Ink");
    }
    static string DayLabel(DateTime day) {
        int days=(day.Date-DateTime.Today).Days;
        if(days==0)return "今天";
        if(days==1)return "明天";
        return days<7?"周"+"日一二三四五六"[(int)day.DayOfWeek]:day.ToString("M/d");
    }
    void Row(Limit entry,bool upper) {
        var rows=Get<StackPanel>("Rows");
        Brush tone=ColorOf(upper?"Blue":"Sea");
        var line=new Grid{Height=21};
        if(!upper)rows.Children.Add(new Border{Height=.7,Background=ColorOf("Ink"),Opacity=.13});
        rows.Children.Add(line);
        line.Children.Add(new System.Windows.Shapes.Ellipse{Width=5,Height=5,Fill=tone,HorizontalAlignment=HorizontalAlignment.Left});
        string title=entry==null?(upper?"5h":"每周"):entry.Minutes==300?"5h":entry.Title;
        line.Children.Add(new Viewbox{MaxWidth=27,MaxHeight=16,Margin=new Thickness(10,0,65,0),StretchDirection=StretchDirection.DownOnly,
            HorizontalAlignment=HorizontalAlignment.Center,Child=new TextBlock{Text=title,Foreground=tone,FontSize=11,FontWeight=FontWeights.SemiBold}});
        if(entry!=null && entry.Current){
            line.Children.Add(new Viewbox{MaxWidth=27,MaxHeight=16,StretchDirection=StretchDirection.DownOnly,
                HorizontalAlignment=HorizontalAlignment.Center,Child=new TextBlock{Text=DayLabel(entry.Reset),FontSize=10.5,Foreground=ColorOf("Soft")}});
            line.Children.Add(new TextBlock{Text=entry.Reset.ToString("HH:mm"),FontSize=13,FontWeight=FontWeights.SemiBold,
                HorizontalAlignment=HorizontalAlignment.Right});
        } else {
            string status=entry==null?(error==null?"暂无记录":"读取失败"):entry.Estimated?"预计已重置":"等待更新";
            line.Children.Add(new TextBlock{Text=status,FontSize=11,Foreground=ColorOf("Soft"),HorizontalAlignment=HorizontalAlignment.Right});
        }
    }
    void Render() {
        firstValid=data!=null && data.First.Current;
        secondValid=data!=null && data.Second!=null && data.Second.Current;
        Get<StackPanel>("Rows").Children.Clear();
        renderedDay=DateTime.Today;
        RenderIsland();
        Limit first=data==null?null:data.First,second=data==null?null:data.Second;
        bool weeklyOnly=first!=null && first.Minutes==10080 && second==null;
        DrawSegment(true,weeklyOnly?null:first);
        DrawSegment(false,weeklyOnly?first:second);
        Row(weeklyOnly?null:first,true);
        Row(weeklyOnly?first:second,false);
        string hint=error!=null?"读取失败 · 保留上次记录":data==null?"等待 Codex 产生额度记录":
            "本地快照  "+data.Stamp.ToString(data.Stamp.Date==DateTime.Today?"HH:mm:ss":"M 月 d 日 HH:mm");
        if((first!=null && first.Estimated) || (second!=null && second.Estimated))hint=Limit.EstimateNote+"\n"+hint;
        capsule.ToolTip=hint+" · 点击刷新";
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
        if(prior!=data || before!=error || renderedDay!=DateTime.Today || firstValid!=(data!=null && data.First.Current) ||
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
