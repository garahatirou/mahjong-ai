using System.Diagnostics;
using System.Text;

static class ModuleLaunch
{
    public static bool Absolute(string path)
    {
#if NETFRAMEWORK
        bool Slash(char c) => c is '\\' or '/';
        return path.Length >= 2 && Slash(path[0]) && Slash(path[1]) ||
            path.Length >= 3 && path[0] is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z')
                && path[1] == ':' && Slash(path[2]);
#else
        return Path.IsPathFullyQualified(path);
#endif
    }

    public static void Add(ProcessStartInfo info, string value)
    {
#if NETFRAMEWORK
        if (value == null || value.IndexOf('\0') >= 0) throw new ArgumentException("起動引数が不正です。");
        // Windows CRT: double backslashes preceding a literal or closing quote.
        var arg = new StringBuilder(info.Arguments);
        if (arg.Length > 0) arg.Append(' ');
        arg.Append('"');
        int slashes = 0;
        foreach (char c in value)
        {
            if (c == '\\') { slashes++; continue; }
            arg.Append('\\', c == '"' ? 2 * slashes + 1 : slashes).Append(c);
            slashes = 0;
        }
        info.Arguments = arg.Append('\\', 2 * slashes).Append('"').ToString();
#else
        info.ArgumentList.Add(value);
#endif
    }
}
