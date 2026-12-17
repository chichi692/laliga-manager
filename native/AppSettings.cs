using System;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace FiveLeagues
{
    public class AppSettingsData
    {
        public int UiScaleIndex = 1;
        public int DataMode = 0;
        public string CustomDataRoot = "";
        public string LastDataRoot = "";
        public bool FallbackActive;
        public string FallbackTarget = "";
        public string FallbackMessage = "";
    }

    /// <summary>
    /// 本机界面设置。保存在 %LOCALAPPDATA%\FiveLeaguesManager\settings.json，
    /// 不随账号/存档切换，这样选队界面也能立刻使用上次的缩放。
    /// </summary>
    public static class AppSettings
    {
        public static readonly string[] ScaleNames = { "紧凑", "标准", "舒适", "大号" };
        public static readonly string[] ScaleTags = { "90%", "100%", "110%", "120%" };
        public static readonly double[] ScaleValues = { 0.9, 1.0, 1.1, 1.2 };

        public static int ScaleIndex = 1;
        public static int DataMode = 0;
        public static string CustomDataRoot = "";
        public static string LastDataRoot = "";
        public static bool FallbackActive;
        public static string FallbackTarget = "";
        public static string FallbackMessage = "";
        public static string FilePath = Path.Combine(Storage.BootRoot, "settings.json");

        public static void ResetDataLocationPreference()
        {
            DataMode = 0;
            CustomDataRoot = "";
            LastDataRoot = "";
            FallbackActive = false;
            FallbackTarget = "";
            FallbackMessage = "";
        }

        private static void ResetAll()
        {
            ScaleIndex = 1;
            ResetDataLocationPreference();
        }

        public static double UiScale
        {
            get { return ScaleValues[Clamp(ScaleIndex)]; }
        }

        public static int Clamp(int index)
        {
            if (index < 0) return 0;
            if (index >= ScaleValues.Length) return ScaleValues.Length - 1;
            return index;
        }

        public static void SetScaleIndex(int index)
        {
            ScaleIndex = Clamp(index);
        }

        public static void Load()
        {
            LoadFrom(FilePath);
        }

        public static void LoadFrom(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path))
                {
                    ResetAll();
                    return;
                }
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                AppSettingsData data = serializer.Deserialize<AppSettingsData>(File.ReadAllText(path, Encoding.UTF8));
                if (data == null) { ResetAll(); return; }
                ScaleIndex = Clamp(data.UiScaleIndex);
                DataMode = data.DataMode < 0 || data.DataMode > 3 ? 0 : data.DataMode;
                CustomDataRoot = data.CustomDataRoot ?? "";
                LastDataRoot = data.LastDataRoot ?? "";
                FallbackActive = data.FallbackActive;
                FallbackTarget = data.FallbackTarget ?? "";
                FallbackMessage = data.FallbackMessage ?? "";
            }
            catch
            {
                ResetAll();
            }
        }

        public static void Save()
        {
            SaveTo(FilePath);
        }

        public static void SaveTo(string path)
        {
            try
            {
                string directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                AppSettingsData data = new AppSettingsData();
                data.UiScaleIndex = Clamp(ScaleIndex);
                data.DataMode = DataMode < 0 || DataMode > 3 ? 0 : DataMode;
                data.CustomDataRoot = CustomDataRoot ?? "";
                data.LastDataRoot = LastDataRoot ?? "";
                data.FallbackActive = FallbackActive;
                data.FallbackTarget = FallbackTarget ?? "";
                data.FallbackMessage = FallbackMessage ?? "";
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                string temp = path + ".tmp";
                File.WriteAllText(temp, serializer.Serialize(data), Encoding.UTF8);
                if (File.Exists(path)) File.Delete(path);
                File.Move(temp, path);
            }
            catch
            {
                // 设置写入失败不应该影响游戏进行。
            }
        }
    }
}
