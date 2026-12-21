using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;

static class Bundle
{
    [DllImport("cabinet.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern bool CreateDecompressor(uint algorithm, IntPtr options, out IntPtr handle);

    [DllImport("cabinet.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern bool Decompress(IntPtr handle, byte[] input, UIntPtr length, [Out] byte[] output, UIntPtr capacity, out UIntPtr written);

    [DllImport("cabinet.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern bool CloseDecompressor(IntPtr handle);

    public static MemoryStream Open()
    {
        using var resource = typeof(Bundle).Assembly.GetManifestResourceStream("Mahjong.Bundle")!;
        using var reader = new BinaryReader(resource);
        byte[] input = reader.ReadBytes(checked((int)resource.Length));
        const uint lzms = 5;
        if (!CreateDecompressor(lzms, IntPtr.Zero, out var handle)) throw new Win32Exception();
        try
        {
            var size = (UIntPtr)input.Length;
            if (Decompress(handle, input, size, Array.Empty<byte>(), UIntPtr.Zero, out var required)
                || Marshal.GetLastWin32Error() != 122) throw new Win32Exception();
            var output = new byte[checked((int)required.ToUInt64())];
            if (!Decompress(handle, input, size, output, required, out var written)) throw new Win32Exception();
            if (written != required) throw new InvalidDataException("内蔵データのサイズが一致しません。");
            return new MemoryStream(output, writable: false);
        }
        finally { CloseDecompressor(handle); }
    }
}
