using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace RecSnap
{
    internal sealed class Game
    {
        public string Path = "";
        public string Name = "";
        public bool Manual;
        public long TotalSec;
        public int Sessions;
        public long LastTicks;   // UTC ticks, 0 = never
    }

    internal sealed class Rec
    {
        public string File = "";      // file name inside the recordings folder
        public string Game = "";
        public string GamePath = "";
        public long Ticks;            // UTC ticks when recording started
        public int DurSec;
        public int W;
        public int H;
        public int Fps;
        public string Codec = "";
    }

    /// <summary>The games and recordings database: two small tab-separated files.</summary>
    internal static class Library
    {
        static readonly object gate = new object();
        static List<Game> games;
        static List<Rec> recs;
        static bool dirty;

        public static event Action Changed;

        static string GamesFile { get { return System.IO.Path.Combine(Paths.Data, "games.tsv"); } }
        static string RecsFile { get { return System.IO.Path.Combine(Paths.Data, "recordings.tsv"); } }

        static string Clean(string s)
        {
            if (s == null) return "";
            return s.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
        }

        static long L(string s) { long v; return long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : 0; }
        static int I(string s) { int v; return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : 0; }

        static void EnsureLoaded()
        {
            if (games != null) return;
            games = new List<Game>();
            recs = new List<Rec>();
            try
            {
                if (File.Exists(GamesFile))
                {
                    foreach (string line in File.ReadAllLines(GamesFile))
                    {
                        string[] f = line.Split('\t');
                        if (f.Length < 6) continue;
                        Game g = new Game();
                        g.Path = f[0]; g.Name = f[1]; g.Manual = f[2] == "1";
                        g.TotalSec = L(f[3]); g.Sessions = I(f[4]); g.LastTicks = L(f[5]);
                        games.Add(g);
                    }
                }
            }
            catch { }
            try
            {
                if (File.Exists(RecsFile))
                {
                    foreach (string line in File.ReadAllLines(RecsFile))
                    {
                        string[] f = line.Split('\t');
                        if (f.Length < 9) continue;
                        Rec r = new Rec();
                        r.File = f[0]; r.Game = f[1]; r.GamePath = f[2]; r.Ticks = L(f[3]); r.DurSec = I(f[4]);
                        r.W = I(f[5]); r.H = I(f[6]); r.Fps = I(f[7]); r.Codec = f[8];
                        recs.Add(r);
                    }
                }
            }
            catch { }
        }

        static void SaveGames()
        {
            try
            {
                File.WriteAllLines(GamesFile, games.Select(g => string.Join("\t", new string[] {
                    Clean(g.Path), Clean(g.Name), g.Manual ? "1" : "0",
                    g.TotalSec.ToString(CultureInfo.InvariantCulture), g.Sessions.ToString(CultureInfo.InvariantCulture),
                    g.LastTicks.ToString(CultureInfo.InvariantCulture) })).ToArray());
            }
            catch { }
        }

        static void SaveRecs()
        {
            try
            {
                File.WriteAllLines(RecsFile, recs.Select(r => string.Join("\t", new string[] {
                    Clean(r.File), Clean(r.Game), Clean(r.GamePath),
                    r.Ticks.ToString(CultureInfo.InvariantCulture), r.DurSec.ToString(CultureInfo.InvariantCulture),
                    r.W.ToString(CultureInfo.InvariantCulture), r.H.ToString(CultureInfo.InvariantCulture),
                    r.Fps.ToString(CultureInfo.InvariantCulture), Clean(r.Codec) })).ToArray());
            }
            catch { }
        }

        static void Raise()
        {
            Action a = Changed;
            if (a != null) a();
        }

        // ------------------------------------------------------------------ games

        public static List<Game> Games()
        {
            lock (gate) { EnsureLoaded(); return new List<Game>(games); }
        }

        public static Game FindGame(string path)
        {
            lock (gate)
            {
                EnsureLoaded();
                return games.FirstOrDefault(g => string.Equals(g.Path, path, StringComparison.OrdinalIgnoreCase));
            }
        }

        public static Game AddGame(string path, string name, bool manual)
        {
            Game g;
            lock (gate)
            {
                EnsureLoaded();
                g = games.FirstOrDefault(x => string.Equals(x.Path, path, StringComparison.OrdinalIgnoreCase));
                if (g == null)
                {
                    g = new Game();
                    g.Path = path;
                    g.Name = name;
                    g.Manual = manual;
                    games.Add(g);
                }
                else if (manual) g.Manual = true;
                SaveGames();
            }
            Raise();
            return g;
        }

        public static void RemoveGame(string path)
        {
            lock (gate)
            {
                EnsureLoaded();
                games.RemoveAll(g => string.Equals(g.Path, path, StringComparison.OrdinalIgnoreCase));
                SaveGames();
            }
            Raise();
        }

        /// <summary>Adds play time. The file is written later by FlushIfDirty so the disk is not touched every few seconds.</summary>
        public static void TrackSeconds(string path, int seconds, bool newSession)
        {
            lock (gate)
            {
                EnsureLoaded();
                Game g = games.FirstOrDefault(x => string.Equals(x.Path, path, StringComparison.OrdinalIgnoreCase));
                if (g == null) return;
                g.TotalSec += seconds;
                if (newSession) g.Sessions++;
                g.LastTicks = DateTime.UtcNow.Ticks;
                dirty = true;
            }
        }

        public static void FlushIfDirty()
        {
            lock (gate)
            {
                if (!dirty || games == null) return;
                dirty = false;
                SaveGames();
            }
        }

        // ------------------------------------------------------------------ recordings

        public static List<Rec> Recs()
        {
            lock (gate) { EnsureLoaded(); return new List<Rec>(recs); }
        }

        public static Rec FindRec(string file)
        {
            lock (gate)
            {
                EnsureLoaded();
                return recs.FirstOrDefault(r => string.Equals(r.File, file, StringComparison.OrdinalIgnoreCase));
            }
        }

        public static void AddRec(Rec r)
        {
            lock (gate)
            {
                EnsureLoaded();
                recs.RemoveAll(x => string.Equals(x.File, r.File, StringComparison.OrdinalIgnoreCase));
                recs.Add(r);
                SaveRecs();
            }
            Raise();
        }

        public static void RemoveRec(string file)
        {
            lock (gate)
            {
                EnsureLoaded();
                recs.RemoveAll(x => string.Equals(x.File, file, StringComparison.OrdinalIgnoreCase));
                SaveRecs();
            }
            Raise();
        }

        public static int RecCountFor(string gamePath)
        {
            if (string.IsNullOrEmpty(gamePath)) return 0;
            lock (gate)
            {
                EnsureLoaded();
                return recs.Count(r => string.Equals(r.GamePath, gamePath, StringComparison.OrdinalIgnoreCase));
            }
        }
    }
}
