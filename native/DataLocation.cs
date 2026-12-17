using System;
using System.IO;

namespace FiveLeagues
{
    /// <summary>
    /// 数据根目录解析：用户目录 / 程序目录（便携）/ 自定义目录。
    /// 启动时按 settings.json 决定当前根目录；目标目录为空而旧目录有数据时自动复制。
    /// 只复制账号和存档，settings.json 永远留在用户目录，避免把“数据放哪”的配置一起搬走。
    /// </summary>
    public static class DataLocation
    {
        public const int Auto = 0;
        public const int User = 1;
        public const int Program = 2;
        public const int Custom = 3;

        public static readonly string[] ModeNames = { "自动", "用户目录", "程序目录", "自定义目录" };

        /// <summary>当前实际生效的模式（1=用户 / 2=程序 / 3=自定义）。</summary>
        public static int ActiveMode = User;
        public static bool PortableDetected;
        public static string FallbackReason = "";

        public static string UserRoot { get { return Storage.BootRoot; } }

        public static string ProgramRoot
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "saves"); }
        }

        public static string PortableFlagPath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "portable.flag"); }
        }

        public static bool HasPortableMarker()
        {
            try { return Directory.Exists(ProgramRoot) || File.Exists(PortableFlagPath); }
            catch { return false; }
        }

        public static string NormalizeRoot(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            try { return Path.GetFullPath(path.Trim()); }
            catch { return path.Trim(); }
        }

        public static bool SamePath(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            try
            {
                string pa = Path.GetFullPath(a).TrimEnd('\\', '/');
                string pb = Path.GetFullPath(b).TrimEnd('\\', '/');
                return string.Equals(pa, pb, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return string.Equals((a ?? "").TrimEnd('\\', '/'), (b ?? "").TrimEnd('\\', '/'),
                    StringComparison.OrdinalIgnoreCase);
            }
        }

        public static bool IsWritable(string root, out string error)
        {
            error = "";
            if (string.IsNullOrEmpty(root)) { error = "路径为空"; return false; }
            try
            {
                Directory.CreateDirectory(root);
                string probe = Path.Combine(root, ".write-test-" + Guid.NewGuid().ToString("N"));
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                return true;
            }
            catch (Exception exception)
            {
                error = exception.Message;
                return false;
            }
        }

        public static string TargetRoot(int mode, string customRoot)
        {
            if (mode == Program) return ProgramRoot;
            if (mode == Custom) return NormalizeRoot(customRoot);
            return UserRoot;
        }

        /// <summary>
        /// 纯路径解析，方便自测传入临时目录。返回解析出的根目录，并给出实际模式与回退原因。
        /// </summary>
        public static string ResolveRoot(int requestedMode, string customRoot, string userRoot, string programRoot,
            bool portableMarker, out int activeMode, out bool fallback, out string reason)
        {
            fallback = false;
            reason = "";
            int effective = requestedMode < Auto || requestedMode > Custom ? Auto : requestedMode;
            if (effective == Auto) effective = portableMarker ? Program : User;

            string target = userRoot;
            if (effective == Program) target = programRoot;
            else if (effective == Custom) target = NormalizeRoot(customRoot);

            string error = "";
            if (string.IsNullOrWhiteSpace(target) || !IsWritable(target, out error))
            {
                fallback = true;
                activeMode = User;
                if (effective == Custom)
                    reason = "自定义目录不可用，已回退到用户目录" + (string.IsNullOrEmpty(error) ? "" : "：" + error);
                else if (effective == Program)
                    reason = "程序目录不可写，已回退到用户目录" + (string.IsNullOrEmpty(error) ? "" : "：" + error);
                else
                    reason = "用户目录不可写" + (string.IsNullOrEmpty(error) ? "" : "：" + error);
                return userRoot;
            }

            activeMode = effective;
            return target;
        }

        public static bool HasData(string root)
        {
            if (string.IsNullOrEmpty(root)) return false;
            try
            {
                if (!Directory.Exists(root)) return false;
                if (File.Exists(Path.Combine(root, "accounts.json"))) return true;
                if (File.Exists(Path.Combine(root, "career.json"))) return true;
                string users = Path.Combine(root, "users");
                if (Directory.Exists(users))
                {
                    foreach (string file in Directory.GetFiles(users, "*", SearchOption.AllDirectories))
                    {
                        if (file.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) continue;
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        /// <summary>把账号、账号存档和旧版游客存档复制到目标目录；不复制 settings.json。</summary>
        public static bool CopyData(string source, string target, out string error)
        {
            error = "";
            try
            {
                if (string.IsNullOrEmpty(source) || !Directory.Exists(source))
                {
                    error = "源数据目录不存在：" + source;
                    return false;
                }
                if (string.IsNullOrEmpty(target))
                {
                    error = "目标数据目录为空";
                    return false;
                }
                if (SamePath(source, target)) return true;
                Directory.CreateDirectory(target);
                string normalizedTarget = NormalizeRoot(target);

                foreach (string file in Directory.GetFiles(source))
                {
                    string name = Path.GetFileName(file);
                    if (string.Equals(name, "settings.json", StringComparison.OrdinalIgnoreCase)) continue;
                    if (name.StartsWith(".write-test-", StringComparison.OrdinalIgnoreCase)) continue;
                    if (name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) continue;
                    File.Copy(file, Path.Combine(target, name), true);
                }

                string users = Path.Combine(source, "users");
                if (Directory.Exists(users))
                    CopyDirectory(users, Path.Combine(target, "users"), normalizedTarget);
                return true;
            }
            catch (Exception exception)
            {
                error = exception.Message;
                return false;
            }
        }

        private static void CopyDirectory(string source, string target, string targetRoot)
        {
            // 目标目录如果正好在源目录内部，跳过它本身，避免把复制过程再复制进自己。
            if (IsUnder(source, targetRoot)) return;
            Directory.CreateDirectory(target);
            foreach (string file in Directory.GetFiles(source))
            {
                string name = Path.GetFileName(file);
                if (name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) continue;
                File.Copy(file, Path.Combine(target, name), true);
            }
            foreach (string directory in Directory.GetDirectories(source))
            {
                if (IsUnder(directory, targetRoot)) continue;
                CopyDirectory(directory, Path.Combine(target, Path.GetFileName(directory)), targetRoot);
            }
        }

        private static bool IsUnder(string path, string root)
        {
            if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(root)) return false;
            try
            {
                string fullPath = Path.GetFullPath(path);
                string fullRoot = Path.GetFullPath(root).TrimEnd('\\', '/') + "\\";
                return fullPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        /// <summary>
        /// 手动迁移：目标已有数据时先做带时间戳的备份，再把当前账号和存档复制过去。
        /// </summary>
        public static bool MigrateData(string source, string target, out string backupPath, out string error)
        {
            backupPath = "";
            error = "";
            try
            {
                if (SamePath(source, target))
                {
                    error = "源目录和目标目录相同";
                    return false;
                }
                string normalizedTarget = NormalizeRoot(target);
                if (HasData(normalizedTarget))
                {
                    string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
                    backupPath = normalizedTarget + ".backup-" + stamp;
                    int suffix = 2;
                    while (Directory.Exists(backupPath))
                    {
                        backupPath = normalizedTarget + ".backup-" + stamp + "-" + suffix;
                        suffix++;
                    }
                    if (!CopyData(normalizedTarget, backupPath, out error)) return false;
                }
                return CopyData(source, normalizedTarget, out error);
            }
            catch (Exception exception)
            {
                error = exception.Message;
                return false;
            }
        }

        /// <summary>
        /// 解析根目录并处理首次启用的空目录：目标为空而旧目录（或用户目录）有数据时自动复制。
        /// 纯路径版本，便于自测传入临时目录。
        /// </summary>
        public static string PrepareRoot(int requestedMode, string customRoot, string userRoot, string programRoot,
            bool portableMarker, string lastRoot, out int activeMode, out bool fallback, out string reason)
        {
            string target = ResolveRoot(requestedMode, customRoot, userRoot, programRoot, portableMarker,
                out activeMode, out fallback, out reason);
            if (!HasData(target))
            {
                string source = lastRoot;
                if (string.IsNullOrEmpty(source) || SamePath(source, target) || !HasData(source))
                    source = userRoot;
                if (!SamePath(source, target) && HasData(source))
                {
                    string error;
                    if (!CopyData(source, target, out error))
                    {
                        target = source;
                        activeMode = ModeForRoot(source, userRoot, programRoot);
                        reason = "自动迁移失败，继续使用原目录：" + error;
                        fallback = true;
                    }
                }
            }
            return target;
        }

        /// <summary>
        /// 启动时调用：解析当前根目录；首次启用便携/自定义目录且目标为空时，从上次目录或用户目录复制。
        /// </summary>
        public static void Initialize()
        {
            FallbackReason = "";
            PortableDetected = HasPortableMarker();
            int requestedMode = AppSettings.DataMode;
            if (requestedMode == Auto) requestedMode = PortableDetected ? Program : User;
            string requestedTarget = TargetRoot(requestedMode, AppSettings.CustomDataRoot);

            // 上一次回退后，即使原目录恢复，也不能静默切回去；先在设置页确认迁移。
            if (AppSettings.FallbackActive && !string.IsNullOrEmpty(AppSettings.LastDataRoot) &&
                HasData(AppSettings.LastDataRoot) && !SamePath(requestedTarget, AppSettings.LastDataRoot))
            {
                ActivateRoot(AppSettings.LastDataRoot);
                ActiveMode = ModeForRoot(AppSettings.LastDataRoot, UserRoot, ProgramRoot);
                FallbackReason = string.IsNullOrEmpty(AppSettings.FallbackMessage)
                    ? "数据目录仍处于回退状态，请到设置页确认是否迁移回原目录。"
                    : AppSettings.FallbackMessage + "（当前继续使用上次目录，需在设置页手动迁移）";
                return;
            }

            bool fallback;
            string reason;
            int active;
            string target = PrepareRoot(AppSettings.DataMode, AppSettings.CustomDataRoot, UserRoot, ProgramRoot,
                PortableDetected, AppSettings.LastDataRoot, out active, out fallback, out reason);
            if (fallback)
            {
                FallbackReason = reason;
                AppSettings.FallbackActive = true;
                AppSettings.FallbackTarget = requestedTarget ?? "";
                AppSettings.FallbackMessage = reason;
            }
            else if (!AppSettings.FallbackActive)
            {
                AppSettings.FallbackTarget = "";
                AppSettings.FallbackMessage = "";
            }
            ActiveMode = active;

            ActivateRoot(target);
            AppSettings.LastDataRoot = target;
            AppSettings.Save();
        }

        /// <summary>设置页点击「迁移到此位置」时调用；同目录只更新模式，不同目录先备份再复制。</summary>
        public static bool ApplyMode(int mode, string customRoot, out string message)
        {
            message = "";
            if (mode < User || mode > Custom)
            {
                message = "数据位置类型无效";
                return false;
            }
            customRoot = NormalizeRoot(customRoot);
            bool fallback;
            string reason;
            int active;
            string target = ResolveRoot(mode, customRoot, UserRoot, ProgramRoot,false, out active, out fallback, out reason);
            if (fallback)
            {
                message = reason;
                return false;
            }

            string source = Storage.BaseRoot;
            string backup = "";
            if (!SamePath(source, target))
            {
                string error;
                if (!MigrateData(source, target, out backup, out error))
                {
                    message = "迁移失败：" + error;
                    return false;
                }
            }

            AppSettings.DataMode = mode;
            if (mode == Custom) AppSettings.CustomDataRoot = customRoot;
            AppSettings.LastDataRoot = target;
            AppSettings.FallbackActive = false;
            AppSettings.FallbackTarget = "";
            AppSettings.FallbackMessage = "";
            AppSettings.Save();
            ActivateRoot(target);
            ActiveMode = active;
            FallbackReason = "";
            PortableDetected = HasPortableMarker();
            message = SamePath(source, target)
                ? "数据位置保持在 " + target
                : "已迁移到 " + target + (backup.Length > 0 ? "（原目标数据已备份到 " + backup + "）" : "");
            return true;
        }

        private static int ModeForRoot(string root, string userRoot, string programRoot)
        {
            if (SamePath(root, userRoot)) return User;
            if (SamePath(root, programRoot)) return Program;
            return Custom;
        }

        private static void ActivateRoot(string root)
        {
            Storage.BaseRoot = root;
            Storage.Root = root;
            AccountStore.Root = root;
            Storage.RefreshRootForCurrentUser();
        }
    }
}
