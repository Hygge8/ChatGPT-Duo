using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;

[assembly: AssemblyTitle("双窗 · 账号助手")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyProduct("双窗")]

namespace Duo
{
    internal sealed class App
    {
        public readonly List<Card> Cards = new List<Card>();
        public readonly Window Window;
        public readonly SemaphoreSlim Slots = new SemaphoreSlim(2);
        TextBox Search { get { return (TextBox)Window.FindName("Search"); } }
        CheckBox Archived { get { return (CheckBox)Window.FindName("Archived"); } }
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
                if (args.Length == 2 && args[0] == "--open")
                {
                    var selected = Profile.Discover(Profile.Root).FirstOrDefault(p => p.Id == args[1]);
                    if (selected == null) throw new ArgumentException("账号不存在，请重新创建快捷方式。");
                    selected.OpenDesktop();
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
            var profiles = sample ? new List<Profile> { new Profile(true), new Profile(false) } : Profile.Discover(Profile.Root);
            foreach (var p in profiles)
            {
                if (!sample)
                    try { p.LoadLabel(); }
                    catch { Tip("无法读取自定义名称，已使用默认名称。"); }
                AddRow(p, !sample && p.Hidden);
            }
            Search.TextChanged += delegate { Filter(); };
            Archived.Click += delegate { Filter(); };
            Filter();
            ((Button)Window.FindName("Add")).Click += delegate { Edit(null); };
            var all = (Button)Window.FindName("RefreshAll");
            all.Click += async delegate
            {
                all.IsEnabled = false;
                try
                {
                    var rows = Cards.Where(c => !c.Hidden).ToArray();
                    await Task.WhenAll(rows.Select(c => c.Refresh()));
                    Tip("已检查 " + rows.Length + " 个账号，请查看各行的登录状态和额度。已收起的账号不会自动查询。");
                }
                finally { all.IsEnabled = true; }
            };
            ((Button)Window.FindName("Help")).Click += delegate
            {
                MessageBox.Show(Window,
                    "点击「添加账号」填写本地备注，保存后打开该行的桌面版，在官方窗口登录。主账号沿用原客户端，其他账号分别保存桌面与网页数据，首次需各自登录。\n\n"
                    + "关窗口和收起账号都不会清空数据。勾选「显示已收起」可恢复。收起不会关闭已打开的窗口，也不会停用快捷方式。\n\n"
                    + "刷新时检查桌面登录并查询编程助手额度，显示本地重置时间。窗口打开不代表已经登录。会话失效或要求验证时请重新登录。\n\n"
                    + "改名只影响列表。为新增账号创建快捷方式时，桌面会显示当时的备注，请避免使用敏感信息。", "使用说明");
            };
        }

        public void AddRow(Profile profile, bool hidden)
        {
            var presenter = new ContentPresenter { Content = profile.Id, ContentTemplate = (DataTemplate)Window.Resources["Card"] };
            ((StackPanel)Window.FindName("Rows")).Children.Add(presenter);
            Cards.Add(new Card(this, profile, presenter, Cards.Count + 1, hidden));
        }

        public void Filter()
        {
            string text = Search.Text.Trim();
            ((TextBlock)Window.FindName("Placeholder")).Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
            int visible = 0;
            foreach (var card in Cards)
                if (card.Filter(text, Archived.IsChecked == true)) visible++;
            ((TextBlock)Window.FindName("Summary")).Text = "账号列表  " + visible + " / " + Cards.Count;
            ((TextBlock)Window.FindName("Empty")).Visibility = visible == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        public void Edit(Card card)
        {
            bool adding = card == null;
            var dialog = new Window { Owner = Window, Title = adding ? "添加账号" : "修改本地名称", Width = 380, Height = 224,
                ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner, FontFamily = Window.FontFamily };
            var panel = new StackPanel { Margin = new Thickness(20) };
            panel.Children.Add(new TextBlock {Text = "账号备注（仅保存在本机，请勿填写密码）", Margin = new Thickness(0,0,0,10)});
            var input = new TextBox { Text = adding ? "" : card.Account.Name, MaxLength = 24, FontSize = 16, Padding = new Thickness(6) };
            var save = new Button { IsDefault = true, Content = adding ? "添加到列表" : "保存", Margin = new Thickness(0,14,0,0),
                                    Background = Brushes.RoyalBlue, Foreground = Brushes.White, Style = (Style)Window.Resources[typeof(Button)] };
            panel.Children.Add(input);
            panel.Children.Add(save);
            dialog.Content = panel;
            save.Click += delegate
            {
                try
                {
                    if (Cards.Any(c => c != card && String.Equals(c.Account.Name,input.Text.Trim(),StringComparison.OrdinalIgnoreCase)))
                        throw new ArgumentException("此名称已被使用，请检查已收起的账号或使用其他名称。");
                    if (adding)
                    {
                        AddRow(Profile.Create(input.Text,Profile.Root),false);
                        Search.Clear();
                        Tip("已添加。点击新账号的「打开桌面版」，在官方窗口完成首次登录。");
                        ((ScrollViewer)Window.FindName("Scroll")).ScrollToEnd();
                    }
                    else card.Rename(input.Text);
                    Filter();
                    dialog.Close();
                    Check();
                }
                catch (Exception e) { MessageBox.Show(dialog, Error(e), "无法保存"); }
            };
            dialog.Loaded += delegate { input.Focus(); input.SelectAll(); };
            dialog.ShowDialog();
        }

        public async void Check()
        {
            if (checking) return;
            checking = true;
            try
            {
                var snapshot = Cards.ToArray();
                var state = await Task.Run(() => Profile.Windows(snapshot.Select(c => c.Account).ToArray()));
                foreach (var card in snapshot) card.State(state.ContainsKey(card.Account.Id));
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

        public bool Hidden {get; private set;}
        public Card(App owner, Profile profile, ContentPresenter presenter, int number, bool hidden)
        {
            app = owner;
            Account = profile;
            view = presenter;
            view.ApplyTemplate();
            accent = ColorOf(profile.Primary ? "#2859CB" : "#087569");
            tint = ColorOf(profile.Primary ? "#EAF0FF" : "#DEF5EF");
            Find<Border>("Badge").Background = tint;
            Txt("Number").Foreground = Btn("Launch").Background = accent;
            Txt("Number").Text = number.ToString("00");
            Hidden = hidden;
            Txt("Nickname").Text = profile.Name;
            Txt("Nickname").ToolTip = profile.Name;
            Hint("刷新后显示剩余用量和重置时间");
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
            Btn("Rename").Click += delegate { app.Edit(this); };
            Btn("Hide").Visibility = profile.Primary ? Visibility.Collapsed : Visibility.Visible;
            Btn("Hide").Click += delegate
            {
                try
                {
                    profile.Hide(!Hidden);
                    Hidden = !Hidden;
                    app.Filter();
                    app.Tip(Hidden ? "已收起，登录数据仍保留。勾选「显示已收起」可恢复。" : "已恢复账号。");
                }
                catch (Exception e) { app.Tip(App.Error(e)); }
            };
        }

        public bool Filter(string text, bool archived)
        {
            Btn("Hide").Content = Hidden ? "恢复账号" : "收起账号";
            view.Opacity = Hidden ? .7 : 1;
            bool show = (!Hidden || archived) && Account.Name.IndexOf(text,StringComparison.OrdinalIgnoreCase) >= 0;
            view.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            return show;
        }

        public void Rename(string value)
        {
            Account.Rename(value);
            Txt("Nickname").Text = Account.Name;
            Txt("Nickname").ToolTip = Account.Name;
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
            Meter.Children.Add(new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(10,12,10,12),
                Background = ColorOf("#F5F8FB"), Child = new TextBlock {Text = tip, FontSize = 13, TextWrapping = TextWrapping.Wrap,
                    TextAlignment = TextAlignment.Center, Foreground = ColorOf("#536B81") } });

        }

        public void Show(List<Interval> limits, string time)
        {
            Txt("Login").Text = "已登录 · " + time + " 检查";
            Txt("Login").Foreground = ColorOf("#087569");
            if (limits.Count == 0) { Hint("此账号未返回可显示的额度周期。"); return; }

            Meter.Children.Clear();
            foreach (var limit in limits)
            {
                var head = new DockPanel {Margin = new Thickness(0,2,0,3)};
                var reset = new TextBlock { Text = limit.Reset, FontSize = 12, Foreground = ColorOf("#607287"), VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(reset, Dock.Right);
                head.Children.Add(reset);
                head.Children.Add(new TextBlock { Text = limit.Title + "   " + limit.Left.ToString("0.#") + "%", FontWeight = FontWeights.SemiBold });
                Meter.Children.Add(head);
                var bar = new Grid();
                bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(limit.Left, GridUnitType.Star) });
                bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100-limit.Left, GridUnitType.Star) });
                bar.Children.Add(new Border { CornerRadius = new CornerRadius(4), Background = limit.Left <= 10 ? ColorOf("#CD5A27") : accent });
                Meter.Children.Add(new Border { Height = 6, CornerRadius = new CornerRadius(4), Background = tint, Child = bar, Margin = new Thickness(0,0,0,5) });
            }
        }

        public async Task Refresh()
        {
            var button = Btn("Refresh");
            if (!button.IsEnabled) return;
            button.IsEnabled = false;
            Txt("Login").Text = "等待检查";
            Hint("正在查询额度…");
            await app.Slots.WaitAsync();
            try
            {
                Txt("Login").Text = "正在检查";
                if (!Directory.Exists(Account.Home)) throw new LoginRequired();
                var limits = await Task.Run(() => Quota.Read(Account, Profile.AppFolder()));
                Show(limits, DateTime.Now.ToString("HH:mm"));
            }
            catch (Exception e)
            {
                Txt("Login").Text = e is LoginRequired ? "待登录" : "登录状态未知";
                Txt("Login").Foreground = ColorOf("#995022");
                Hint(App.Error(e));
            }
            finally { app.Slots.Release(); button.IsEnabled = true; }
        }
    }
}
