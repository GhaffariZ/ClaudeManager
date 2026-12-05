using System.Runtime.InteropServices;
using System.Text;

namespace ClaudeManager;

/// <summary>
/// Attaches the parent terminal console on Windows when CLI arguments are provided
/// so a single WinExe binary behaves cleanly both as a silent-launch GUI and a CLI tool.
/// </summary>
internal static class ConsoleHost
{
    private const uint AttachParentProcess = 0xFFFFFFFF;

    public static void EnsureAttached()
    {
        if (OperatingSystem.IsWindows() && !Console.IsOutputRedirected)
        {
            AttachConsole(AttachParentProcess);
        }

        try
        {
            Console.OutputEncoding = Encoding.UTF8;
            Console.InputEncoding = Encoding.UTF8;
        }
        catch
        {
            // Ignore when terminal handles are unavailable
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AttachConsole(uint dwProcessId);
}
