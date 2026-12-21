using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

// Build-time helper used by Pack.ps1. The launcher only needs the decompressor.
public static class MahjongCompressor
{
    [DllImport("cabinet.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern bool CreateCompressor(uint algorithm, IntPtr options, out IntPtr handle);

    [DllImport("cabinet.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern bool Compress(IntPtr handle, byte[] input, UIntPtr length, [Out] byte[] output, UIntPtr capacity, out UIntPtr written);

    [DllImport("cabinet.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern bool CloseCompressor(IntPtr handle);

    public static byte[] Encode(byte[] input)
    {
        const uint lzms = 5;
        if (!CreateCompressor(lzms, IntPtr.Zero, out var handle)) throw new Win32Exception();
        try
        {
            var size = (UIntPtr)input.Length;
            if (Compress(handle, input, size, Array.Empty<byte>(), UIntPtr.Zero, out var required)
                || Marshal.GetLastWin32Error() != 122) throw new Win32Exception();
            var output = new byte[checked((int)required.ToUInt64())];
            if (!Compress(handle, input, size, output, required, out var written)) throw new Win32Exception();
            Array.Resize(ref output, checked((int)written.ToUInt64()));
            return output;
        }
        finally { CloseCompressor(handle); }
    }
}
