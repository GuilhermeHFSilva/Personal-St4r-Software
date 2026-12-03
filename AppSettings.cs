using System;
using System.IO;
using Microsoft.Win32;

namespace RedragonM917Pro
{
    public class AppSettings
    {
        public int PollIntervalSeconds = 60;
        public bool LowBatteryAlertEnabled = true;
        public int LowBatteryThreshold = 20;
        public bool MinimizeToTrayOnClose = true;
        public int SelectedProfile = 0; // 0..2
        public string[] ProfileNames = new[] { "Perfil 1", "Perfil 2", "Perfil 3" };

        private static string DataDir
        {
            get
            {
                string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RedragonM917Pro");
                if (!Directory.Exists(d)) Directory.CreateDirectory(d);
                return d;
            }
        }

        private static string ProfilesDir
        {
            get
            {
                string d = Path.Combine(DataDir, "profiles");
                if (!Directory.Exists(d)) Directory.CreateDirectory(d);
                return d;
            }
        }

        public static string SettingsPath
        {
            get { return Path.Combine(DataDir, "settings.ini"); }
        }

        public static string FactoryBackupPath
        {
            get { return Path.Combine(DataDir, "eeprom_factory_backup.bin"); }
        }

        public static string GetProfilePath(int slot)
        {
            return Path.Combine(ProfilesDir, string.Format("profile_{0}.bin", slot + 1));
        }

        public static bool HasProfile(int slot)
        {
            string p = GetProfilePath(slot);
            if (!File.Exists(p)) return false;
            try { return new FileInfo(p).Length == 0xC0; } catch { return false; }
        }

        public static void SaveProfileBytes(int slot, byte[] eeprom)
        {
            File.WriteAllBytes(GetProfilePath(slot), eeprom);
        }

        public static byte[] LoadProfileBytes(int slot)
        {
            string p = GetProfilePath(slot);
            if (!File.Exists(p)) return null;
            byte[] data = File.ReadAllBytes(p);
            return (data.Length == 0xC0) ? data : null;
        }

        public static AppSettings Load()
        {
            var s = new AppSettings();
            try
            {
                if (!File.Exists(SettingsPath)) return s;
                foreach (var line in File.ReadAllLines(SettingsPath))
                {
                    int idx = line.IndexOf('=');
                    if (idx <= 0) continue;
                    string k = line.Substring(0, idx).Trim();
                    string v = line.Substring(idx + 1).Trim();
                    int iv;
                    bool bv;
                    if (k == "PollIntervalSeconds" && int.TryParse(v, out iv))
                        s.PollIntervalSeconds = Math.Max(15, Math.Min(600, iv));
                    else if (k == "LowBatteryAlertEnabled" && bool.TryParse(v, out bv))
                        s.LowBatteryAlertEnabled = bv;
                    else if (k == "LowBatteryThreshold" && int.TryParse(v, out iv))
                        s.LowBatteryThreshold = Math.Max(5, Math.Min(50, iv));
                    else if (k == "MinimizeToTrayOnClose" && bool.TryParse(v, out bv))
                        s.MinimizeToTrayOnClose = bv;
                    else if (k == "SelectedProfile" && int.TryParse(v, out iv))
                        s.SelectedProfile = Math.Max(0, Math.Min(2, iv));
                    else if (k == "ProfileName1" && v.Length > 0)
                        s.ProfileNames[0] = v;
                    else if (k == "ProfileName2" && v.Length > 0)
                        s.ProfileNames[1] = v;
                    else if (k == "ProfileName3" && v.Length > 0)
                        s.ProfileNames[2] = v;
                }
            }
            catch { }
            return s;
        }

        public void Save()
        {
            try
            {
                string[] lines = new[]
                {
                    "PollIntervalSeconds=" + PollIntervalSeconds,
                    "LowBatteryAlertEnabled=" + LowBatteryAlertEnabled,
                    "LowBatteryThreshold=" + LowBatteryThreshold,
                    "MinimizeToTrayOnClose=" + MinimizeToTrayOnClose,
                    "SelectedProfile=" + SelectedProfile,
                    "ProfileName1=" + ProfileNames[0],
                    "ProfileName2=" + ProfileNames[1],
                    "ProfileName3=" + ProfileNames[2]
                };
                File.WriteAllLines(SettingsPath, lines);
            }
            catch { }
        }

        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "RedragonM917ProControl";

        public static bool GetStartWithWindows()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    return key != null && key.GetValue(RunValueName) != null;
                }
            }
            catch { return false; }
        }

        public static void SetStartWithWindows(bool enabled, string exePath)
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (key == null) return;
                    if (enabled)
                        key.SetValue(RunValueName, "\"" + exePath + "\" --minimized");
                    else
                        key.DeleteValue(RunValueName, false);
                }
            }
            catch { }
        }
    }
}
