using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace Duo
{
    internal sealed class LoginRequired : IOException
    {
        public LoginRequired() : base("请先打开桌面版登录，再刷新额度。") { }
    }
    internal sealed class Interval
    {
        public string Title, Reset;
        public double Left;
    }

    internal static class Quota
    {
        static object Get(Map data, string key)
        {
            object value;
            return data != null && data.TryGetValue(key, out value) ? value : null;
        }

        public static List<Interval> Parse(Map result)
        {
            var quota = Get(Get(result, "rateLimitsByLimitId") as Map, "codex") as Map ?? Get(result, "rateLimits") as Map;
            var list = new List<Interval>();
            foreach (string key in new[] { "primary", "secondary" })
            {
                var item = Get(quota, key) as Map;
                object used = Get(item, "usedPercent");
                if (used == null) continue;
                double percent = Convert.ToDouble(used);
                if (Double.IsNaN(percent) || percent < 0 || percent > 100) continue;
                int mins = Convert.ToInt32(Get(item, "windowDurationMins"));
                string title = mins <= 0 ? (key == "primary" ? "第一周期" : "第二周期") :
                    mins % 10080 == 0 ? (mins / 10080) + " 周" : mins % 1440 == 0 ? (mins / 1440) + " 天" :
                    mins % 60 == 0 ? (mins / 60) + " 小时" : mins + " 分钟";
                long seconds = Convert.ToInt64(Get(item, "resetsAt"));
                string reset = seconds > 0 && seconds <= 253402300799L ?
                    DateTimeOffset.FromUnixTimeSeconds(seconds).LocalDateTime.ToString("MM/dd HH:mm") + " 重置" : "重置时间未知";
                list.Add(new Interval { Title = title, Left = 100 - percent, Reset = reset });
            }
            return list;
        }

        public static async Task<Map> Reply(StreamReader reader, int id)
        {
            var json = new JavaScriptSerializer();
            while (true)
            {
                var line = await reader.ReadLineAsync().ConfigureAwait(false);
                if (line == null) throw new IOException("客户端已断开，请更新后重试。");
                var data = json.Deserialize<Map>(line);
                if (!Object.Equals(Get(data, "id"), id) || Get(data, "method") != null) continue;
                var result = Get(data, "result") as Map;
                if (result == null) throw new IOException("未能获取额度，请检查登录状态和网络。");
                return result;
            }
        }

        static async Task<List<Interval>> Query(Process proc)
        {
            var writer = proc.StandardInput;
            writer.WriteLine(@"{""id"":1,""method"":""initialize"",""params"":{""clientInfo"":{""name"":""duo"",""title"":""Duo"",""version"":""1.1.0""}}}");
            await Reply(proc.StandardOutput, 1).ConfigureAwait(false);
            writer.WriteLine(@"{""method"":""initialized""}");
            writer.WriteLine(@"{""method"":""account/read"",""id"":3,""params"":{""refreshToken"":false}}");
            var status = await Reply(proc.StandardOutput, 3).ConfigureAwait(false);
            if (Get(status, "account") == null)
                throw new LoginRequired();
            writer.WriteLine(@"{""method"":""account/rateLimits/read"",""id"":2}");
            return Parse(await Reply(proc.StandardOutput, 2).ConfigureAwait(false));
        }

        public static async Task<List<Interval>> Read(Profile profile, string app)
        {
            if (!Directory.Exists(profile.Home)) throw new LoginRequired();
            var info = new ProcessStartInfo(Path.Combine(app, "resources", "codex.exe"), "app-server");
            profile.Configure(info);
            info.CreateNoWindow = true;
            info.RedirectStandardInput = info.RedirectStandardOutput = info.RedirectStandardError = true;
            info.StandardOutputEncoding = Encoding.UTF8;
            using (var proc = Process.Start(info))
            {
                // 丢弃诊断输出，不记录服务返回的原始内容。
                proc.BeginErrorReadLine();
                try
                {
                    var task = Query(proc);
                    if (await Task.WhenAny(task, Task.Delay(20000)).ConfigureAwait(false) != task)
                        throw new TimeoutException();
                    return await task.ConfigureAwait(false);
                }
                finally
                {
                    try { proc.StandardInput.Close(); } catch (IOException) { }
                    // 只回收本次查询创建的子进程。
                    if (!proc.WaitForExit(1500)) proc.Kill();
                }
            }
        }
    }
}
