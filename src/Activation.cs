using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
namespace Stark;

static class Activation
{
    const string Signal = @"Local\StarkDev.Show.01";
    delegate bool Visitor(IntPtr hwnd, IntPtr state);
    [DllImport("user32.dll")] static extern bool EnumWindows(Visitor visitor, IntPtr state);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int count);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr hwnd, int command);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(uint pid);

    public static EventWaitHandle Listen() => new(false, EventResetMode.AutoReset, Signal);

    public static void Request()
    {
        // Releases through 0.4.0 have no activation listener. Their hidden
        // WPF window is still a top-level HWND, even with MainWindowHandle == 0.
        for (int attempt = 0; attempt < 30; attempt++)
        {
            IntPtr target = IntPtr.Zero;
            EnumWindows((window, _) =>
            {
                var title = new StringBuilder(64);
                GetWindowText(window, title, title.Capacity);
                if (title.ToString() != "Stark Dev") return true;
                GetWindowThreadProcessId(window, out uint pid);
                if (pid == Environment.ProcessId) return true;
                try
                {
                    using var process = Process.GetProcessById((int)pid);
                    if (!process.ProcessName.Equals("StarkDev", StringComparison.OrdinalIgnoreCase)) return true;
                    AllowSetForegroundWindow(pid);
                    target = window;
                    return false;
                }
                catch (ArgumentException) { return true; }
                catch (InvalidOperationException) { return true; }
            }, IntPtr.Zero);
            if (EventWaitHandle.TryOpenExisting(Signal, out var signal))
            {
                using (signal) signal.Set();
                return;
            }
            if (target != IntPtr.Zero)
            {
                ShowWindowAsync(target, 9);
                SetForegroundWindow(target);
                return;
            }
            Thread.Sleep(100);
        }
        System.Windows.MessageBox.Show("Stark Dev is still starting or closing. Try again in a few seconds.");
    }
}
