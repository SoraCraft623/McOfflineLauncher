namespace McOfflineLauncher.Services;

public sealed record StartupOptions(
    string? LaunchVersion,
    bool DemoMode,
    string? DirectConnectServer)
{
    public static StartupOptions Empty { get; } = new(null, false, null);

    public static StartupOptions Parse(IReadOnlyList<string>? args)
    {
        if (args is null || args.Count == 0)
        {
            return Empty;
        }

        string? launchVersion = null;
        bool demoMode = false;
        string? server = null;

        for (int i = 0; i < args.Count; i++)
        {
            string arg = (args[i] ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(arg))
            {
                continue;
            }

            if (arg.Equals("--launch", StringComparison.OrdinalIgnoreCase) ||
                arg.Equals("-l", StringComparison.OrdinalIgnoreCase))
            {
                if (i + 1 < args.Count && !string.IsNullOrWhiteSpace(args[i + 1]))
                {
                    launchVersion = args[++i].Trim();
                }
            }
            else if (arg.StartsWith("--launch=", StringComparison.OrdinalIgnoreCase))
            {
                string val = arg["--launch=".Length..].Trim().Trim('"');
                if (!string.IsNullOrWhiteSpace(val))
                {
                    launchVersion = val;
                }
            }
            else if (arg.Equals("--demo", StringComparison.OrdinalIgnoreCase))
            {
                demoMode = true;
            }
            else if (arg.Equals("--server", StringComparison.OrdinalIgnoreCase))
            {
                if (i + 1 < args.Count && !string.IsNullOrWhiteSpace(args[i + 1]))
                {
                    server = args[++i].Trim();
                }
            }
            else if (arg.StartsWith("--server=", StringComparison.OrdinalIgnoreCase))
            {
                string val = arg["--server=".Length..].Trim().Trim('"');
                if (!string.IsNullOrWhiteSpace(val))
                {
                    server = val;
                }
            }
        }

        return new StartupOptions(launchVersion, demoMode, server);
    }
}
