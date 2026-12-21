using Microsoft.Win32;

static class EnvironmentCheck
{
    public static bool Inspect(Action<string> log)
    {
        using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var windows = machine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
        using var framework = machine.OpenSubKey(@"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full");
        int build = Convert.ToInt32(windows?.GetValue("CurrentBuild"));
        int release = Convert.ToInt32(framework?.GetValue("Release"));
        bool client = windows?.GetValue("InstallationType") as string == "Client";
        log($"OS  {windows?.GetValue("EditionID")}  {windows?.GetValue("DisplayVersion")}  Build {build}");
        log($".NET Framework  {framework?.GetValue("Version")}  Release {release}");
        if (!client || build < 22000 || release < 528040)
            throw new InvalidOperationException("Windows 11と.NET Framework 4.8以上が必要です。");

        var versions = new SortedSet<string>();
        foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
        {
            using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
            foreach (var arch in new[] { "x86", "x64", "arm64" })
            {
                using var shared = root.OpenSubKey($@"SOFTWARE\dotnet\Setup\InstalledVersions\{arch}\sharedfx");
                if (shared == null) continue;
                foreach (string name in shared.GetSubKeyNames())
                {
                    using var fx = shared.OpenSubKey(name);
                    if (fx != null) foreach (string version in fx.GetValueNames()) versions.Add(version);
                }
            }
        }
        var roots = new List<string>();
        foreach (var variable in new[] { "ProgramW6432", "ProgramFiles", "ProgramFiles(x86)" })
        {
            string? basePath = Environment.GetEnvironmentVariable(variable);
            if (!string.IsNullOrEmpty(basePath)) roots.Add(Path.Combine(basePath, "dotnet"));
        }
        roots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".dotnet"));
        foreach (var variable in new[] { "DOTNET_ROOT", "DOTNET_ROOT_X64", "DOTNET_ROOT_X86", "DOTNET_ROOT_ARM64" })
        {
            var value = Environment.GetEnvironmentVariable(variable);
            if (!string.IsNullOrEmpty(value)) roots.Add(value);
        }
        roots.AddRange((Environment.GetEnvironmentVariable("PATH") ?? "").Split(';')
            .Select(x => x.Trim().Trim('"')).Where(x => x.Length > 0 && Path.IsPathRooted(x)));
        bool found = false;
        foreach (var path in roots.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!File.Exists(Path.Combine(path, "dotnet.exe"))) continue;
            found = true;
            string shared = Path.Combine(path, "shared", "Microsoft.NETCore.App");
            if (Directory.Exists(shared))
                foreach (var folder in Directory.GetDirectories(shared)) versions.Add(Path.GetFileName(folder));
        }
        log("追加の.NETランタイム  " + (versions.Count > 0 ? string.Join(", ", versions) :
            found ? "dotnet.exe を検出" : "検出なし"));
        return !found && versions.Count == 0;
    }
}
