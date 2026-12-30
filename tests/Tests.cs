using System;
using System.IO;
using System.Text;
using System.Windows;

sealed partial class Orb
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern int GetWindowLong(IntPtr h,int index);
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
        o.ShowPet(Pet.View.Meter);o.win.UpdateLayout();
        Tests.Check((GetWindowLong(o.handle,-20)&0x08080020)==0x08080020 && o.win.ActualWidth==126,
            "compact WPF window is layered, click-through and non-activating");
        Tests.Check(o.Get<System.Windows.Controls.TextBlock>("LongValue").Text=="65%","render secondary percentage");
        if(render)Snapshot(o.win,"meter");
        o.ShowPet(Pet.View.Native);
        Tests.Check(!o.win.IsVisible,"hide overlay for native interaction");
        o.ShowPet(Pet.View.Details);o.win.UpdateLayout();
        Tests.Check(o.win.IsVisible && (GetWindowLong(o.handle,-20)&0x20)==0 && o.win.Top>=280 &&
            o.Get<System.Windows.Controls.StackPanel>("Details").Children.Count==4,"interactive detail panel below buttons");
        if(render)Snapshot(o.win,"details");
        DateTime reset=sample.First.Reset;
        sample.First.Reset=DateTime.Now.AddSeconds(-1);
        o.Render();o.win.UpdateLayout();
        var lines=o.Get<System.Windows.Controls.StackPanel>("Details");
        var text=(System.Windows.Controls.TextBlock)((System.Windows.Controls.Grid)lines.Children[0]).Children[1];
        Tests.Check(text.Text==Limit.EstimateNote && o.Get<System.Windows.Controls.TextBlock>("Number").Text=="≈100%" &&
            o.Get<System.Windows.Controls.TextBlock>("LongValue").Text=="65%", "5h estimate in both views, weekly value unchanged");
        if(render)Snapshot(o.win,"estimated-details");
        sample.Second.Reset=sample.First.Reset;
        o.Render();o.ShowPet(Pet.View.Meter);o.win.UpdateLayout();
        Tests.Check(o.Get<System.Windows.Controls.TextBlock>("ShortValue").Text=="≈100%" &&
            o.Get<System.Windows.Controls.TextBlock>("LongValue").Text=="≈100%" &&
            o.Get<System.Windows.Shapes.Path>("Inner").StrokeDashArray.Count>0,"both estimates and dashed weekly ring");
        if(render)Snapshot(o.win,"estimated-meter");
        o.ShowBall();o.win.UpdateLayout();
        if(render)Snapshot(o.win,"estimated-ball");
        sample.First.Reset=sample.Second.Reset=reset;
        o.Render();
        Tests.Check(o.Get<System.Windows.Controls.TextBlock>("Number").Text=="76%" &&
            o.Get<System.Windows.Shapes.Path>("Inner").StrokeDashArray==null,"clear estimate styling on sync");
        o.data=null;o.Render();
        Tests.Check(o.Get<System.Windows.Controls.TextBlock>("ShortValue").Text=="—","missing data");
        o.ShowBall();o.win.UpdateLayout();
        Tests.Check(o.ball.IsVisible && o.win.ActualWidth==86 && (new Point(o.win.Left,o.win.Top)-saved).Length<1,"restore standalone window");
        o.win.Close();
    }
}
static class Tests
{
    public static void Check(bool result, string label) {
        if (!result) throw new Exception(label);
        Console.WriteLine("PASS  " + label);
    }

    [STAThread]
    static int Main(string[] args) {
        if(args.Length>0 && args[0]=="--pet") {
            for(int i=0;i<5;i++){
                var timer=System.Diagnostics.Stopwatch.StartNew();
                var p=Pet.Read();
                Console.WriteLine(p==null?"No companion":String.Format("bar={0} work={1} activity={2} busy={3} editing={4} details={5}",p.Bar,p.Work,p.Activity,p.Running,p.Editing,p.Details()));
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
            var pet=new Pet {Scale=1.5,Work=new Rect(0,0,2560,1528),Bar=new Rect(2267,1372,189,61),Activity=Rect.Empty};
            Point far=new Point(100,100),near=new Point(2260,1380);
            Check(pet.Choose(far,false,false)==Pet.View.Meter,"idle quota island");
            Check(pet.Choose(near,false,false)==Pet.View.Native,"uncover native buttons before entry");
            Check(pet.Choose(near,true,false)==Pet.View.Details && pet.Details().Top>pet.Bar.Bottom,"hover below the native controls");
            pet.Running=true;
            Check(pet.Choose(far,false,false)==Pet.View.Native,"yield during activity");
            pet.Editing=true;
            Check(pet.Choose(near,true,true)==Pet.View.Native,"native input takes precedence over pin");
            pet.Editing=pet.Running=false;
            pet.Bar=new Rect(2369,1466,189,61);
            Check(pet.Work.Contains(pet.Details()) && pet.Details().Right<pet.Bar.Left,"avoid bottom right screen edge");
            pet.Activity=pet.Details();
            Check(pet.Details().IsEmpty && pet.Choose(near,true,false)!=Pet.View.Details,"do not obscure activity");
            Orb.TestViews(Usage.Parse(recent),args.Length>0 && args[0]=="--render");
            return 0;
        } finally {
            File.Delete(file);
            Directory.Delete(dir);
        }
    }
}
