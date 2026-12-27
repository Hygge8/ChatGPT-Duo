using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Duo
{
    internal sealed class Profile
    {
        public static readonly string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ChatGPT-Duo");
        public readonly bool Primary;
        public readonly string Id, Home, Data, Web, Label, HiddenFile;
        public string Name;
        public bool Hidden { get { return !Primary && File.Exists(HiddenFile); } }

        public Profile(bool primary) : this(primary ? "main" : "second", Root) { }

        public static bool Additional(string id)
        {
            return id != null && Regex.IsMatch(id, @"\Ap[a-f0-9]{32}\z");
        }

        public Profile(string id, string root)
        {
            if (id != "main" && id != "second" && !Additional(id))
                throw new ArgumentException("未知的账号标识。");
            Primary = id == "main";
            Id = id;
            string folder = Path.Combine(root, Id);
            string home = Environment.GetEnvironmentVariable("CODEX_HOME", EnvironmentVariableTarget.User)
                ?? Environment.GetEnvironmentVariable("CODEX_HOME", EnvironmentVariableTarget.Machine);
            string original = String.IsNullOrWhiteSpace(home) ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex") : Path.GetFullPath(home);
            if (original.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase))
                throw new IOException("编程助手主目录与独立账号目录冲突，请检查系统设置。");
            Home = Primary ? original : Path.Combine(folder, "codex");
            Data = Primary ? null : Path.Combine(folder, "desktop");
            Web = Path.Combine(folder, "web");
            Label = Path.Combine(folder, "label.bin");
            HiddenFile = Path.Combine(folder, "hidden");
            Name = Primary ? "主账号" : id == "second" ? "备用账号" : "账号 " + id.Substring(1,6);
        }

        public static List<Profile> Discover(string root)
        {
            var list = new List<Profile> { new Profile("main",root), new Profile("second",root) };
            if (!Directory.Exists(root)) return list;
            var dirs = new DirectoryInfo(root).GetDirectories("p*");
            Array.Sort(dirs, (a,b) => a.CreationTimeUtc.CompareTo(b.CreationTimeUtc));
            foreach (var dir in dirs)
            {
                if (!Additional(dir.Name) || (dir.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                var item = new Profile(dir.Name,root);
                if (File.Exists(item.Label) || Directory.Exists(item.Home) || Directory.Exists(item.Web))
                    list.Add(item);
            }
            return list;
        }

        public static Profile Create(string name, string root)
        {
            var item = new Profile("p" + Guid.NewGuid().ToString("N"),root);
            item.Rename(name);
            return item;
        }

        public void Hide(bool value)
        {
            if (Primary) throw new InvalidOperationException();
            Directory.CreateDirectory(Path.GetDirectoryName(Label));
            if (value) File.WriteAllText(HiddenFile, "");
            else File.Delete(HiddenFile);
        }

        public void LoadLabel()
        {
            if (File.Exists(Label))
                Name = Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(Label), null, DataProtectionScope.CurrentUser));
        }

        public void Rename(string value)
        {
            value = value.Trim();
            if (value.Length < 1 || value.Length > 24 || Regex.IsMatch(value, @"[\p{C}]"))
                throw new ArgumentException("请填写 1 到 24 个常用字符。");
            Directory.CreateDirectory(Path.GetDirectoryName(Label));
            File.WriteAllBytes(Label, ProtectedData.Protect(Encoding.UTF8.GetBytes(value), null, DataProtectionScope.CurrentUser));
            Name = value;
        }

        public void Configure(ProcessStartInfo start)
        {
            start.UseShellExecute = false;
            start.WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            start.EnvironmentVariables["CODEX_HOME"] = Home;
            start.EnvironmentVariables.Remove("CODEX_ELECTRON_USER_DATA_PATH");
            foreach (string key in new[] { "OPENAI_API_KEY", "CODEX_API_KEY", "CODEX_ACCESS_TOKEN", "CODEX_THREAD_ID" })
                start.EnvironmentVariables.Remove(key);
            if (!Primary) start.EnvironmentVariables["CODEX_ELECTRON_USER_DATA_PATH"] = Data;
        }

        public bool Matches(string command)
        {
            if (String.IsNullOrWhiteSpace(command) || Regex.IsMatch(command, @"(?i)(^|\s)--type=")) return false;
            if (Primary) return command.IndexOf("--user-data-dir", StringComparison.OrdinalIgnoreCase) < 0;
            var match = Regex.Match(command, @"(?i)(?:^|\s)""?--user-data-dir(?:=|\s+)""?([^""]+?)(?:""|$|\s+--)");
            return match.Success && String.Equals(match.Groups[1].Value.TrimEnd('\\',' '), Data, StringComparison.OrdinalIgnoreCase);
        }

        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr handle);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr handle);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr handle, int mode);

        public static Dictionary<string, IntPtr> Windows(Profile[] accounts)
        {
            var found = new Dictionary<string, IntPtr>();
            using (var search = new ManagementObjectSearcher("SELECT ProcessId,CommandLine FROM Win32_Process WHERE Name='ChatGPT.exe'"))
            using (var items = search.Get())
            foreach (ManagementObject item in items)
            using (item)
            {
                foreach (var profile in accounts)
                {
                    if (!profile.Matches(item["CommandLine"] as string)) continue;
                    try
                    {
                        using (var proc = Process.GetProcessById(Convert.ToInt32(item["ProcessId"])))
                        {
                            IntPtr window = proc.MainWindowHandle;
                            if (window != IntPtr.Zero) found[profile.Id] = window;
                        }
                    }
                    catch (ArgumentException) { }
                    catch (InvalidOperationException) { }
                }
            }
            return found;
        }

        public static string AppFolder()
        {
            // 向系统查询当前用户安装的官方应用。
            var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                "-NoProfile -NonInteractive -Command \"[Console]::OutputEncoding = [Text.Encoding]::UTF8; (Get-AppxPackage -Name OpenAI.Codex).InstallLocation\"");
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.RedirectStandardOutput = true;
            info.StandardOutputEncoding = Encoding.UTF8;
            using (var proc = Process.Start(info))
            {
                var line = proc.StandardOutput.ReadToEndAsync();
                if (!proc.WaitForExit(10000)) { proc.Kill(); throw new TimeoutException(); }
                string install = line.Result.Trim();
                if (Path.IsPathRooted(install) && File.Exists(Path.Combine(install, "app", "ChatGPT.exe")))
                    return Path.Combine(install, "app");
            }
            throw new FileNotFoundException("未发现整合版桌面客户端，请先从微软商店安装并启动一次。");
        }

        public void OpenDesktop()
        {
            IntPtr handle;
            try
            {
                if (Windows(new[]{this}).TryGetValue(Id, out handle))
                {
                    if (IsIconic(handle)) ShowWindowAsync(handle, 9);
                    if (SetForegroundWindow(handle)) return;
                }
            }
            catch (ManagementException) { }
            var info = new ProcessStartInfo(Path.Combine(AppFolder(), "ChatGPT.exe"));
            Configure(info);
            if (!Primary)
            {
                Directory.CreateDirectory(Home);
                Directory.CreateDirectory(Data);
                info.Arguments = "--user-data-dir=\"" + Data + "\"";
            }
            Process.Start(info).Dispose();
        }

        public void OpenWeb()
        {
            foreach (string folder in new[]{Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                                             Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)})
            {
                string edge = Path.Combine(folder, @"Microsoft\Edge\Application\msedge.exe");
                if (!File.Exists(edge)) continue;
                Directory.CreateDirectory(Web);
                var info = new ProcessStartInfo(edge, "--user-data-dir=\"" + Web + "\" --no-first-run --app=https://chatgpt.com/");
                info.UseShellExecute = false;
                Process.Start(info).Dispose();
                return;
            }
            throw new FileNotFoundException("未找到微软浏览器，请安装后再打开网页版。");
        }

        public void Shortcut(string desktop)
        {
            string target = System.Reflection.Assembly.GetExecutingAssembly().Location;
            string title = Primary ? "主账号" : Id == "second" ? "备用账号" :
                String.Join("_",Name.Split(Path.GetInvalidFileNameChars())) + " · " + Id.Substring(1,6);
            string file = Path.Combine(desktop, "双窗 · " + title + ".lnk");
            if (File.Exists(file)) throw new IOException("桌面已存在同名快捷方式。如需重建，请先移走旧快捷方式。");
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic link = shell.CreateShortcut(file);
            link.TargetPath = target;
            link.WorkingDirectory = Path.GetDirectoryName(target);
            link.Arguments = "--open " + Id;
            link.Description = "打开或切换桌面窗口";
            link.Save();
        }
    }
}
