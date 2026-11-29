using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace RecSnap
{
    internal static class Paths
    {
        public const string AppName = "RecSnap";
        public const string Version = "1.0.0";
        public const string RootFolder = "RecSnap";
        public const string SubFolder = "Gaming Recodings";   // spelled exactly as requested

        static string Ensure(string p)
        {
            try { Directory.CreateDirectory(p); } catch { }
            return p;
        }

        public static string Data
        {
            get { return Ensure(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RecSnap")); }
        }
        public static string Tmp { get { return Ensure(Path.Combine(Data, "tmp")); } }
        public static string Thumbs { get { return Ensure(Path.Combine(Data, "thumbs")); } }
        public static string EngineDir { get { return Ensure(Path.Combine(Data, "engine")); } }

        public static string AppDir
        {
            get
            {
                string p = Environment.ProcessPath;
                string d = string.IsNullOrEmpty(p) ? null : Path.GetDirectoryName(p);
                return string.IsNullOrEmpty(d) ? AppContext.BaseDirectory : d;
            }
        }

        /// <summary>Videos \ RecSnap \ Gaming Recodings</summary>
        public static string Recordings
        {
            get
            {
                string videos = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
                if (string.IsNullOrEmpty(videos))
                    videos = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Videos");
                return Ensure(Path.Combine(videos, RootFolder, SubFolder));
            }
        }

        public static string SafeName(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "Recording";
            char[] bad = Path.GetInvalidFileNameChars();
            string r = new string(s.Select(c => bad.Contains(c) || c == '.' ? '_' : c).ToArray()).Trim();
            r = r.Replace("  ", " ");
            if (r.Length > 40) r = r.Substring(0, 40).Trim();
            return r.Length == 0 ? "Recording" : r;
        }
    }

    /// <summary>Plain key=value settings file in %LocalAppData%\RecSnap.</summary>
    internal static class Settings
    {
        public const int AudioOff = 0, AudioGame = 1, AudioMic = 2, AudioBoth = 3;

        static readonly object gate = new object();
        static Dictionary<string, string> map;

        static string FilePath { get { return Path.Combine(Paths.Data, "settings.ini"); } }

        static void EnsureLoaded()
        {
            if (map != null) return;
            map = new Dictionary<string, string>();
            try
            {
                if (File.Exists(FilePath))
                {
                    foreach (string line in File.ReadAllLines(FilePath))
                    {
                        int i = line.IndexOf('=');
                        if (i > 0) map[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim();
                    }
                }
            }
            catch { }
        }

        static string Get(string key)
        {
            lock (gate)
            {
                EnsureLoaded();
                string v;
                return map.TryGetValue(key, out v) ? v : null;
            }
        }

        static int GetInt(string key, int def)
        {
            int r;
            return int.TryParse(Get(key), out r) ? r : def;
        }

        static bool GetBool(string key, bool def)
        {
            string v = Get(key);
            if (v == null) return def;
            return v == "1";
        }

        static void Set(string key, string value)
        {
            lock (gate)
            {
                EnsureLoaded();
                map[key] = value;
                try { File.WriteAllLines(FilePath, map.Select(kv => kv.Key + "=" + kv.Value).ToArray()); }
                catch { }
            }
        }

        static void SetBool(string key, bool v) { Set(key, v ? "1" : "0"); }

        // ---- video
        public static int Resolution { get { return GetInt("resolution", 0); } set { Set("resolution", value.ToString()); } }   // 0 = native
        public static int Fps { get { return GetInt("fps", 60); } set { Set("fps", value.ToString()); } }
        public static int Quality { get { return GetInt("quality", 1); } set { Set("quality", value.ToString()); } }            // 0 standard, 1 high, 2 ultra
        public static bool Hevc { get { return GetBool("hevc", false); } set { SetBool("hevc", value); } }
        public static int Monitor { get { return GetInt("monitor", 0); } set { Set("monitor", value.ToString()); } }

        // ---- sound
        public static int Audio { get { return GetInt("audio", AudioGame); } set { Set("audio", value.ToString()); } }

        // ---- record button
        public static bool HotCorner { get { return GetBool("hotcorner", true); } set { SetBool("hotcorner", value); } }
        public static bool RightSide { get { return GetBool("rightside", true); } set { SetBool("rightside", value); } }
        public static bool HideWhileRecording { get { return GetBool("hidewhile", false); } set { SetBool("hidewhile", value); } }
        public static int Hotkey { get { return GetInt("hotkey", 0); } set { Set("hotkey", value.ToString()); } }

        // ---- app
        public static bool CloseToTray { get { return GetBool("closetotray", true); } set { SetBool("closetotray", value); } }
        public static bool TrayHintShown { get { return GetBool("trayhint", false); } set { SetBool("trayhint", value); } }
        public static string Engine { get { return Get("engine") ?? ""; } set { Set("engine", value ?? ""); } }

        public static bool RunAtStartup
        {
            get
            {
                try
                {
                    using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", false))
                        return k != null && k.GetValue("RecSnap") != null;
                }
                catch { return false; }
            }
            set
            {
                try
                {
                    using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                    {
                        if (k == null) return;
                        if (value) k.SetValue("RecSnap", "\"" + Environment.ProcessPath + "\" --tray");
                        else k.DeleteValue("RecSnap", false);
                    }
                }
                catch { }
            }
        }
    }
}
