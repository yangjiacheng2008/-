using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace TouchpadSwitch
{
    /// <summary>保存在 %LOCALAPPDATA%\TouchpadSwitch 下的少量本地设置。</summary>
    internal sealed class AppSettings
    {
        public readonly List<string> RecordedDisabledIds = new List<string>();
        public bool PersistAcrossReboot;

        public static string DataDir
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TouchpadSwitch");
                try { Directory.CreateDirectory(dir); }
                catch { }
                return dir;
            }
        }

        public static string SettingsPath
        {
            get { return Path.Combine(DataDir, "settings.ini"); }
        }

        public static AppSettings Load()
        {
            AppSettings s = new AppSettings();
            try
            {
                if (!File.Exists(SettingsPath)) return s;
                foreach (string line in File.ReadAllLines(SettingsPath, Encoding.UTF8))
                {
                    int at = line.IndexOf('=');
                    if (at <= 0) continue;
                    string key = line.Substring(0, at).Trim();
                    string value = line.Substring(at + 1).Trim();
                    if (key == "recorded" && value.Length > 0) s.RecordedDisabledIds.Add(value);
                    else if (key == "persist") s.PersistAcrossReboot = value == "1";
                }
            }
            catch
            {
            }
            return s;
        }

        public void Save()
        {
            try
            {
                List<string> lines = new List<string>();
                foreach (string id in RecordedDisabledIds) lines.Add("recorded=" + id);
                lines.Add("persist=" + (PersistAcrossReboot ? "1" : "0"));
                File.WriteAllLines(SettingsPath, lines.ToArray(), new UTF8Encoding(false));
            }
            catch
            {
                // 设置写不进去不应该影响主功能。
            }
        }
    }
}
