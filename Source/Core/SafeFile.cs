using System;
using System.IO;
using System.Text;

namespace AudionSystemManager.Core;

/// <summary>Writes a file through a neighbour and a rename, so a crash never leaves half a file.</summary>
public static class SafeFile
{
    static readonly UTF8Encoding Utf8 = new(false);

    public static void WriteAllText(string path, string text)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var temp = path + ".tmp";
        File.WriteAllText(temp, text, Utf8);
        File.Move(temp, path, true);
    }
}
