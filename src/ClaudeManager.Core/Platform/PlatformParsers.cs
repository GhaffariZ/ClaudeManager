using ClaudeManager.Core.Models;

namespace ClaudeManager.Core.Platform;

public sealed record PosixProcessEntry(int Pid, int ParentPid, string Command, string Args);

/// <summary>
/// Pure parsers for macOS and Linux diagnostic command outputs and /proc pseudo-files.
/// </summary>
public static class PlatformParsers
{
    public static HashSet<string> ParseMacOsScutilNwiInterfaces(string output)
    {
        var vpnIfaces = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string? currentIface = null;
        var hasReachable = false;

        foreach (var rawLine in output.Split(['\r', '\n']))
        {
            var trimmed = rawLine.Trim();
            if (trimmed.Contains(" : flags", StringComparison.Ordinal))
            {
                FlushCurrent();
                currentIface = trimmed.Split(':')[0].Trim();
                hasReachable = false;
                continue;
            }

            if (currentIface is not null &&
                trimmed.StartsWith("reach", StringComparison.OrdinalIgnoreCase) &&
                trimmed.Contains("Reachable", StringComparison.OrdinalIgnoreCase))
            {
                hasReachable = true;
            }
        }
        FlushCurrent();
        return vpnIfaces;

        void FlushCurrent()
        {
            if (currentIface is not null && hasReachable &&
                (currentIface.StartsWith("utun", StringComparison.OrdinalIgnoreCase) ||
                 currentIface.StartsWith("ipsec", StringComparison.OrdinalIgnoreCase) ||
                 currentIface.StartsWith("ppp", StringComparison.OrdinalIgnoreCase) ||
                 currentIface.StartsWith("wg", StringComparison.OrdinalIgnoreCase)))
            {
                vpnIfaces.Add(currentIface);
            }
        }
    }

    public static ProxyInfo ParseMacOsScutilProxy(string output)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var idx = line.IndexOf(':');
            if (idx <= 0) continue;
            var key = line[..idx].Trim();
            var val = line[(idx + 1)..].Trim();
            map[key] = val;
        }

        string? pac = map.TryGetValue("ProxyAutoConfigEnable", out var pacEn) && pacEn == "1" &&
                      map.TryGetValue("ProxyAutoConfigURLString", out var pacUrl)
            ? pacUrl
            : null;

        var endpoints = new List<string>();
        TryAddProxy(map, "HTTPSEnable", "HTTPSProxy", "HTTPSPort", "https", endpoints);
        TryAddProxy(map, "HTTPEnable", "HTTPProxy", "HTTPPort", "http", endpoints);
        TryAddProxy(map, "SOCKSEnable", "SOCKSProxy", "SOCKSPort", "socks5", endpoints);

        if (endpoints.Count > 0 || !string.IsNullOrWhiteSpace(pac))
        {
            return new ProxyInfo(true, endpoints.Count > 0 ? string.Join(", ", endpoints) : null, pac, "macOS System Proxy");
        }

        return new ProxyInfo(false, null, null, "None");

        static void TryAddProxy(
            Dictionary<string, string> m,
            string enableKey,
            string hostKey,
            string portKey,
            string scheme,
            List<string> dest)
        {
            if (m.TryGetValue(enableKey, out var en) && en == "1" &&
                m.TryGetValue(hostKey, out var host) && !string.IsNullOrWhiteSpace(host))
            {
                var port = m.TryGetValue(portKey, out var p) && !string.IsNullOrWhiteSpace(p) ? $":{p}" : "";
                dest.Add($"{scheme}://{host}{port}");
            }
        }
    }

    public static IReadOnlyList<PosixProcessEntry> ParsePosixPs(string output)
    {
        var list = new List<PosixProcessEntry>();
        foreach (var raw in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var trimmed = raw.TrimStart();
            if (trimmed.StartsWith("PID", StringComparison.OrdinalIgnoreCase)) continue;

            var parts = trimmed.Split((char[]?)null, 4, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3) continue;
            if (!int.TryParse(parts[0], out var pid) || !int.TryParse(parts[1], out var ppid)) continue;

            var comm = parts[2];
            var args = parts.Length >= 4 ? parts[3] : comm;
            list.Add(new PosixProcessEntry(pid, ppid, comm, args));
        }

        return list;
    }

    public static HashSet<string> ParseLinuxEstablishedTcpInodes(string procNetTcpContent)
    {
        var inodes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in procNetTcpContent.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var trimmed = line.TrimStart();
            if (trimmed.StartsWith("sl", StringComparison.OrdinalIgnoreCase)) continue;

            var cols = trimmed.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            // Col 3 is state ("01" = TCP_ESTABLISHED), Col 9 is inode
            if (cols.Length >= 10 && cols[3].Equals("01", StringComparison.OrdinalIgnoreCase) && cols[9] != "0")
            {
                inodes.Add(cols[9]);
            }
        }
        return inodes;
    }

    public static IReadOnlyList<string> ParseLaunchctlClaudeLabels(string output)
    {
        var labels = new List<string>();
        foreach (var line in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var cols = line.Split('\t', StringSplitOptions.RemoveEmptyEntries);
            if (cols.Length < 3) continue;
            var label = cols[2].Trim();
            if (IsClaudeServiceName(label))
            {
                labels.Add(label);
            }
        }
        return labels;
    }

    public static IReadOnlyList<string> ParseSystemdUserClaudeUnits(string output)
    {
        var units = new List<string>();
        foreach (var line in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var token = line.Trim().TrimStart('*', '●').Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            if (token is not null && token.EndsWith(".service", StringComparison.OrdinalIgnoreCase) && IsClaudeServiceName(token))
            {
                units.Add(token);
            }
        }
        return units;
    }

    public static bool IsClaudeServiceName(string value) =>
        value.Contains("claude", StringComparison.OrdinalIgnoreCase) ||
        value.Contains("anthropic", StringComparison.OrdinalIgnoreCase) ||
        value.Contains("cowork", StringComparison.OrdinalIgnoreCase);
}
