using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace RedragonM917Pro
{
    static class Program
    {
        public static readonly int WM_SHOWME = RegisterWindowMessage("WM_REDRAGON_M917PRO_SHOWME");

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern int RegisterWindowMessage(string message);

        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr hwnd, int msg, IntPtr wparam, IntPtr lparam);

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main(string[] args)
        {
            bool createdNew;
            using (var mutex = new Mutex(true, "Local\\RedragonM917ProControl_SingleInstance", out createdNew))
            {
                if (!createdNew)
                {
                    // Bring existing instance to front
                    PostMessage((IntPtr)0xFFFF, WM_SHOWME, IntPtr.Zero, IntPtr.Zero);
                    return;
                }

                try { SetProcessDPIAware(); } catch { }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                bool startMinimized = false;
                if (args != null)
                {
                    foreach (var a in args)
                        if (string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase))
                            startMinimized = true;
                }

                Application.Run(new MainForm(startMinimized));
            }
        }
    }
}
