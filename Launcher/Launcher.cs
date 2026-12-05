using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;

internal static class Launcher
{
    [STAThread]
    private static int Main()
    {
        string directory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data");
        string executable = Path.Combine(directory, "InfoKiosk.exe");
        try
        {
            using (Process.Start(new ProcessStartInfo(executable)
            {
                WorkingDirectory = directory,
                UseShellExecute = false
            }))
                return 0;
        }
        catch (Win32Exception error)
        {
            MessageBox.Show("Не удалось запустить приложение:\n" + executable + "\n\n" + error.Message,
                "InfoKiosk", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }
}
