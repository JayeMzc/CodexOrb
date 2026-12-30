using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Threading;

sealed partial class Orb
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern int GetWindowLong(IntPtr h,int index);
    static void Pump(int ms) {
        var frame=new DispatcherFrame();
        var timer=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(ms) };
        timer.Tick+=delegate {timer.Stop();frame.Continue=false;};
        timer.Start();Dispatcher.PushFrame(frame);
    }
    void TestCapsule(bool render) {
        var area=System.Windows.Forms.Screen.PrimaryScreen.WorkingArea;
        var saved=new Point(win.Left,win.Top);
        DateTime shortReset=data.First.Reset, longReset=data.Second.Reset;
        data.First.Reset=DateTime.Now.AddHours(2);
        data.Second.Reset=DateTime.Today.AddDays(4).AddHours(9);
        Tests.Check(DayLabel(DateTime.Today)=="今天" && DayLabel(DateTime.Today.AddDays(1))=="明天" &&
            DayLabel(data.Second.Reset).StartsWith("周"),"compact reset day labels");
        foreach(bool left in new[]{false,true}){
            mode=left?2:1;Theme();Render();
            win.Left=left?area.Right/dpi-90:area.Left/dpi+4;
            win.UpdateLayout();
            Point anchor=ball.PointToScreen(new Point(33,33));
            Open();Pump(325);
            Tests.Check(opensLeft==left && capsule.IsVisible && Math.Abs(slide.X)<.01 &&
                (anchor-ball.PointToScreen(new Point(33,33))).Length<=1.1,
                "stationary ball, expand "+(left?"left":"right"));
            var outline=shell.Data;
            Tests.Check(outline.Bounds.Width>188 && outline.GetFlattenedPathGeometry().Figures.Count==1 &&
                outline.FillContains(new Point(left?0:66,33)) && !slideArea.Clip.FillContains(new Point(left?145:22,43)),
                "continuous outline and masked labels on the ball");
            if(render)Snapshot(win,left?"capsule-left":"capsule-right");
            Retract();Pump(70);
            double before=slide.X;
            if(SystemParameters.ClientAreaAnimation && Math.Abs(before)>1 && Math.Abs(before)<120)
                Tests.Check(Math.Abs(shell.Data.Bounds.Width+Math.Abs(before)-189.1)<.5,"surface follows moving capsule");
            Open();
            if(SystemParameters.ClientAreaAnimation && Math.Abs(before)>.1 && Math.Abs(before)<capsule.Width)
                Tests.Check(Math.Abs(before-slide.X)<1,"reverse slide in place");
            Pump(330);
            Tests.Check(expanding && capsule.IsVisible && Math.Abs(slide.X)<.01,"interrupted close stays open");
            Retract();Pump(255);
            Tests.Check(!slideArea.IsVisible && win.ActualWidth==86 && shell.Data is System.Windows.Media.EllipseGeometry &&
                (anchor-ball.PointToScreen(new Point(33,33))).Length<=1.1,"restore compact window without drift");
        }
        data.First.Reset=shortReset;data.Second.Reset=longReset;
        win.Left=saved.X;win.Top=saved.Y;win.UpdateLayout();Render();
    }
    static void Snapshot(Window window,string name) {
        window.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>{}));
        var element=(FrameworkElement)window.Content;
        Console.WriteLine("{0} width={1} height={2} visible={3}",name,element.ActualWidth,element.ActualHeight,element.IsVisible);
        var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap(
            (int)Math.Ceiling(element.ActualWidth*2),(int)Math.Ceiling(element.ActualHeight*2),
            192,192,System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(element);
        var png=new System.Windows.Media.Imaging.PngBitmapEncoder();
        png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using(var stream=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,name+".png")))png.Save(stream);
    }
    public static void TestViews(Usage sample,bool render) {
        new Application();
        var o=new Orb();
        o.win.Opacity=0;
        o.win.Show();
        o.win.UpdateLayout();
        var saved=new Point(o.win.Left,o.win.Top);
        o.pet=new Pet {Scale=o.dpi,Bar=new Rect(240*o.dpi,240*o.dpi,126*o.dpi,40*o.dpi),
            Work=new Rect(0,0,1000*o.dpi,800*o.dpi),Activity=Rect.Empty};
        o.data=sample;o.Render();
        o.win.UpdateLayout();
        var upper=o.Get<System.Windows.Shapes.Path>("ShortTrack").Data.Bounds;
        var lower=o.Get<System.Windows.Shapes.Path>("LongTrack").Data.Bounds;
        Tests.Check(upper.Bottom<33 && lower.Bottom>59 && lower.Left<7 && lower.Right>59 &&
            Segment(true,0)==null && Segment(false,0)==null,"split ring track bounds and empty endpoints");
        Tests.Check(o.Get<System.Windows.Controls.TextBlock>("WeeklyNumber").Text=="65%","weekly number below short value");
        if(render)Snapshot(o.win,"glass");
        o.mode=2;o.Theme();o.Render();o.win.UpdateLayout();
        if(render)Snapshot(o.win,"glass-dark");
        o.ambient.IsChecked=false;o.Theme();o.win.UpdateLayout();
        Tests.Check(!o.Get<System.Windows.Shapes.Path>("Frost").IsVisible &&
            o.shell.Fill==o.ColorOf("Surface"),"solid mode");
        o.ambient.IsChecked=true;o.Theme();
        Tests.Check(o.Get<System.Windows.Shapes.Path>("Frost").IsVisible &&
            o.shell.Fill is System.Windows.Media.LinearGradientBrush,"ambient mode");
        o.TestCapsule(render);
        o.pinned=true;o.Open();o.win.UpdateLayout();
        o.ShowPet(Pet.View.Meter);o.win.UpdateLayout();
        Tests.Check(!o.pinned && !o.ball.IsVisible && !o.slideArea.IsVisible,"companion takes precedence over pinned ball");
        Tests.Check((GetWindowLong(o.handle,-20)&0x08080020)==0x08080020 && o.win.ActualWidth==126,
            "compact WPF window is layered, click-through and non-activating");
        Tests.Check(o.Get<System.Windows.Controls.TextBlock>("LongValue").Text=="65%","render secondary percentage");
        if(render)Snapshot(o.win,"meter");
        o.ShowPet(Pet.View.Native);
        Tests.Check(!o.win.IsVisible,"hide overlay for native interaction");
        o.ShowPet(Pet.View.Meter);o.win.UpdateLayout();
        Tests.Check(o.win.FindName("Details")==null && o.island.IsVisible && !o.island.IsHitTestVisible,"companion only exposes the passive meter");
        DateTime reset=sample.First.Reset;
        sample.First.Reset=DateTime.Now.AddSeconds(-1);
        o.Render();o.win.UpdateLayout();
        Tests.Check(o.capsule.ToolTip.ToString().Contains(Limit.EstimateNote),"capsule distinguishes estimated quota");
        Tests.Check(o.Get<System.Windows.Controls.TextBlock>("ShortValue").Text=="≈100%" && o.Get<System.Windows.Controls.TextBlock>("Number").Text=="≈100%" &&
            o.Get<System.Windows.Controls.TextBlock>("LongValue").Text=="65%", "5h estimate in both views, weekly value unchanged");
        sample.Second.Reset=sample.First.Reset;
        o.Render();o.ShowPet(Pet.View.Meter);o.win.UpdateLayout();
        Tests.Check(o.Get<System.Windows.Controls.TextBlock>("ShortValue").Text=="≈100%" &&
            o.Get<System.Windows.Controls.TextBlock>("LongValue").Text=="≈100%" &&
            o.Get<System.Windows.Shapes.Path>("LongSegment").StrokeDashArray.Count>0,"both estimates and dashed weekly segment");
        if(render)Snapshot(o.win,"estimated-meter");
        o.ShowBall();o.win.UpdateLayout();
        if(render)Snapshot(o.win,"estimated-ball");
        sample.First.Reset=sample.Second.Reset=reset;
        o.Render();
        Tests.Check(o.Get<System.Windows.Controls.TextBlock>("Number").Text=="76%" &&
            o.Get<System.Windows.Shapes.Path>("LongSegment").StrokeDashArray==null,"clear estimate styling on sync");
        o.data=new Usage {First=sample.Second};o.Render();
        Tests.Check(o.Get<System.Windows.Controls.TextBlock>("Number").Text=="—" &&
            o.Get<System.Windows.Controls.TextBlock>("WeeklyNumber").Text=="65%","weekly-only snapshot stays on bottom");
        o.data=null;o.Render();
        Tests.Check(o.Get<System.Windows.Controls.TextBlock>("ShortValue").Text=="—","missing data");
        o.ShowBall();o.win.UpdateLayout();
        Tests.Check(o.ball.IsVisible && o.win.ActualWidth==86 && (new Point(o.win.Left,o.win.Top)-saved).Length<1,"restore standalone window");
        // Stand in for a visible companion without interacting with the user's desktop.
        o.pet.Handle=o.handle;o.pet.Running=true;
        o.follow.IsChecked=true;o.pinned=true;
        o.lastSeen=o.clock.ElapsedMilliseconds;o.nextScan=long.MaxValue;
        o.Track();
        Tests.Check(o.view==Pet.View.Native && !o.pinned && !o.ball.IsVisible,"auto-switch from pinned ball to busy companion");
        o.pet=null;o.lastSeen=-3000;o.Track();o.win.UpdateLayout();
        Tests.Check(o.view==Pet.View.Ball && o.ball.IsVisible && (new Point(o.win.Left,o.win.Top)-saved).Length<1,"auto-restore after companion closes");
        o.win.Close();
    }
}
static class Tests
{
    public static void Check(bool result, string label) {
        if (!result) {Console.Error.WriteLine("FAIL  "+label);throw new Exception(label);}
        Console.WriteLine("PASS  " + label);
    }

    [STAThread]
    static int Main(string[] args) {
        if(args.Length>0 && args[0]=="--pet") {
            for(int i=0;i<5;i++){
                var timer=System.Diagnostics.Stopwatch.StartNew();
                var p=Pet.Read();
                Console.WriteLine(p==null?"No companion":String.Format("bar={0} work={1} activity={2} busy={3} editing={4}",p.Bar,p.Work,p.Activity,p.Running,p.Editing));
                Console.WriteLine("Read {0}ms",timer.ElapsedMilliseconds);
                System.Threading.Thread.Sleep(500);
            }
            return 0;
        }
        const string sample = @"{""timestamp"":""2026-01-02T03:04:05Z"",""type"":""event_msg"",""payload"":{""type"":""token_count"",""rate_limits"":{""limit_id"":""codex"",""primary"":{""used_percent"":24,""resets_at"":4102444800,""window_minutes"":300},""secondary"":{""used_percent"":35,""resets_at"":4102444800,""window_minutes"":10080}}}}";
        string dir = Path.Combine(Path.GetTempPath(), "CodexOrbTests-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(dir, "rollout-sample.jsonl");
        Directory.CreateDirectory(dir);
        try {
            Usage row = Usage.Parse(sample);
            Check(row.First.Value == "76%" && row.Second.Value == "65%", "two quota windows");
            Check(Usage.Parse(sample.Replace("4102444800", "1000000000")).First.Value == "—", "reject reset preceding snapshot");
            string recent=sample.Replace("2026-01-02T03:04:05Z",DateTime.UtcNow.AddMinutes(-10).ToString("o"));
            string elapsed=DateTimeOffset.UtcNow.AddMinutes(-1).ToUnixTimeSeconds().ToString();
            string exhausted=recent.Replace(":24,",":100,").Replace("4102444800,\"window_minutes\":300",elapsed+",\"window_minutes\":300");
            File.WriteAllText(file,exhausted+"\n");
            Usage old=Usage.Read(dir);
            Check(old.First.Estimated && old.First.Value=="≈100%" && old.First.DisplayLeft==100 && old.First.Left==0 &&
                old.First.Next==Limit.EstimateNote && old.Second.Value=="65%", "estimate only 5h after depletion, preserve measured zero");
            File.AppendAllText(file,recent.Replace(":24,",":3,").Replace(":35,",":36,")+"\n");
            Usage synced=Usage.Read(dir);
            Check(!synced.First.Estimated && synced.First.Value=="97%" && synced.Second.Value=="64%", "new measurement replaces estimate");
            File.Delete(file);
            var weekly=Usage.Parse(recent.Replace("4102444800,\"window_minutes\":10080",elapsed+",\"window_minutes\":10080"));
            Check(weekly.First.Value=="76%" && weekly.Second.Estimated && weekly.Second.Value=="≈100%", "weekly estimate independent of 5h");
            Check(Usage.Parse(exhausted.Replace("secondary","absent")).First.Estimated,"estimate single window");
            Check(Usage.Parse(exhausted.Replace(":300}",":60}")).First.Value=="—","unsupported period stays unknown");
            Check(Usage.Parse(sample.Replace("codex", "other")) == null, "ignore other products");
            Check(Usage.Parse(sample.Replace("token_count", "message")) == null, "ignore chat events");
            Check(Usage.Parse(sample.Replace("secondary", "absent")).Second == null, "one window");
            Check(Usage.Read(dir) == null, "empty session directory");
            File.WriteAllText(file, sample + "\n" + new string('x', 130000) + "\n" + sample.Substring(0, 180), new UTF8Encoding(false));
            Check(Usage.Read(dir).First.Left == 76, "skip oversized and incomplete records");
            File.AppendAllText(file, "\n" + sample.Replace(":24,", ":100,") + "\n");
            Check(Usage.Read(dir).First.Left == 0, "refresh on append");
            string app = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                                      @"WindowsApps\OpenAI.Codex_1.0.0.0_x64__2p2nqsd0c76g0\app");
            Check(OrbLink.DesktopPath(Path.Combine(app, "ChatGPT.exe")) &&
                  OrbLink.DesktopPath(Path.Combine(app, "Codex.exe")), "desktop application");
            Check(!OrbLink.DesktopPath(Path.Combine(dir, "codex.exe")), "exclude CLI");
            var avatar=new Rect(640,120,170,185);
            Rect expandedBar=Pet.Anchor(avatar,new Rect(477,311,496,60),1.5);
            Check(Pet.Anchor(avatar,Rect.Empty,1.5)==expandedBar,"stay under avatar when native controls collapse");
            var pet=new Pet {Scale=1.5,Work=new Rect(0,0,2560,1528),Bar=new Rect(2267,1372,189,61),Activity=Rect.Empty};
            Point far=new Point(100,100),near=new Point(2260,1380);
            Check(pet.Choose(far)==Pet.View.Meter,"idle quota island");
            Check(pet.Choose(near)==Pet.View.Native,"uncover native buttons before entry");
            Check(pet.Choose(new Point(2360,1400))==Pet.View.Native,"hover leaves native controls visible");
            pet.Running=true;
            Check(pet.Choose(far)==Pet.View.Native,"yield during activity");
            pet.Editing=true;
            Check(pet.Choose(near)==Pet.View.Native,"yield to native input");
            pet.Editing=pet.Running=false;
            pet.Bar=new Rect(2369,1466,189,61);
            Check(pet.Choose(far)==Pet.View.Meter,"show compact island inside work area");
            pet.Activity=pet.Bar;
            Check(pet.Choose(far)==Pet.View.Native,"do not obscure activity");
            Orb.TestViews(Usage.Parse(recent),args.Length>0 && args[0]=="--render");
            return 0;
        } finally {
            File.Delete(file);
            Directory.Delete(dir);
        }
    }
}
