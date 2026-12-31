using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace Mahjong.AndroidApp;

// A distinct CPython subinterpreter per seat keeps imported modules and globals separate.
internal sealed class PythonModule(string path, int timeout, CancellationToken token) : IPlayerModule
{
    int seat;
    bool started;

    public void Start(SeatConfig config, bool captureErrors = false)
    {
        token.ThrowIfCancellationRequested();
        seat = config.seat;
        PythonRuntime.Call("start", seat, path, timeout / 1000.0);
        started = true;
    }

    public Choice? Exchange(object message, CancellationToken cancellation = default)
    {
        token.ThrowIfCancellationRequested();
        cancellation.ThrowIfCancellationRequested();
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        string? response = PythonRuntime.Call("receive", seat, JsonSerializer.Serialize(message));
        if (System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds > timeout)
            throw new ModuleFailure("timeout", "Python AI timed out");
        token.ThrowIfCancellationRequested();
        cancellation.ThrowIfCancellationRequested();
        if (message is not Request request) return null;
        Choice choice;
        try { choice = Module.ParseResponse(response ?? "null", request); }
        catch (JsonException ex) { throw new ModuleFailure("invalid_json", ex.Message); }
        return choice;
    }

    public void Finish(object end)
    {
        if (!started) return;
        try { PythonRuntime.Call("receive", seat, JsonSerializer.Serialize(end)); }
        catch (ModuleFailure) { }
    }

    public void Dispose()
    {
        if (!started) return;
        started = false;
        PythonRuntime.Call("close", seat);
    }
}

internal static class PythonRuntime
{
    const string Library = "libpython3.14.so";
    static readonly object gate = new();
    static bool initialized;
    static string? home, bridge;
    static IntPtr homePointer;

    public static async Task PrepareAsync(CancellationToken token)
    {
        if (home != null) return;
        string abi = RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.Arm64 => "arm64-v8a",
            Architecture.X64 => "x86_64",
            _ => throw new PlatformNotSupportedException("Android Python は64ビット端末に対応します。")
        };
        string destination = Path.Combine(FileSystem.AppDataDirectory, "python-3.14.11-" + abi);
        string complete = Path.Combine(destination, "ready");
        if (!File.Exists(complete))
        {
            string library = Path.Combine(destination, "lib", "python3.14");
            Directory.CreateDirectory(library);
            using var stream = await FileSystem.OpenAppPackageFileAsync($"python/{abi}.zip");
            await Task.Run(() =>
            {
                token.ThrowIfCancellationRequested();
                using var archive = new ZipArchive(stream);
                archive.ExtractToDirectory(library, overwriteFiles: true);
                File.WriteAllText(complete, "3.14.11");
            }, token);
        }
        using var source = await FileSystem.OpenAppPackageFileAsync("python/bridge.py");
        using var reader = new StreamReader(source);
        bridge = await reader.ReadToEndAsync(token);
        home = destination;
    }

    public static string? Call(string operation, params object[] args)
    {
        lock (gate)
        {
            if (!initialized) Initialize();
            int gil = PyGILState_Ensure();
            try
            {
                string encoded = Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(args));
                Run($"import base64\n_bridge_result = dispatch('{operation}', *json.loads(base64.b64decode('{encoded}')))\n");
                IntPtr main = PyImport_AddModule("__main__");
                IntPtr result = PyObject_GetAttrString(main, "_bridge_result");
                if (result == IntPtr.Zero) throw new ModuleFailure("python", "Python AI の応答を取得できませんでした。");
                try
                {
                    string json = Marshal.PtrToStringUTF8(PyUnicode_AsUTF8(result))!;
                    using var doc = JsonDocument.Parse(json);
                    if (doc.RootElement.TryGetProperty("error", out var error))
                        throw new ModuleFailure(doc.RootElement.TryGetProperty("code", out var code) ? code.GetString() ?? "python" : "python", error.GetString() ?? "Python error");
                    return doc.RootElement.GetProperty("value").GetString();
                }
                finally { Py_DecRef(result); }
            }
            finally { PyGILState_Release(gil); }
        }
    }

    static void Initialize()
    {
        if (home == null || bridge == null) throw new InvalidOperationException("Python の準備が完了していません。");
        // Android wchar_t is UTF-32; CPython retains this pointer for the interpreter lifetime.
        byte[] wide = Encoding.UTF32.GetBytes(home + "\0");
        homePointer = Marshal.AllocHGlobal(wide.Length);
        Marshal.Copy(wide, 0, homePointer, wide.Length);
        Py_SetPythonHome(homePointer);
        Py_InitializeEx(0);
        Run(bridge);
        PyEval_SaveThread();
        initialized = true;
    }

    static void Run(string source)
    {
        if (PyRun_SimpleString(source) != 0) throw new ModuleFailure("python", "Python の実行に失敗しました。");
    }

    [DllImport(Library)] static extern void Py_SetPythonHome(IntPtr home);
    [DllImport(Library)] static extern void Py_InitializeEx(int installSignals);
    [DllImport(Library)] static extern IntPtr PyEval_SaveThread();
    [DllImport(Library)] static extern int PyGILState_Ensure();
    [DllImport(Library)] static extern void PyGILState_Release(int state);
    [DllImport(Library)] static extern int PyRun_SimpleString([MarshalAs(UnmanagedType.LPUTF8Str)] string source);
    [DllImport(Library)] static extern IntPtr PyImport_AddModule([MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport(Library)] static extern IntPtr PyObject_GetAttrString(IntPtr value, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport(Library)] static extern IntPtr PyUnicode_AsUTF8(IntPtr value);
    [DllImport(Library)] static extern void Py_DecRef(IntPtr value);
}
