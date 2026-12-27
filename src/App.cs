using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;

[assembly: AssemblyTitle("双窗 · 账号助手")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyProduct("双窗")]

namespace Duo
{
    internal sealed class App
    {
        public readonly Profile[] Accounts = { new Profile(true), new Profile(false) };
        public readonly Window Window;
        public readonly Card[] Cards = new Card[2];
        readonly DispatcherTimer timer = new DispatcherTimer {Interval = TimeSpan.FromSeconds(6)};
        bool checking;
        public App()
        {
            using (var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))
                Window = (Window)XamlReader.Load(resource);
        }

        [STAThread]
        static void Main(string[] args)
        {
            try
            {
                if (args.Length == 2 && args[0] == "--open" && (args[1] == "main" || args[1] == "second"))
                {
                    new Profile(args[1] == "main").OpenDesktop();
                    return;
                }
                var app = new App();
                app.Window.Loaded += delegate
                {
                    app.Setup(false);
                    app.timer.Tick += delegate { app.Check(); };
                    app.Window.Activated += delegate { app.Check(); };
                    app.timer.Start();
                    app.Check();
                };
                new Application().Run(app.Window);
            }
            catch (Exception e) { MessageBox.Show(Error(e), "双窗"); }
        }

        public static string Error(Exception e)
        {
            if (e is TimeoutException) return "等待超时，请检查网络或重启客户端后重试。";
            if (e is UnauthorizedAccessException) return "没有访问权限，请检查本地目录权限。";
            if (e is IOException || e is ArgumentException) return e.Message;
            return "操作失败，请检查官方客户端和本机环境。";
        }

        public void Tip(string text) { ((TextBlock)Window.FindName("Tip")).Text = text; }

        public void Setup(bool sample)
        {
            for (int i = 0; i < 2; i++)
            {
                if (!sample)
                    try { Accounts[i].LoadLabel(); }
                    catch { Tip("无法读取自定义名称，已使用默认名称。"); }
                Cards[i] = new Card(this, Accounts[i], (ContentPresenter)Window.FindName(i == 0 ? "First" : "Second"));
            }
            var all = (Button)Window.FindName("RefreshAll");
            all.Click += async delegate
            {
                all.IsEnabled = false;
                try { await Task.WhenAll(Cards[0].Refresh(), Cards[1].Refresh()); }
                finally { all.IsEnabled = true; }
            };
            ((Button)Window.FindName("Help")).Click += delegate
            {
                MessageBox.Show(Window,
                    "主账号沿用原桌面客户端。备用账号使用独立目录，首次启动请在官方窗口登录第二个账号。每次使用前可通过头像核对身份。\n\n"
                    + "网页版会为每个账号打开独立的微软浏览器环境，需分别登录。桌面与网页不会同步登录状态。\n\n"
                    + "刷新会通过官方编程助手查询用量。重置时间使用本机时区，普通聊天额度不在此处显示。切换不会迁移聊天或接续另一个账号的任务。\n\n"
                    + "快捷方式直接打开对应桌面窗口。创建后请勿移动本程序。改名只修改面板里的本地备注。", "使用说明");
            };
        }

        public async void Check()
        {
            if (checking) return;
            checking = true;
            try
            {
                var state = await Task.Run(() => Profile.Windows(Accounts));
                foreach (var card in Cards) card.State(state.ContainsKey(card.Account.Id));
            }
            catch { foreach (var card in Cards) card.State(null); }
            finally { checking = false; }
        }
    }

    internal sealed class Card
    {
        readonly App app;
        public readonly Profile Account;
        readonly ContentPresenter view;
        readonly Brush accent, tint;
        static Brush ColorOf(string text) { return (Brush)new BrushConverter().ConvertFromString(text); }
        T Find<T>(string name) where T:class { return (T)view.ContentTemplate.FindName(name,view); }
        Button Btn(string name) { return Find<Button>(name); }
        TextBlock Txt(string name) { return Find<TextBlock>(name); }
        StackPanel Meter { get { return Find<StackPanel>("Meter"); } }

        public Card(App owner, Profile profile, ContentPresenter presenter)
        {
            app = owner;
            Account = profile;
            view = presenter;
            view.ApplyTemplate();
            accent = ColorOf(profile.Primary ? "#2859CB" : "#087569");
            tint = ColorOf(profile.Primary ? "#EAF0FF" : "#DEF5EF");
            Find<Border>("Badge").Background = tint;
            Txt("Number").Foreground = Btn("Launch").Background = accent;
            Txt("Number").Text = profile.Primary ? "01" : "02";
            Txt("Nickname").Text = profile.Name;
            Hint("点击「刷新额度」查看剩余用量和重置时间");
            Btn("Refresh").Click += async delegate { await Refresh(); };
            Btn("Launch").Click += async delegate
            {
                Btn("Launch").IsEnabled = false;
                try
                {
                    await Task.Run(() => Account.OpenDesktop());
                    app.Tip("已请求打开「" + Account.Name + "」，请在官方窗口核对账号。");
                    app.Check();
                }
                catch (Exception e) { app.Tip(App.Error(e)); }
                finally { Btn("Launch").IsEnabled = true; }
            };
            Btn("Web").Click += delegate
            {
                try { Account.OpenWeb(); app.Tip("已请求打开独立网页窗口，请核对登录账号。"); }
                catch (Exception e) { app.Tip(App.Error(e)); }
            };
            Btn("Link").Click += delegate
            {
                try
                {
                    Account.Shortcut(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
                    app.Tip("已在桌面创建快捷方式，双击即可打开对应账号。");
                }
                catch (Exception e) { app.Tip(App.Error(e)); }
            };
            Btn("Rename").Click += delegate { Rename(); };
        }

        void Rename()
        {
            var dialog = new Window { Owner = app.Window, Title = "修改本地名称", Width = 340, Height = 176,
                ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner, FontFamily = app.Window.FontFamily };
            var panel = new StackPanel { Margin = new Thickness(20) };
            var input = new TextBox { Text = Account.Name, MaxLength = 12, FontSize = 16, Padding = new Thickness(6) };
            var save = new Button { IsDefault = true, Content = "保存", Margin = new Thickness(0,14,0,0),
                                    Background = accent, Foreground = Brushes.White, Style = (Style)app.Window.Resources[typeof(Button)] };
            panel.Children.Add(input);
            panel.Children.Add(save);
            dialog.Content = panel;
            save.Click += delegate
            {
                try { Account.Rename(input.Text); Txt("Nickname").Text = Account.Name; dialog.Close(); }
                catch (Exception e) { MessageBox.Show(dialog, App.Error(e), "无法保存"); }
            };
            dialog.Loaded += delegate { input.Focus(); input.SelectAll(); };
            dialog.ShowDialog();
        }

        public void State(bool? active)
        {
            Txt("State").Text = active == true ? "●  窗口已打开" : active == false ? "未检测到窗口" : "窗口状态未知";
            Txt("State").Foreground = active == true ? accent : ColorOf("#607287");
            Btn("Launch").Content = active == true ? "切换到此窗口" : "打开桌面版";
        }

        void Hint(string tip)
        {
            Meter.Children.Clear();
            Meter.Children.Add(new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(16,22,16,22),
                Background = ColorOf("#F5F8FB"), Child = new TextBlock {Text = tip, FontSize = 13, TextWrapping = TextWrapping.Wrap,
                    TextAlignment = TextAlignment.Center, Foreground = ColorOf("#536B81") } });
            Txt("Updated").Text = "";
        }

        public void Show(List<Interval> limits, string time)
        {
            if (limits.Count == 0) { Hint("此账号未返回可显示的额度周期。"); return; }
            Txt("Updated").Text = time + " 更新";
            Meter.Children.Clear();
            foreach (var limit in limits)
            {
                var head = new DockPanel {Margin = new Thickness(0,8,0,6)};
                var reset = new TextBlock { Text = limit.Reset, FontSize = 12, Foreground = ColorOf("#607287"), VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(reset, Dock.Right);
                head.Children.Add(reset);
                head.Children.Add(new TextBlock { Text = limit.Title + "   " + limit.Left.ToString("0.#") + "%", FontWeight = FontWeights.SemiBold });
                Meter.Children.Add(head);
                var bar = new Grid();
                bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(limit.Left, GridUnitType.Star) });
                bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100-limit.Left, GridUnitType.Star) });
                bar.Children.Add(new Border { CornerRadius = new CornerRadius(4), Background = limit.Left <= 10 ? ColorOf("#CD5A27") : accent });
                Meter.Children.Add(new Border { Height = 8, CornerRadius = new CornerRadius(4), Background = tint, Child = bar, Margin = new Thickness(0,0,0,9) });
            }
        }

        public async Task Refresh()
        {
            var button = Btn("Refresh");
            if (!button.IsEnabled) return;
            button.IsEnabled = false;
            Hint("正在向官方客户端查询额度…");
            try
            {
                var limits = await Task.Run(() => Quota.Read(Account, Profile.AppFolder()));
                Show(limits, DateTime.Now.ToString("HH:mm"));
            }
            catch (Exception e) { Hint(App.Error(e)); }
            finally { button.IsEnabled = true; }
        }
    }
}
