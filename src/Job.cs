using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
namespace Stark;
sealed class Job : IDisposable
{
    [DllImport("kernel32.dll")] static extern SafeFileHandle CreateJobObject(IntPtr a, string? name);
    [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(SafeFileHandle job, int type, byte[] info, int length);
    [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(SafeFileHandle job, IntPtr process);
    [DllImport("kernel32.dll")] static extern bool IsProcessInJob(IntPtr process, SafeFileHandle job, out bool result);
    [DllImport("iphlpapi.dll")] static extern uint GetExtendedTcpTable(byte[]? data, ref int size, bool sort, int family, int type, int reserved);
    readonly SafeFileHandle handle = CreateJobObject(0, null);
    public void Attach(Process proc)
    {
        // JOBOBJECT_EXTENDED_LIMIT_INFORMATION, KILL_ON_JOB_CLOSE
        var limits = new byte[144]; limits[13] = 0x20;
        if (handle.IsInvalid || !SetInformationJobObject(handle, 9, limits, limits.Length) || !AssignProcessToJobObject(handle, proc.Handle)) throw new Exception("Windows could not isolate the process. Launch cancelled.");
    }
    internal static byte[] Snapshot()
    {
        int size = 0;
        GetExtendedTcpTable(null, ref size, false, 2, 3, 0);
        for (int attempt = 0; attempt < 3 && size > 0; attempt++)
        {
            var buffer = new byte[size];
            var result = GetExtendedTcpTable(buffer, ref size, false, 2, 3, 0);
            if (result == 0) return buffer;
            if (result != 122) break;
        }
        return [];
    }
    public bool Owns(int port, byte[]? snapshot = null)
    {
        var data = snapshot ?? Snapshot();
        var size = data.Length;
        // IPv4 OWNER_PID listener rows
        for (int i = 4; i + 24 <= size; i += 24)
        {
            if (data[i + 8] * 256 + data[i + 9] != port || BitConverter.ToUInt32(data, i + 4) != 0x0100007f) continue;
            try
            {
                using var proc = Process.GetProcessById(BitConverter.ToInt32(data, i + 20));
                return IsProcessInJob(proc.Handle, handle, out var member) && member;
            }
            catch { return false; }
        }
        return false;
    }
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool TerminateJobObject(SafeFileHandle job, uint code);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool QueryInformationJobObject(SafeFileHandle job, int type, byte[] data, int length, IntPtr returned);

    public void TerminateAndWait()
    {
        if (handle.IsClosed || handle.IsInvalid) return;
        if (!TerminateJobObject(handle, 1)) throw new System.ComponentModel.Win32Exception();
        var elapsed = Stopwatch.StartNew();
        var accounting = new byte[48]; // JOBOBJECT_BASIC_ACCOUNTING_INFORMATION
        do
        {
            if (!QueryInformationJobObject(handle, 1, accounting, accounting.Length, 0))
                throw new System.ComponentModel.Win32Exception();
            if (BitConverter.ToUInt32(accounting, 40) == 0) return; // ActiveProcesses
            System.Threading.Thread.Sleep(25);
        } while (elapsed.ElapsedMilliseconds < 5000);
        throw new TimeoutException("Windows still reports active processes. Retry Stop.");
    }
    public void Dispose() => handle.Dispose();
}
