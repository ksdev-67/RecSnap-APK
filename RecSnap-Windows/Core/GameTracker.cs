using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace RecSnap
{
    /// <summary>
    /// Finds the games you play. Every 3 seconds it asks Windows which program is in front (one cheap call,
    /// no process scanning). If that program lives in a game folder (Steam, Epic, GOG, Xbox, ...) or was added
    /// by hand, its play time and sessions are counted.
    /// </summary>
    internal static class GameTracker
    {
        const int PollMs = 3000;

        static Timer timer;
        static string curPath;
        static DateTime lastSeen = DateTime.MinValue;
        static DateTime lastFlush = DateTime.UtcNow;

        public static string LastAppPath;
        public static string LastAppName;
        public static DateTime LastAppSeen = DateTime.MinValue;

        public static event Action Updated;

        static readonly string[] GameFolders = new string[] {
            "\\steamapps\\common\\", "\\epic games\\", "\\gog galaxy\\games\\", "\\gog games\\", "\\riot games\\",
            "\\xboxgames\\", "\\ubisoft game launcher\\games\\", "\\ea games\\", "\\origin games\\",
            "\\electronic arts\\", "\\games\\"
        };

        static readonly string[] NotGames = new string[] {
            "steam.exe", "steamwebhelper.exe", "epicgameslauncher.exe", "galaxyclient.exe", "riotclientservices.exe",
            "riotclientux.exe", "battle.net.exe", "origin.exe", "eadesktop.exe", "upc.exe", "ubisoftconnect.exe",
            "explorer.exe", "rundll32.exe", "cmd.exe", "powershell.exe", "recsnap.exe"
        };

        public static void Start()
        {
            if (timer == null) timer = new Timer(delegate { Tick(); }, null, 1500, PollMs);
        }

        public static void Stop()
        {
            try { if (timer != null) timer.Dispose(); } catch { }
            timer = null;
            Library.FlushIfDirty();
        }

        /// <summary>The game being played right now (null when none is in front).</summary>
        public static string CurrentGamePath
        {
            get { return (DateTime.UtcNow - lastSeen).TotalSeconds < 8 ? curPath : null; }
        }

        /// <summary>Looks at the front program right now (used when a recording starts).</summary>
        public static void Refresh() { Tick(); }

        static void Tick()
        {
            try
            {
                uint pid;
                string path = Native.ForegroundPath(out pid);
                if (string.IsNullOrEmpty(path)) return;
                if (pid == (uint)Environment.ProcessId) return;

                LastAppPath = path;
                LastAppName = IsGame(path) ? GameName(path) : FriendlyName(path);
                LastAppSeen = DateTime.UtcNow;

                bool changed = false;
                if (IsGame(path))
                {
                    if (Library.FindGame(path) == null)
                    {
                        Library.AddGame(path, GameName(path), false);
                        changed = true;
                    }
                    bool newSession = curPath == null
                        || !string.Equals(curPath, path, StringComparison.OrdinalIgnoreCase)
                        || (DateTime.UtcNow - lastSeen).TotalSeconds > 90;
                    Library.TrackSeconds(path, PollMs / 1000, newSession);
                    curPath = path;
                    lastSeen = DateTime.UtcNow;
                    changed = true;
                }

                if ((DateTime.UtcNow - lastFlush).TotalSeconds > 30)
                {
                    Library.FlushIfDirty();
                    lastFlush = DateTime.UtcNow;
                }
                if (changed)
                {
                    Action a = Updated;
                    if (a != null) a();
                }
            }
            catch { }
        }

        public static bool IsGame(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string name = Path.GetFileName(path).ToLowerInvariant();
            foreach (string n in NotGames) if (name == n) return false;
            if (name.Contains("crash") || name.Contains("helper") || name.Contains("unins") || name.Contains("setup") || name.Contains("redist"))
                return false;

            Game known = Library.FindGame(path);
            if (known != null) return true;

            string p = path.Replace('/', '\\').ToLowerInvariant();
            if (p.StartsWith("c:\\windows\\")) return false;
            foreach (string marker in GameFolders)
                if (p.Contains(marker)) return true;
            return false;
        }

        public static string GameName(string path)
        {
            string p = path.Replace('/', '\\');
            string marker = "\\steamapps\\common\\";
            int i = p.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (i >= 0)
            {
                string rest = p.Substring(i + marker.Length);
                int j = rest.IndexOf('\\');
                if (j > 0) return rest.Substring(0, j);
            }
            try
            {
                FileVersionInfo vi = FileVersionInfo.GetVersionInfo(path);
                if (!string.IsNullOrWhiteSpace(vi.ProductName)) return vi.ProductName.Trim();
                if (!string.IsNullOrWhiteSpace(vi.FileDescription)) return vi.FileDescription.Trim();
            }
            catch { }
            return Path.GetFileNameWithoutExtension(path);
        }

        public static string FriendlyName(string path)
        {
            string n = Path.GetFileNameWithoutExtension(path);
            if (string.Equals(n, "explorer", StringComparison.OrdinalIgnoreCase)) return "Desktop";
            return n;
        }
    }
}
