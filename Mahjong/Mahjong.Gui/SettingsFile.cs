using System.IO;

namespace Mahjong.Gui;

static class SettingsFile
{
    public static void Replace(string temp, string path)
    {
#if NETFRAMEWORK
        if (File.Exists(path)) File.Replace(temp, path, null);
        else File.Move(temp, path);
#else
        File.Move(temp, path, true);
#endif
    }
}
