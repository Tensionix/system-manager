using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;

// Audion Dev Manager - launcher.
//
// Start.exe in the project root starts the program, App\AudionSystemManager.exe (Avalonia, self-contained), as the user: the program asks
// administrator rights itself, only for an install for the whole machine, through the UAC prompt of that installer.
//
// Compiled by builder_main.cmd [02] with the csc.exe of .NET Framework, so it needs nothing installed and stays C# 5.
internal static class StartLauncher
{
    [STAThread]
    private static int Main(string[] args)
    {
        string root = AppDomain.CurrentDomain.BaseDirectory.TrimEnd(
            Path.DirectorySeparatorChar,
            Path.AltDirectorySeparatorChar);
        string program = Path.Combine(Path.Combine(root, "App"), "AudionSystemManager.exe");

        // Called by the builder to prove the pieces are in place without opening a window.
        if (args.Length == 1 && string.Equals(args[0], "--self-test", StringComparison.OrdinalIgnoreCase))
        {
            return File.Exists(program) ? 0 : 1;
        }

        if (!File.Exists(program))
        {
            ShowError("App\\AudionSystemManager.exe was not found next to Start.exe.\r\n" +
                      "Build it with builder_main.cmd, step [01] BUILD APP.\r\n\r\n" +
                      "Рядом со Start.exe нет App\\AudionSystemManager.exe.\r\n" +
                      "Соберите программу: builder_main.cmd, шаг [01] BUILD APP.");
            return 2;
        }

        try
        {
            ProcessStartInfo startInfo = new ProcessStartInfo();
            startInfo.FileName = program;
            startInfo.WorkingDirectory = root;
            startInfo.UseShellExecute = true;
            using (Process.Start(startInfo))
            {
            }
            return 0;
        }
        catch (Exception exception)
        {
            Win32Exception win32 = exception as Win32Exception;
            if (win32 == null || win32.NativeErrorCode != 1223)
            {
                ShowError("Could not start Audion Dev Manager.\r\n\r\nНе удалось запустить Audion Dev Manager.\r\n\r\n" + exception.Message);
            }
            return 1;
        }
    }

    private static void ShowError(string message)
    {
        MessageBox.Show(message, "Audion Dev Manager", MessageBoxButtons.OK, MessageBoxIcon.Error);
    }
}
