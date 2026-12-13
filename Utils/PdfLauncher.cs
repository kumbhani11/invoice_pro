using System.Diagnostics;
using System.Runtime.InteropServices;

namespace InvoicePro.Utils;

/// <summary>
/// Opens a PDF file in the system viewer.
/// On Linux, uses xdg-open with stderr redirected to /dev/null
/// so GVFS/dbus warnings from Evince don't appear in the console.
/// </summary>
public static class PdfLauncher
{
    public static void Open(string pdfPath)
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
        {
            var psi = new ProcessStartInfo("xdg-open", $"\"{pdfPath}\"")
            {
                UseShellExecute        = false,
                RedirectStandardError  = true,   // swallow GVFS/dbus warnings
                RedirectStandardOutput = false,
                CreateNoWindow         = true
            };
            var proc = Process.Start(psi);
            // Read and discard stderr asynchronously so the process never blocks
            proc?.BeginErrorReadLine();
        }
        else
        {
            // Windows / macOS — UseShellExecute works cleanly
            Process.Start(new ProcessStartInfo(pdfPath) { UseShellExecute = true });
        }
    }
}
