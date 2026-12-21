using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Linq;
using System.Text;
using System.Windows.Forms;

// The only input to this loader is the managed payload embedded at build time.
internal static class Program
{
    static readonly Dictionary<string, Lazy<Assembly>> modules = new(StringComparer.OrdinalIgnoreCase);

    static Assembly? Resolve(object sender, ResolveEventArgs args)
    {
        var requested = new AssemblyName(args.Name);
        return modules.TryGetValue(requested.Name, out var module) ? module.Value : null;
    }

    static Assembly Load(ZipArchiveEntry entry)
    {
        // A ZipArchive's stream position is shared between readers.
        byte[] data = new byte[checked((int)entry.Length)];
        lock (modules)
        {
            using var file = entry.Open();
            int length = 0;
            while (length < data.Length)
            {
                int n = file.Read(data, length, data.Length - length);
                if (n == 0) throw new EndOfStreamException(entry.Name);
                length += n;
            }
        }
        return Assembly.Load(data);
    }

    [STAThread]
    static int Main(string[] args)
    {
        bool cli = args.Length > 0 && args[0] is "--basic-ai" or "--strong-ai" or "--host";
        try
        {
            if (cli)
            {
                // A WinExe has redirected pipes but no console code page to change.
                var utf8 = new UTF8Encoding(false);
                Console.SetIn(new StreamReader(Console.OpenStandardInput(), utf8));
                Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), utf8) { AutoFlush = true });
                Console.SetError(new StreamWriter(Console.OpenStandardError(), utf8) { AutoFlush = true });
            }
            using var stream = Bundle.Open();
            using var bundle = new ZipArchive(stream, ZipArchiveMode.Read);
            foreach (var file in bundle.Entries)
            {
                if (Path.GetExtension(file.Name) is ".dll" or ".exe")
                    modules.Add(Path.GetFileNameWithoutExtension(file.Name), new Lazy<Assembly>(() => Load(file)));
            }
            AppDomain.CurrentDomain.AssemblyResolve += Resolve;
            AppContext.SetSwitch("Mahjong.SingleFile", true);
            if (!cli)
            {
                string ReadText(ZipArchiveEntry file)
                {
                    lock (modules)
                    {
                        using var reader = new StreamReader(file.Open(), Encoding.UTF8);
                        return reader.ReadToEnd();
                    }
                }
                AppDomain.CurrentDomain.SetData("Mahjong.Help", new Func<string>(() =>
                    ReadText(bundle.GetEntry("Readme.txt")!) + Environment.NewLine +
                    string.Join(Environment.NewLine, bundle.Entries
                        .Where(e => e.FullName.StartsWith("Notices/", StringComparison.Ordinal))
                        .Select(ReadText))));
            }
            string name = cli ? args[0] switch
            {
                "--basic-ai" => "Mahjong.BasicAI",
                "--strong-ai" => "Mahjong.StrongAI",
                _ => "Mahjong.Host"
            } : "Mahjong.Gui";
            if (cli) args = args.Skip(1).ToArray();
            var result = modules[name].Value.EntryPoint!.Invoke(null, new object[] { args });
            return result is int code ? code : Environment.ExitCode;
        }
        catch (Exception error)
        {
            string message = error.GetBaseException().Message;
            if (cli || args.Length != 0) Console.Error.WriteLine(message);
            else MessageBox.Show(message, "四人麻雀", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }
}
