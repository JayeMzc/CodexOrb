using System;
using System.IO;
using System.Text;

static class Tests
{
    static void Check(bool result, string label) {
        if (!result) throw new Exception(label);
        Console.WriteLine("PASS  " + label);
    }

    static int Main() {
        const string sample = @"{""timestamp"":""2026-01-02T03:04:05Z"",""type"":""event_msg"",""payload"":{""type"":""token_count"",""rate_limits"":{""limit_id"":""codex"",""primary"":{""used_percent"":24,""resets_at"":4102444800,""window_minutes"":300},""secondary"":{""used_percent"":35,""resets_at"":4102444800,""window_minutes"":10080}}}}";
        string dir = Path.Combine(Path.GetTempPath(), "CodexOrbTests-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(dir, "rollout-sample.jsonl");
        Directory.CreateDirectory(dir);
        try {
            Usage row = Usage.Parse(sample);
            Check(row.First.Value == "76%" && row.Second.Value == "65%", "two quota windows");
            Check(Usage.Parse(sample.Replace("4102444800", "1000000000")).First.Value == "—", "expired quota");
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
            return 0;
        } finally {
            File.Delete(file);
            Directory.Delete(dir);
        }
    }
}
