using System;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Threading.Tasks;

namespace RecSnap
{
    /// <summary>
    /// The recording engine is FFmpeg (video encoding runs on your graphics card when it can).
    /// It is looked up next to RecSnap.exe first, then in %LocalAppData%\RecSnap\engine, and is downloaded once if missing.
    /// </summary>
    internal static class Engine
    {
        public static event Action Changed;
        public static volatile int Percent;
        public static volatile bool Downloading;
        public static string LastError;

        static readonly string[] Urls = new string[] {
            "https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip",
            "https://github.com/BtbN/FFmpeg-Builds/releases/download/latest/ffmpeg-master-latest-win64-gpl.zip"
        };

        public static string FfmpegPath()
        {
            string a = Path.Combine(Paths.AppDir, "ffmpeg.exe");
            if (File.Exists(a)) return a;
            string b = Path.Combine(Paths.EngineDir, "ffmpeg.exe");
            if (File.Exists(b)) return b;
            return null;
        }

        public static bool Ready { get { return FfmpegPath() != null; } }

        static void Raise()
        {
            Action a = Changed;
            if (a != null) a();
        }

        public static async Task<bool> DownloadAsync()
        {
            if (Downloading) return false;
            Downloading = true;
            Percent = 0;
            LastError = null;
            Raise();
            string zip = Path.Combine(Paths.Tmp, "engine.zip");
            try
            {
                foreach (string url in Urls)
                {
                    try
                    {
                        using (HttpClient http = new HttpClient())
                        {
                            http.Timeout = TimeSpan.FromMinutes(30);
                            http.DefaultRequestHeaders.UserAgent.ParseAdd("RecSnap/1.0");
                            using (HttpResponseMessage resp = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead))
                            {
                                resp.EnsureSuccessStatusCode();
                                long total = resp.Content.Headers.ContentLength ?? -1;
                                using (Stream src = await resp.Content.ReadAsStreamAsync())
                                using (FileStream dst = File.Create(zip))
                                {
                                    byte[] buf = new byte[81920];
                                    long done = 0;
                                    int n;
                                    while ((n = await src.ReadAsync(buf, 0, buf.Length)) > 0)
                                    {
                                        await dst.WriteAsync(buf, 0, n);
                                        done += n;
                                        if (total > 0)
                                        {
                                            int p = (int)(done * 100 / total);
                                            if (p > 99) p = 99;
                                            if (p != Percent) { Percent = p; Raise(); }
                                        }
                                    }
                                }
                            }
                        }

                        using (ZipArchive za = ZipFile.OpenRead(zip))
                        {
                            foreach (ZipArchiveEntry e in za.Entries)
                            {
                                if (string.Equals(e.Name, "ffmpeg.exe", StringComparison.OrdinalIgnoreCase))
                                {
                                    string target = Path.Combine(Paths.EngineDir, "ffmpeg.exe");
                                    e.ExtractToFile(target, true);
                                    Percent = 100;
                                    return true;
                                }
                            }
                        }
                        LastError = "ffmpeg.exe was not found inside the download.";
                    }
                    catch (Exception ex)
                    {
                        LastError = ex.Message;
                    }
                }
                return false;
            }
            finally
            {
                Downloading = false;
                try { if (File.Exists(zip)) File.Delete(zip); } catch { }
                Raise();
            }
        }
    }
}
