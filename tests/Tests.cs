using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace Duo
{
    internal class Tests
    {
        static int count;
        static void Check(bool value, string name)
        {
            if (!value) throw new Exception(name);
            Console.WriteLine("通过  " + name);
            count++;
        }

        static Map Json(string text) { return new JavaScriptSerializer().Deserialize<Map>(text); }

        static void Preview()
        {
            var app = new App();
            var page = (FrameworkElement)app.Window.FindName("Page");
            app.Window.Content = null;
            page.Resources = app.Window.Resources;
            var panel = new System.Windows.Controls.Border {Background=app.Window.Background, Child=page};
            Size size = new Size(804,519);
            panel.Measure(size);
            panel.Arrange(new Rect(size));
            panel.UpdateLayout();
            app.Setup(true);
            for (int i = 0; i < 2; i++)
            {
                app.Cards[i].State(i == 0);
                app.Cards[i].Show(new System.Collections.Generic.List<Interval> {
                    new Interval {Title="5 小时", Left=i==0 ? 8 : 86, Reset="12/27 20:45 重置"},
                    new Interval {Title="1 周", Left=i==0 ? 46 : 95, Reset="12/30 09:00 重置"}
                }, "18:30");
            }
            panel.Measure(size);
            panel.Arrange(new Rect(size));
            panel.UpdateLayout();
            var render = new RenderTargetBitmap(804,519,96,96,PixelFormats.Pbgra32);
            render.Render(panel);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(render));
            using (var file = File.Create(@"dist\preview.png")) png.Save(file);
            Check(true, "界面渲染");
        }

        [STAThread]
        public static int Main(string[] args)
        {
            try
            {
                var a = new Profile(true);
                var b = new Profile(false);
                Check(a.Home != b.Home && a.Web != b.Web && b.Data != b.Home, "账号目录隔离");
                var info = new ProcessStartInfo();
                b.Configure(info);
                Check(info.EnvironmentVariables["CODEX_HOME"] == b.Home && info.EnvironmentVariables["CODEX_ELECTRON_USER_DATA_PATH"] == b.Data, "备用窗口隔离参数");
                a.Configure(info);
                Check(!info.EnvironmentVariables.ContainsKey("CODEX_ELECTRON_USER_DATA_PATH"), "还原主窗口参数");
                string command = "ChatGPT.exe --user-data-dir=\"" + b.Data + "\"";
                Check(b.Matches(command) && !a.Matches(command), "识别备用窗口");
                Check(a.Matches("ChatGPT.exe") && !b.Matches("ChatGPT.exe"), "识别主窗口");
                Check(!b.Matches(command + " --type=renderer") && !a.Matches("ChatGPT.exe --type=gpu-process"), "排除子进程");
                Check(!b.Matches(command.Replace("desktop", "desktop2")), "忽略相似路径");
                var data = Quota.Parse(Json(@"{""rateLimits"":{""primary"":{""usedPercent"":30}},""rateLimitsByLimitId"":{""codex"":{""primary"":{""usedPercent"":100,""windowDurationMins"":300,""resetsAt"":1730947200},""secondary"":{""usedPercent"":12.5,""windowDurationMins"":10080}}}}"));
                Check(data.Count == 2 && data[0].Left == 0 && data[1].Left == 87.5, "优先使用编程助手额度并换算剩余值");
                Check(data[0].Title == "5 小时" && data[1].Title == "1 周" && data[0].Reset.EndsWith("重置"), "周期与重置时间");
                Check(Quota.Parse(Json(@"{""rateLimits"":{""primary"":{""usedPercent"":0}}}"))[0].Left == 100, "兼容单周期");
                Check(Quota.Parse(Json(@"{""rateLimits"":{""primary"":{""usedPercent"":-5},""secondary"":null}}")).Count == 0, "缺失和异常数据");
                var stream = new MemoryStream(Encoding.UTF8.GetBytes("{\"method\":\"notice\"}\n{\"id\":2,\"result\":{}}\n"));
                Check(Quota.Reply(new StreamReader(stream),2).GetAwaiter().GetResult() != null,"跳过无关通知");
                var temp = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString()));
                try
                {
                    b.Shortcut(temp.FullName);
                    Check(temp.GetFiles("*.lnk").Length == 1, "创建快捷方式");
                    bool blocked = false;
                    try { b.Shortcut(temp.FullName); } catch (IOException) { blocked = true; }
                    Check(blocked, "保护同名快捷方式");
                }
                finally
                {
                    foreach (var f in temp.GetFiles("*.lnk")) f.Delete();
                    temp.Delete();
                }
                Preview();
                if (args.Length == 1 && args[0] == "--client")
                {
                    string folder = Profile.AppFolder();
                    Check(File.Exists(Path.Combine(folder, "resources", "codex.exe")), "已安装客户端");
                    Check(Profile.Windows(new[]{a,b}).ContainsKey("main"), "检测主窗口");
                    Check(Quota.Read(a,folder).GetAwaiter().GetResult().Count > 0, "本机真实额度查询");
                }
                Console.WriteLine("共通过 " + count + " 项");
                return 0;
            }
            catch (Exception e) { Console.WriteLine(e); return 1; }
        }
    }
}
