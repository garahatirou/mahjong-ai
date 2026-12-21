#if NETFRAMEWORK
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

// One job per seat. Close the last handle to release blocked pipes even if
// the module has already exited and a descendant inherited its handles.
sealed class ModuleJob : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    struct ExtendedLimits
    {
        public long ProcessTime, JobTime;
        public uint Flags;
        public UIntPtr MinWorkingSet, MaxWorkingSet;
        public uint ProcessLimit;
        public UIntPtr Affinity;
        public uint Priority, Scheduling;
        public ulong ReadOps, WriteOps, OtherOps, ReadBytes, WriteBytes, OtherBytes;
        public UIntPtr ProcessMemory, JobMemory, PeakProcessMemory, PeakJobMemory;
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern SafeFileHandle CreateJobObject(IntPtr attributes, string? name);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetInformationJobObject(SafeFileHandle job, int type, ref ExtendedLimits limits, int size);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool AssignProcessToJobObject(SafeFileHandle job, IntPtr process);

    readonly SafeFileHandle handle = CreateJobObject(IntPtr.Zero, null);
    public ModuleJob()
    {
        const uint killOnClose = 0x2000;
        const int extendedLimitInformation = 9;
        var limits = new ExtendedLimits { Flags = killOnClose };
        if (handle.IsInvalid || !SetInformationJobObject(handle, extendedLimitInformation,
            ref limits, Marshal.SizeOf(typeof(ExtendedLimits))))
        {
            var error = new Win32Exception();
            handle.Dispose();
            throw error;
        }
    }

    public void Attach(Process process)
    {
        if (!AssignProcessToJobObject(handle, process.Handle))
        {
            var error = new Win32Exception();
            if (!process.HasExited) throw error;
        }
    }

    public void Dispose() => handle.Dispose();
}
#endif
