using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace FootballManagerApp
{
    internal static class Program
    {
        private static readonly string BaseDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FootballManagerApp");
        private static readonly string GameDir = Path.Combine(BaseDir, "app");
        private static readonly string LibDir = Path.Combine(BaseDir, "lib");

        private static Process server;
        private static string port = "5173";

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetDllDirectory(string path);

        [STAThread]
        private static void Main(string[] args)
        {
            bool selfTest = Array.IndexOf(args, "--selftest") >= 0;
            try
            {
                AppDomain.CurrentDomain.AssemblyResolve += ResolveWebView2;
                ExtractAll();
                SetDllDirectory(LibDir);

                if (selfTest)
                {
                    SelfTest();
                    return;
                }

                port = FindFreePort();
                StartServer();
                RunApp();
            }
            catch (Exception error)
            {
                File.WriteAllText(Path.Combine(BaseDir, "app-error.log"), error.ToString());
                if (!selfTest)
                {
                    MessageBox.Show(error.Message, "启动失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private static Assembly ResolveWebView2(object sender, ResolveEventArgs args)
        {
            string name = new AssemblyName(args.Name).Name;
            if (!name.StartsWith("Microsoft.Web.WebView2")) return null;
            string path = Path.Combine(LibDir, name + ".dll");
            return File.Exists(path) ? Assembly.LoadFrom(path) : null;
        }

        private static string Stamp()
        {
            return File.GetLastWriteTime(Application.ExecutablePath).Ticks.ToString();
        }

        private static void ExtractResource(string resource, string target)
        {
            using (Stream source = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
            {
                if (source == null) throw new Exception("缺少内置资源：" + resource);
                using (var file = File.Create(target)) source.CopyTo(file);
            }
        }

        private static void ExtractAll()
        {
            Directory.CreateDirectory(BaseDir);
            Directory.CreateDirectory(LibDir);

            string marker = Path.Combine(GameDir, ".extracted");
            string stamp = Stamp();
            if (!File.Exists(marker) || File.ReadAllText(marker) != stamp ||
                !File.Exists(Path.Combine(GameDir, "runtime", "node.exe")))
            {
                if (Directory.Exists(GameDir)) Directory.Delete(GameDir, true);
                Directory.CreateDirectory(GameDir);
                string zip = Path.Combine(BaseDir, "payload.zip");
                ExtractResource("payload.zip", zip);
                ZipFile.ExtractToDirectory(zip, GameDir);
                File.Delete(zip);
                File.WriteAllText(marker, stamp);
            }

            ExtractResource("Microsoft.Web.WebView2.Core.dll", Path.Combine(LibDir, "Microsoft.Web.WebView2.Core.dll"));
            ExtractResource("Microsoft.Web.WebView2.WinForms.dll", Path.Combine(LibDir, "Microsoft.Web.WebView2.WinForms.dll"));
            ExtractResource("WebView2Loader.dll", Path.Combine(LibDir, "WebView2Loader.dll"));
        }

        private static string FindFreePort()
        {
            for (int candidate = 5173; candidate < 5200; candidate++)
            {
                try
                {
                    var listener = new TcpListener(IPAddress.Loopback, candidate);
                    listener.Start();
                    listener.Stop();
                    return candidate.ToString();
                }
                catch { }
            }
            return "5173";
        }

        private static void StartServer()
        {
            if (server != null && !server.HasExited) return;
            var info = new ProcessStartInfo(Path.Combine(GameDir, "runtime", "node.exe"), "server.ts")
            {
                WorkingDirectory = GameDir,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            info.EnvironmentVariables["PORT"] = port;
            info.EnvironmentVariables["NO_OPEN"] = "1";
            server = Process.Start(info);
        }

        private static bool ServerReady()
        {
            try
            {
                using (var client = new WebClient { Proxy = null })
                {
                    client.DownloadString("http://127.0.0.1:" + port + "/");
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        private static void RunApp()
        {
            var form = new Form
            {
                Text = "五大联赛经理 2026-27",
                Width = 1360,
                Height = 900,
                StartPosition = FormStartPosition.CenterScreen,
                BackColor = Color.FromArgb(12, 18, 30),
            };
            try { form.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            var view = new WebView2 { Dock = DockStyle.Fill };
            form.Controls.Add(view);

            form.FormClosing += (s, e) => Shutdown();
            form.Shown += async (s, e) =>
            {
                string userData = Path.Combine(BaseDir, "webview");
                var env = await CoreWebView2Environment.CreateAsync(null, userData);
                await view.EnsureCoreWebView2Async(env);
                view.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
                view.CoreWebView2.Settings.IsStatusBarEnabled = false;

                var timer = new System.Windows.Forms.Timer { Interval = 300 };
                timer.Tick += (ts, te) =>
                {
                    if (ServerReady())
                    {
                        timer.Stop();
                        view.CoreWebView2.Navigate("http://127.0.0.1:" + port + "/");
                    }
                };
                timer.Start();
            };

            Application.Run(form);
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
            port = "5198";
            StartServer();
            string result = "FAIL";
            for (int i = 0; i < 40; i++)
            {
                if (ServerReady()) { result = "OK"; break; }
                Thread.Sleep(250);
            }
            File.WriteAllText(Path.Combine(BaseDir, "selftest.log"), result);
            Shutdown();
        }
    }
}
