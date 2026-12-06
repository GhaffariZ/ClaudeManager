using System.Text;
using ClaudeManager.Core.Updates;
using ClaudeManager.Ui;
using Spectre.Console;

namespace ClaudeManager;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        GitHubReleaseUpdater.CleanupStaleUpdateBackups(Environment.ProcessPath);

        try
        {
            Console.OutputEncoding = Encoding.UTF8;
            Console.InputEncoding = Encoding.UTF8;
        }
        catch
        {
            // Ignore in non-TTY redirected hosts
        }

        if (Environment.GetEnvironmentVariable("FORCE_COLOR") == "1")
        {
            AnsiConsole.Console = AnsiConsole.Create(new AnsiConsoleSettings
            {
                Ansi = AnsiSupport.Yes,
                ColorSystem = ColorSystemSupport.TrueColor
            });
            AnsiConsole.Profile.Width = 96;
        }

        if (args.Length == 0 ||
            args[0].Equals("menu", StringComparison.OrdinalIgnoreCase) ||
            args[0].Equals("ui", StringComparison.OrdinalIgnoreCase))
        {
            var configPath = ReadOption(args, "--config");
            return await InteractiveMenu.RunAsync(configPath).ConfigureAwait(false);
        }

        return await CliRunner.RunAsync(args).ConfigureAwait(false);
    }

    internal static string? ReadOption(string[] args, string key)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (args[i].Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                return args[i + 1];
            }
        }
        return null;
    }
}
