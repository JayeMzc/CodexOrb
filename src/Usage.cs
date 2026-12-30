using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Web.Script.Serialization;

sealed class Limit
{
    public int Minutes, Left;
    public DateTime Reset;
    public DateTime Recorded;
    public bool Current { get { return Reset > DateTime.Now; } }
    // Never overwrite the measured percentage or advance a reset time locally.
    public bool Estimated { get { return !Current && Reset>Recorded && (Minutes==300 || Minutes==10080); } }
    public int DisplayLeft { get { return Current ? Left : Estimated ? 100 : 0; } }
    public string Value { get { return Current ? Left + "%" : Estimated ? "≈100%" : "—"; } }
    public const string EstimateNote="预计已重置，等待同步";
    public string Title {
        get {
            if (Minutes == 10080) return "每周";
            if (Minutes % 1440 == 0) return (Minutes / 1440) + " 天";
            if (Minutes % 60 == 0) return (Minutes / 60) + " 小时";
            return Minutes + " 分钟";
        }
    }
    public string Next {
        get {
            if (Estimated) return EstimateNote;
            if (!Current) return "已到重置时间，等待新记录";
            int days = (Reset.Date - DateTime.Today).Days;
            string day = days == 0 ? "今天" : days == 1 ? "明天" : Reset.ToString("M 月 d 日");
            return day + Reset.ToString(" HH:mm") + " 重置";
        }
    }
}

sealed class Usage
{
    public Limit First, Second;
    public DateTime Stamp;
    private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 65536 };
    private static readonly DateTime Epoch = new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc);
    private static object Field(object obj, string key) {
        var fields = obj as Dictionary<string,object>;
        object value;
        return fields != null && fields.TryGetValue(key,out value) ? value : null;
    }
    static Limit Window(object row,DateTime recorded) {
        if (Field(row,"used_percent")==null || Field(row,"resets_at")==null) return null;
        double used=Convert.ToDouble(Field(row,"used_percent"));
        int mins=Convert.ToInt32(Field(row,"window_minutes"));
        if (mins<=0 || used<0 || Double.IsNaN(used) || Double.IsInfinity(used)) return null;
        return new Limit {Minutes=mins, Left=(int)Math.Round(Math.Max(0,100-used),MidpointRounding.AwayFromZero),
            Reset=Epoch.AddSeconds(Convert.ToInt64(Field(row,"resets_at"))).ToLocalTime(),Recorded=recorded};
    }
    public static Usage Parse(string line) {
        object item=Json.DeserializeObject(line);
        object row=Field(item,"payload"), rate=Field(row,"rate_limits");
        if ((string)Field(item,"type")!="event_msg" || (string)Field(row,"type")!="token_count" || rate==null) return null;
        string id=Field(rate,"limit_id") as string;
        if (!String.IsNullOrEmpty(id) && id!="codex") return null;
        DateTimeOffset time;
        if (!DateTimeOffset.TryParse(Field(item,"timestamp") as string,out time)) return null;
        Limit a=Window(Field(rate,"primary"),time.LocalDateTime), b=Window(Field(rate,"secondary"),time.LocalDateTime);
        if (a==null && b==null) return null;
        if (a==null || (b!=null && a.Minutes>b.Minutes)) { var temp=a;a=b;b=temp; }
        return new Usage {Stamp=time.LocalDateTime,First=a,Second=b};
    }

    // Walk backwards by blocks, without loading a complete conversation or decoding large lines.
    static Usage Recent(FileInfo file) {
        using (var fs=new FileStream(file.FullName,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)) {
            byte[] block=new byte[32768], line=new byte[65536];
            long pos=fs.Length, end=Math.Max(0,pos-8388608);
            int n=0;
            while(pos>end) {
                int take=(int)Math.Min(pos,block.Length);
                pos-=take; fs.Position=pos;
                int read=fs.Read(block,0,take);
                if (read!=take) throw new IOException("Session changed during read");
                for(int i=read-1;i>=0;i--) {
                    if(block[i]!=10) {if(n<line.Length) line[line.Length-1-n++]=block[i]; if(pos+i>0) continue;}
                    if(n>0 && n<line.Length) {
                        string s=Encoding.UTF8.GetString(line,line.Length-n,n);
                        if(s.Contains("\"rate_limits\"") && s.Contains("\"token_count\"")) {
                            try {
                                Usage u=Parse(s);
                                if(u!=null) return u;
                            }
                            catch(Exception e) {
                                if (!(e is ArgumentException || e is FormatException || e is InvalidOperationException || e is OverflowException || e is InvalidCastException)) throw;
                                System.Diagnostics.Trace.WriteLine("Ignoring malformed quota row: "+e.GetType().Name);
                            }
                        }
                    }
                    n=0;
                }
            }
        }
        return null;
    }
    sealed class Cached { public long Ticks, Length; public Usage Value; }
    readonly static Dictionary<string,Cached> Cache=new Dictionary<string,Cached>();
    public static Usage Read(string root) {
        var files=new DirectoryInfo(root).GetFiles("rollout-*.jsonl",SearchOption.AllDirectories)
            .OrderByDescending(f=>f.LastWriteTimeUtc).Take(12);
        Usage last=null;
        foreach(var file in files) {
            if (last!=null && file.LastWriteTimeUtc < last.Stamp.ToUniversalTime().AddSeconds(-3)) break;
            Cached saved;
            if(!Cache.TryGetValue(file.FullName,out saved) || saved.Ticks!=file.LastWriteTimeUtc.Ticks || saved.Length!=file.Length) {
                saved=new Cached {Ticks=file.LastWriteTimeUtc.Ticks,Length=file.Length,Value=Recent(file)};
                if(Cache.Count>80) Cache.Clear();
                Cache[file.FullName]=saved;
            }
            if(saved.Value!=null && (last==null || saved.Value.Stamp>last.Stamp)) last=saved.Value;
        }
        return last;
    }
}
