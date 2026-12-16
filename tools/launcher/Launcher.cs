using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace FootballManager
{
    internal static class Program
    {
        private static readonly string BaseDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FootballManager2026");
        private static readonly string GameDir = Path.Combine(BaseDir, "app");

        private static Process server;
        private static NotifyIcon tray;
        private static string Port = "5173";

        [STAThread]
        private static void Main(string[] args)
        {
            bool selfTest = Array.IndexOf(args, "--selftest") >= 0;
            try
            {
                ExtractIfNeeded();
                if (selfTest)
                {
                    SelfTest();
                    return;
                }
                Port = FindFreePort();
                StartServer(openWindow: true);
                RunWindow();
            }
            catch (Exception error)
            {
                File.WriteAllText(Path.Combine(BaseDir, "launcher-error.log"), error.ToString());
                if (!selfTest)
                {
                    MessageBox.Show(error.Message, "启动失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private static string MarkerFile()
        {
            return Path.Combine(GameDir, ".extracted");
        }

        private static string FindFreePort()
        {
            for (int port = 5173; port < 5200; port++)
            {
                try
                {
                    var listener = new TcpListener(IPAddress.Loopback, port);
                    listener.Start();
                    listener.Stop();
                    return port.ToString();
                }
                catch { }
            }
            return "5173";
        }

        private static void ExtractIfNeeded()
        {
            Directory.CreateDirectory(BaseDir);
            string stamp = File.GetLastWriteTime(Application.ExecutablePath).Ticks.ToString();
            if (File.Exists(MarkerFile()) && File.ReadAllText(MarkerFile()) == stamp &&
                File.Exists(Path.Combine(GameDir, "runtime", "node.exe")))
            {
                return;
            }

            if (Directory.Exists(GameDir)) Directory.Delete(GameDir, true);
            Directory.CreateDirectory(GameDir);

            using (Stream payload = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip"))
            {
                if (payload == null) throw new Exception("安装包损坏：缺少 payload.zip");
                string zipPath = Path.Combine(BaseDir, "payload.zip");
                using (var file = File.Create(zipPath)) payload.CopyTo(file);
                ZipFile.ExtractToDirectory(zipPath, GameDir);
                File.Delete(zipPath);
            }
            File.WriteAllText(MarkerFile(), stamp);
        }

        private static void StartServer(bool openWindow)
        {
            if (server != null && !server.HasExited) return;

            string node = Path.Combine(GameDir, "runtime", "node.exe");
            var info = new ProcessStartInfo(node, "server.ts")
            {
                WorkingDirectory = GameDir,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            info.EnvironmentVariables["APP"] = openWindow ? "1" : "0";
            info.EnvironmentVariables["NO_OPEN"] = openWindow ? "0" : "1";
            info.EnvironmentVariables["PORT"] = Port;
            server = Process.Start(info);
            Thread.Sleep(1500);
        }

        private static void RunWindow()
        {
            var form = new Form
            {
                Text = "五大联赛经理 2026-27",
                Width = 460,
                Height = 210,
                StartPosition = FormStartPosition.CenterScreen,
                FormBorderStyle = FormBorderStyle.FixedSingle,
                MaximizeBox = false,
                BackColor = Color.FromArgb(12, 18, 30),
                ForeColor = Color.White,
                Icon = LoadIcon(),
            };

            var label = new Label
            {
                Text = "游戏已在应用窗口中打开。\n关闭这个窗口会结束游戏（存档保留）。",
                AutoSize = false,
                Width = 420,
                Height = 70,
                Left = 18,
                Top = 18,
                ForeColor = Color.FromArgb(210, 220, 235),
            };

            var open = new Button
            {
                Text = "打开游戏窗口",
                Left = 18,
                Top = 100,
                Width = 130,
                Height = 34,
            };
            open.Click += (s, e) =>
            {
                StartServer(openWindow: false);
                OpenAppWindow();
            };

            var quit = new Button
            {
                Text = "退出游戏",
                Left = 160,
                Top = 100,
                Width = 110,
                Height = 34,
            };
            quit.Click += (s, e) => { Shutdown(); form.Close(); };

            form.Controls.Add(label);
            form.Controls.Add(open);
            form.Controls.Add(quit);

            tray = new NotifyIcon
            {
                Icon = LoadIcon(),
                Text = "五大联赛经理 2026-27",
                Visible = true,
            };
            var menu = new ContextMenuStrip();
            menu.Items.Add("打开游戏窗口", null, (s, e) => OpenAppWindow());
            menu.Items.Add("退出", null, (s, e) => { Shutdown(); form.Close(); });
            tray.ContextMenuStrip = menu;
            tray.DoubleClick += (s, e) => { form.Show(); form.WindowState = FormWindowState.Normal; };

            form.FormClosing += (s, e) => Shutdown();
            Application.Run(form);
            if (tray != null) tray.Visible = false;
        }

        private static Icon LoadIcon()
        {
            try
            {
                return Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch
            {
                return SystemIcons.Application;
            }
        }

        private static void OpenAppWindow()
        {
            string port = Port;
            string[] browsers = new[]
            {
                @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
                @"C:\Program Files\Microsoft\Edge\Application\msedge.exe",
                @"C:\Program Files\Google\Chrome\Application\chrome.exe",
                @"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe",
            };
            foreach (string browser in browsers)
            {
                if (!File.Exists(browser)) continue;
                Process.Start(new ProcessStartInfo(browser,
                    "--app=http://localhost:" + port + " --window-size=1280,860")
                { UseShellExecute = false });
                return;
            }
            Process.Start("http://localhost:" + port);
        }

        private static void Shutdown()
        {
            try
            {
                if (server != null && !server.HasExited)
                {
                    server.Kill();
                    server.WaitForExit(3000);
                }
            }
            catch { }
            server = null;
        }

        private static void SelfTest()
        {
            Port = "5199";
            StartServer(openWindow: false);
            string result = "FAIL";
            for (int i = 0; i < 20; i++)
            {
                try
                {
                    using (var client = new WebClient())
                    {
                        string body = client.DownloadString("http://127.0.0.1:" + Port + "/");
                        if (body.Contains("app")) { result = "OK"; break; }
                    }
                }
                catch { Thread.Sleep(250); }
            }
            File.WriteAllText(Path.Combine(BaseDir, "selftest.log"), result);
            Shutdown();
        }
    }
}
