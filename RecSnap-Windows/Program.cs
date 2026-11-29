using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace RecSnap
{
    /// <summary>Owns the main window without being tied to it, so RecSnap can live in the tray.</summary>
    internal sealed class TrayContext : ApplicationContext
    {
        public readonly MainForm Form;

        public TrayContext(bool startHidden)
        {
            Form = new MainForm(this);
            IntPtr h = Form.Handle;   // create the window handle so other threads can talk to it

            App.Overlay = new RecordOverlay();
            App.Hotkey = new HotkeyWindow();
            App.Hotkey.Pressed += delegate { Recorder.Toggle(); };
            App.ApplyHotkey();

            GameTracker.Start();
            Form.StartUp(startHidden);
        }
    }

    internal static class Program
    {
        const string MutexName = "Local\\KS.RecSnap.SingleInstance";
        const string ShowEventName = "Local\\KS.RecSnap.Show";

        static void Log(Exception ex)
        {
            try
            {
                File.AppendAllText(Path.Combine(Paths.Data, "log.txt"), DateTime.Now.ToString("s") + "  " + ex + Environment.NewLine + Environment.NewLine);
            }
            catch { }
        }

        [STAThread]
        static void Main(string[] args)
        {
            bool created;
            using (Mutex mutex = new Mutex(true, MutexName, out created))
            {
                if (!created)
                {
                    // already running: ask the running copy to show its window
                    try
                    {
                        using (EventWaitHandle ev = EventWaitHandle.OpenExisting(ShowEventName)) ev.Set();
                    }
                    catch { }
                    return;
                }

                Application.SetHighDpiMode(HighDpiMode.SystemAware);
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += delegate (object s, ThreadExceptionEventArgs e) { Log(e.Exception); };
                AppDomain.CurrentDomain.UnhandledException += delegate (object s, UnhandledExceptionEventArgs e)
                {
                    Exception ex = e.ExceptionObject as Exception;
                    if (ex != null) Log(ex);
                };

                Theme.Init();

                bool tray = Array.IndexOf(args, "--tray") >= 0;
                TrayContext context = new TrayContext(tray);

                EventWaitHandle showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
                Thread waiter = new Thread(delegate ()
                {
                    while (showEvent.WaitOne()) context.Form.BeginInvokeShow();
                });
                waiter.IsBackground = true;
                waiter.Start();

                Application.Run(context);
            }
        }
    }
}
