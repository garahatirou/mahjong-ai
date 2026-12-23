using System.IO;
using System.Text.Json;

namespace Mahjong.Gui;

static class PortableSetup
{
    public static readonly bool SingleFile = AppContext.TryGetSwitch("Mahjong.SingleFile", out var single) && single;
    public static readonly string[] StrongArguments = SingleFile ? ["--strong-ai"] : [];
    public static string StrongModule { get; private set; } = "";
    public static bool HasStrong => SingleFile || (StrongModule.Length != 0 && File.Exists(StrongModule));
#if NETFRAMEWORK
    public static readonly string[] Arguments = SingleFile
        ? ["--basic-ai", "--config", "Config/basic.json"] : ["--config", "Config/basic.json"];
    static string PlayerExe => SingleFile
        ? Path.GetFileName(System.Reflection.Assembly.GetEntryAssembly()!.Location) : PackagedExe("Mahjong.BasicAI.exe");
#else
    public static readonly string[] Arguments = ["--basic-ai", "--config", "Config/basic.json"];
    static string PlayerExe => Path.GetFileName(Environment.ProcessPath!);
#endif
#if NETFRAMEWORK
    static string PackagedExe(string name) => File.Exists(Path.Combine(AppContext.BaseDirectory, "Lib", name))
        ? "Lib/" + name : name;
    public static string Module { get; private set; } = SingleFile ? "Mahjong.exe" : "App/" + PlayerExe;
#else
    public static string Module { get; private set; } = "App/Mahjong.Gui.exe";
#endif

    static string StrongExe =>
#if NETFRAMEWORK
        PackagedExe("Mahjong.StrongAI.exe");
#else
        "Mahjong.StrongAI.exe";
#endif

    public static Func<string>? Help()
    {
        if (SingleFile) return AppDomain.CurrentDomain.GetData("Mahjong.Help") as Func<string>;
#if NETFRAMEWORK
        string folder = AppContext.BaseDirectory;
        string readme = Path.Combine(folder, "Readme.txt");
        if (File.Exists(readme)) return () => File.ReadAllText(readme) + Environment.NewLine +
            string.Join(Environment.NewLine, Directory.GetFiles(Path.Combine(folder, "Notices"), "*.txt").OrderBy(x => x).Select(x => File.ReadAllText(x)));
#endif
        return null;
    }

    public static void Prepare()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        if (folder.Name.Equals("App", StringComparison.OrdinalIgnoreCase) && folder.Parent != null &&
            File.Exists(Path.Combine(folder.Parent.FullName, "Config", "portable.flag")))
        {
            Directory.SetCurrentDirectory(folder.Parent.FullName);
            Module = "App/" + PlayerExe;
            StrongModule = SingleFile ? Module : "App/" + StrongExe;
            return;
        }

        // A standalone copy starts as an organizer. Never replace saved settings.
        Directory.SetCurrentDirectory(folder.FullName);
        Module = PlayerExe;
        StrongModule = SingleFile ? Module : StrongExe;
        Directory.CreateDirectory("Config");
        Directory.CreateDirectory("Players");
        Directory.CreateDirectory("Results");
        WriteNew("Config/portable.flag", "");
        WriteNew("Config/organizer.flag", "");
        using var basic = typeof(PortableSetup).Assembly.GetManifestResourceStream("Mahjong.Basic.json")!;
        using var reader = new StreamReader(basic);
        WriteNew("Config/basic.json", reader.ReadToEnd());
        var players = Enumerable.Range(0, 4).Select(i => new SeatConfig(i, Module, Arguments)).ToArray();
        WriteNew(Program.DefaultConfig, JsonSerializer.Serialize(new Settings("test", 5000, players)
        {
            replay_directory = "Results"
        }, new JsonSerializerOptions { WriteIndented = true }));
    }

    static void WriteNew(string path, string text)
    {
        if (File.Exists(path)) return;
        using var writer = new StreamWriter(File.Open(path, FileMode.CreateNew, FileAccess.Write));
        writer.Write(text);
    }
}
