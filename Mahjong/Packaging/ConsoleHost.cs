// Console entry point for the portable edition. Built with the .NET Framework compiler
// supplied by Windows. The GUI and all four AI processes run directly from the bundle.
using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;

static class ConsoleHost
{
    static int Main()
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        // Preserve the original quoting of arguments including spaces in replay paths.
        string line = Environment.CommandLine.TrimStart();
        int end = line.StartsWith("\"") ? line.IndexOf('"', 1) + 1 : line.IndexOfAny(new[] { ' ', '\t' });
        string args = end < 0 ? "" : line.Substring(end).TrimStart();
#if NET48
        const string app = "Mahjong.exe";
#else
        const string app = "Mahjong.Gui.exe";
#endif
        var info = new ProcessStartInfo(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, app), "--host " + args)
        {
            UseShellExecute = false,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        using (var child = Process.Start(info))
        {
            var output = child.StandardOutput.BaseStream.CopyToAsync(Console.OpenStandardOutput());
            var errors = child.StandardError.BaseStream.CopyToAsync(Console.OpenStandardError());
            Task.Run(delegate {
                try
                {
                    using (var input = new StreamWriter(child.StandardInput.BaseStream, new UTF8Encoding(false)) { AutoFlush = true })
                    {
                        string text;
                        while ((text = Console.ReadLine()) != null) input.WriteLine(text);
                    }
                }
                catch (IOException) { }
                catch (InvalidOperationException) { }
            });
            child.WaitForExit();
            Task.WaitAll(output, errors);
            return child.ExitCode;
        }
    }
}
