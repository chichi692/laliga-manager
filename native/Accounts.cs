using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace FiveLeagues
{
    public class Account
    {
        public string Username;
        public string Salt;
        public string Hash;
        public string CreatedAt;
        public string LastLogin;
    }

    /// <summary>
    /// 完全离线的本机账号：密码只保存 PBKDF2 派生值，不保存明文。
    /// 这是一个单机游戏的本地账号系统，不是联网身份认证。
    /// </summary>
    public static class AccountStore
    {
        public static string Root = Storage.BaseRoot;

        private static string FilePath { get { return Path.Combine(Root, "accounts.json"); } }
        public static bool LoadFailed;
        public static string LoadErrorMessage = "";

        public static List<Account> Load()
        {
            List<Account> accounts;
            string error;
            LoadFailed = !TryRead(FilePath, out accounts, out error);
            if (!LoadFailed) { LoadErrorMessage = ""; return accounts; }

            // 主账号文件损坏时回退备份，避免一次读写中断让所有账号消失。
            if (TryRead(FilePath + ".bak", out accounts, out error))
            {
                LoadFailed = false;
                LoadErrorMessage = "";
                return accounts;
            }
            LoadErrorMessage = error;
            return new List<Account>();
        }

        private static bool TryRead(string path, out List<Account> accounts, out string error)
        {
            accounts = new List<Account>();
            error = "";
            try
            {
                if (!File.Exists(path)) return true;
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                serializer.MaxJsonLength = int.MaxValue;
                List<Account> list = serializer.Deserialize<List<Account>>(File.ReadAllText(path, Encoding.UTF8));
                if (list == null) { error = "账号文件为空或格式错误"; return false; }
                accounts = list;
                return true;
            }
            catch (Exception exception)
            {
                error = exception.Message;
                return false;
            }
        }

        public static bool HasAccounts()
        {
            return Load().Count > 0;
        }

        public static Account Register(string username, string password, out string error)
        {
            error = "";
            username = (username ?? "").Trim();
            if (username.Length < 2 || username.Length > 16) { error = "账号需要 2-16 个字符"; return null; }
            foreach (char c in username)
            {
                if (char.IsControl(c) || char.IsWhiteSpace(c)) { error = "账号不能包含空格或控制字符"; return null; }
            }
            if (password == null || password.Length < 4) { error = "密码至少 4 位"; return null; }
            List<Account> accounts = Load();
            if (LoadFailed)
            {
                error = "账号文件损坏，无法注册。请先修复或恢复 accounts.json 备份。";
                return null;
            }
            if (accounts.Exists(a => string.Equals(a.Username, username, StringComparison.OrdinalIgnoreCase)))
            {
                error = "这个账号已经存在";
                return null;
            }
            byte[] salt = new byte[16];
            using (RandomNumberGenerator rng = RandomNumberGenerator.Create()) rng.GetBytes(salt);
            Account account = new Account();
            account.Username = username;
            account.Salt = Convert.ToBase64String(salt);
            account.Hash = HashPassword(password, salt);
            account.CreatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            account.LastLogin = account.CreatedAt;
            accounts.Add(account);
            SaveAll(accounts);
            return account;
        }

        public static Account Login(string username, string password, out string error)
        {
            error = "";
            List<Account> accounts = Load();
            if (LoadFailed)
            {
                error = "账号文件损坏，无法登录。请先修复或恢复 accounts.json 备份。";
                return null;
            }
            foreach (Account account in accounts)
            {
                if (!string.Equals(account.Username, (username ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) continue;
                byte[] salt;
                try { salt = Convert.FromBase64String(account.Salt); }
                catch
                {
                    error = "账号数据损坏（盐值无效），请联系数据维护";
                    return null;
                }
                string hash = HashPassword(password ?? "", salt);
                if (!FixedTimeEquals(hash, account.Hash))
                {
                    error = "密码不正确";
                    return null;
                }
                account.LastLogin = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                List<Account> all = Load();
                for (int i = 0; i < all.Count; i++)
                    if (string.Equals(all[i].Username, account.Username, StringComparison.OrdinalIgnoreCase)) all[i] = account;
                SaveAll(all);
                return account;
            }
            error = "没有找到这个账号";
            return null;
        }

        private static string HashPassword(string password, byte[] salt)
        {
            using (Rfc2898DeriveBytes derive = new Rfc2898DeriveBytes(password, salt, 12000))
            {
                return Convert.ToBase64String(derive.GetBytes(32));
            }
        }

        private static bool FixedTimeEquals(string a, string b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
            return diff == 0;
        }

        private static void SaveAll(List<Account> accounts)
        {
            Directory.CreateDirectory(Root);
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            string temp = FilePath + ".tmp";
            string backup = FilePath + ".bak";
            try
            {
                File.WriteAllText(temp, serializer.Serialize(accounts), Encoding.UTF8);
                List<Account> check;
                string checkError;
                if (!TryRead(temp, out check, out checkError))
                    throw new InvalidOperationException("账号文件写入后校验失败：" + checkError);
                // 只有原主文件可读时才轮转备份，避免把损坏主文件盖到唯一的好备份上。
                List<Account> existing;
                string existingError;
                if (File.Exists(FilePath) && TryRead(FilePath, out existing, out existingError))
                {
                    try { File.Copy(FilePath, backup, true); } catch { }
                }
                try
                {
                    if (File.Exists(FilePath)) File.Replace(temp, FilePath, null);
                    else File.Move(temp, FilePath);
                }
                catch
                {
                    File.Copy(temp, FilePath, true);
                }
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            }
        }
    }
}
