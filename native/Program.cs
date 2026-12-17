using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FiveLeagues
{
    internal static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        private static void Main(string[] args)
        {
            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (args.Length > 0 && args[0] == "--balance")
            {
                string outFile = args.Length > 1 ? args[1] : Path.Combine(Environment.CurrentDirectory, "balance.csv");
                SelfTest.BalanceReport(outFile);
                return;
            }
            if (args.Length > 0 && args[0] == "--decisions")
            {
                string outFile = args.Length > 1 ? args[1] : Path.Combine(Environment.CurrentDirectory, "decisions.csv");
                SelfTest.DecisionReport(outFile, 20);
                return;
            }
            if (args.Length > 0 && args[0] == "--goals")
            {
                string outFile = args.Length > 1 ? args[1] : Path.Combine(Environment.CurrentDirectory, "goals.csv");
                SelfTest.GoalReport(outFile, 300);
                return;
            }
            if (args.Length > 0 && args[0] == "--relations")
            {
                string outFile = args.Length > 1 ? args[1] : Path.Combine(Environment.CurrentDirectory, "relations.csv");
                SelfTest.RelationsReport(outFile);
                return;
            }
            if (args.Length > 0 && args[0] == "--life")
            {
                string outFile = args.Length > 1 ? args[1] : Path.Combine(Environment.CurrentDirectory, "life.txt");
                SelfTest.LifeReport(outFile);
                return;
            }
            bool selfTest = args.Length > 0 && args[0] == "--selftest";
            if (args.Length > 0 && args[0] == "--calendar")
            {
                string report = args.Length > 1 ? args[1] : Path.Combine(Environment.CurrentDirectory, "calendar.txt");
                SelfTest.CalendarReport(report);
                return;
            }
            if (selfTest)
            {
                string output = args.Length > 1 ? args[1] : Path.Combine(Environment.CurrentDirectory, "native", "build", "shots");
                Directory.CreateDirectory(output);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += delegate(object sender, System.Threading.ThreadExceptionEventArgs e)
                {
                    File.WriteAllText(Path.Combine(output, "crash.log"), e.Exception.ToString());
                    Environment.Exit(1);
                };
                AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
                {
                    try { File.WriteAllText(Path.Combine(output, "domain-crash.log"), e.ExceptionObject.ToString()); }
                    catch { }
                    Environment.Exit(1);
                };
                try
                {
                    SelfTest.Run(output);
                }
                catch (Exception error)
                {
                    try { File.WriteAllText(Path.Combine(output, "fatal.log"), error.ToString()); }
                    catch { }
                    Environment.Exit(1);
                }
                // 自测会创建一批 WinForms 窗体，必须显式退出，否则进程会变成僵尸占住 exe。
                Environment.Exit(0);
                return;
            }

            try
            {
                AppSettings.Load();
                DataLocation.Initialize();
                if (!string.IsNullOrEmpty(DataLocation.FallbackReason))
                {
                    MessageBox.Show("数据目录提示：\n\n" + DataLocation.FallbackReason +
                        "\n\n当前使用：" + Storage.BaseRoot +
                        "\n可在「设置 → 数据位置」中手动迁移。", "五大联赛经理",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
            catch
            {
                // 数据目录初始化失败时退回本机用户目录，避免游戏完全打不开。
                AppSettings.ResetDataLocationPreference();
                Storage.BaseRoot = Storage.BootRoot;
                Storage.Root = Storage.BootRoot;
                AccountStore.Root = Storage.BootRoot;
            }
            try
            {
                while (true)
                {
                    Account account = LoginForm.ShowLogin();
                    if (account == null) break;
                    if (account.Username == "游客" && string.IsNullOrEmpty(account.Hash)) Storage.SetGuest();
                    else Storage.SetAccount(account.Username);

                    World world = Data.LoadWorld();
                    SaveGame save = Storage.Load();
                    if (save != null) ClubEngine.ApplyWorld(world, save);

                    using (MainForm form = new MainForm(world, save, account.Username))
                    {
                        Application.Run(form);
                        if (!form.SwitchAccountRequested) break;
                    }
                }
            }
            catch (Exception error)
            {
                string root = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "FiveLeaguesManager");
                try
                {
                    Directory.CreateDirectory(root);
                    File.WriteAllText(Path.Combine(root, "error.log"), error.ToString());
                }
                catch { }
                MessageBox.Show("启动失败：\n\n" + error.Message, "五大联赛经理",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
