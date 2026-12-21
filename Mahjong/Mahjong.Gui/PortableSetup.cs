using System.IO;
using System.Text.Json;

namespace Mahjong.Gui;

static class PortableSetup
{
    public static readonly bool SingleFile = AppContext.TryGetSwitch("Mahjong.SingleFile", out var single) && single;
    public static readonly string[] StrongArguments = ["--strong-ai"];
#if NETFRAMEWORK
    public static readonly string[] Arguments = SingleFile
        ? ["--basic-ai", "--config", "Config/basic.json"] : ["--config", "Config/basic.json"];
    static string PlayerExe => SingleFile
        ? Path.GetFileName(System.Reflection.Assembly.GetEntryAssembly()!.Location) : "Mahjong.BasicAI.exe";
#else
    public static readonly string[] Arguments = ["--basic-ai", "--config", "Config/basic.json"];
    static string PlayerExe => Path.GetFileName(Environment.ProcessPath!);
#endif
    public static string Module { get; private set; } = SingleFile ? "Mahjong.exe" : "App/Mahjong.Gui.exe";

    public static void Prepare()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        if (folder.Name.Equals("App", StringComparison.OrdinalIgnoreCase) && folder.Parent != null &&
            File.Exists(Path.Combine(folder.Parent.FullName, "Config", "portable.flag")))
        {
            Directory.SetCurrentDirectory(folder.Parent.FullName);
            Module = "App/" + PlayerExe;
            return;
        }

        // A standalone copy starts as an organizer. Never replace saved settings.
        Directory.SetCurrentDirectory(folder.FullName);
        Module = PlayerExe;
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
