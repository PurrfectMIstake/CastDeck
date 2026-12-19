using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using CastDeck.Models;
using Zeroconf;

namespace CastDeck.Services;

/// <summary>Finds Android TV and ADB debugging endpoints using mDNS and a bounded port scan.</summary>
public sealed class DiscoveryService
{
    private const string AdbConnectService = "_adb-tls-connect._tcp.local.";
    private const string AdbPairingService = "_adb-tls-pairing._tcp.local.";
    private const string AdbLegacyService = "_adb._tcp.local.";
    private const string AndroidTvRemoteService = "_androidtvremote2._tcp.local.";

    private static readonly (string Service, DiscoveryKind Kind)[] MdnsServices =
    {
        (AdbConnectService, DiscoveryKind.AdbConnect),
        (AdbPairingService, DiscoveryKind.AdbPairing),
        (AdbLegacyService, DiscoveryKind.AdbLegacy),
        (AndroidTvRemoteService, DiscoveryKind.AndroidTvRemote),
    };

    private readonly LogService _log;

    public DiscoveryService(LogService log)
    {
        _log = log;
    }

    public async Task<IReadOnlyList<DiscoveredEndpoint>> DiscoverMdnsAsync(CancellationToken ct = default)
    {
        var serviceTypes = MdnsServices.Select(entry => entry.Service).ToArray();
        var endpoints = await ResolveServicesAsync(serviceTypes, TimeSpan.FromSeconds(2), ct).ConfigureAwait(false);

        return endpoints
            .GroupBy(e => $"{e.Kind}|{e.Host}|{e.Port}", StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .OrderBy(e => e.Kind)
            .ThenBy(e => e.Host, StringComparer.OrdinalIgnoreCase)
            .ThenBy(e => e.Port)
            .ToList();
    }

    /// <summary>Probes port 5555 in the local IPv4 subnet for TVs using classic network debugging.</summary>
    public async Task<IReadOnlyList<DiscoveredEndpoint>> ScanLegacyAsync(CancellationToken ct = default)
    {
        var hosts = GetSubnetHosts();
        var found = new ConcurrentBag<DiscoveredEndpoint>();

        try
        {
            await Parallel.ForEachAsync(
                hosts,
                new ParallelOptions { MaxDegreeOfParallelism = 48, CancellationToken = ct },
                async (ip, token) =>
                {
                    if (await IsPortOpenAsync(ip, EndpointUtil.DefaultAdbPort, 280, token).ConfigureAwait(false))
                    {
                        found.Add(new DiscoveredEndpoint(
                            ip.ToString(),
                            EndpointUtil.DefaultAdbPort,
                            DiscoveryKind.AdbLegacy,
                            "ADB endpoint",
                            "_adb._tcp (port scan)"));
                    }
                }).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _log.Debug($"Legacy ADB scan failed: {ex.Message}");
        }

        return found
            .OrderBy(e => IPAddress.Parse(e.Host).GetAddressBytes()[3])
            .ToList();
    }

    /// <summary>Tries to discover the ADB connect port for a TV after pairing.</summary>
    public async Task<int?> FindConnectPortAsync(string host, CancellationToken ct = default)
    {
        if (!EndpointUtil.TryNormalizeIPv4(host, out var normalizedHost))
        {
            return null;
        }

        var results = await ResolveServicesAsync(new[] { AdbConnectService, AdbLegacyService }, TimeSpan.FromSeconds(2.5), ct).ConfigureAwait(false);
        var match = results.FirstOrDefault(e =>
            e.Kind == DiscoveryKind.AdbConnect &&
            e.Host.Equals(normalizedHost, StringComparison.OrdinalIgnoreCase) &&
            e.Port > 0);
        if (match is not null)
        {
            return match.Port;
        }

        match = results.FirstOrDefault(e =>
            e.Kind == DiscoveryKind.AdbLegacy &&
            e.Host.Equals(normalizedHost, StringComparison.OrdinalIgnoreCase) &&
            e.Port > 0);
        if (match is not null)
        {
            return match.Port;
        }

        if (await IsPortOpenAsync(IPAddress.Parse(normalizedHost), EndpointUtil.DefaultAdbPort, 350, ct).ConfigureAwait(false))
        {
            return EndpointUtil.DefaultAdbPort;
        }

        return null;
    }

    public static IReadOnlyList<string> GetLocalIPv4Addresses()
    {
        var results = new List<string>();
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up ||
                    nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                {
                    continue;
                }

                foreach (var unicast in nic.GetIPProperties().UnicastAddresses)
                {
                    if (unicast.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(unicast.Address))
                    {
                        results.Add(unicast.Address.ToString());
                    }
                }
            }
        }
        catch
        {
            // Fall through with an empty list.
        }

        return results.Distinct().ToList();
    }

    /// <summary>
    /// Sends one mDNS query containing every requested service type and classifies each response.
    /// Zeroconf serializes lookups behind a process-wide lock, so a single multi-question scan is
    /// faster (and much lighter on the network) than one sequential lookup per service type.
    /// </summary>
    private async Task<IReadOnlyList<DiscoveredEndpoint>> ResolveServicesAsync(IReadOnlyList<string> serviceTypes, TimeSpan scanTime, CancellationToken ct)
    {
        var endpoints = new List<DiscoveredEndpoint>();
        try
        {
            var hosts = await ZeroconfResolver.ResolveAsync(
                serviceTypes,
                scanTime,
                retries: 1, // Zeroconf rejects 0; one attempt equals a single scan for scanTime.
                retryDelayMilliseconds: 250,
                callback: null,
                cancellationToken: ct).ConfigureAwait(false);

            foreach (var host in hosts)
            {
                if (host.Services is null)
                {
                    continue;
                }

                var addresses = new List<string>();
                if (host.IPAddresses is not null)
                {
                    foreach (var address in host.IPAddresses)
                    {
                        if (EndpointUtil.TryNormalizeIPv4(address, out var normalized))
                        {
                            addresses.Add(normalized);
                        }
                    }
                }

                if (addresses.Count == 0 && EndpointUtil.TryNormalizeIPv4(host.IPAddress, out var single))
                {
                    addresses.Add(single);
                }

                if (addresses.Count == 0)
                {
                    continue;
                }

                var distinctAddresses = addresses.Distinct().ToList();
                foreach (var service in host.Services.Values)
                {
                    if (service.Port is not (> 0 and <= 65535))
                    {
                        continue;
                    }

                    var classified = ClassifyService(service);
                    if (classified is null)
                    {
                        continue;
                    }

                    var (kind, serviceType) = classified.Value;
                    var displayName = string.IsNullOrWhiteSpace(host.DisplayName) ? distinctAddresses[0] : host.DisplayName;
                    foreach (var address in distinctAddresses)
                    {
                        endpoints.Add(new DiscoveredEndpoint(address, service.Port, kind, displayName, serviceType));
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Cancellation is expected when the window closes.
        }
        catch (Exception ex)
        {
            _log.Debug($"mDNS lookup for {string.Join(", ", serviceTypes)} failed: {ex.Message}");
        }

        return endpoints;
    }

    private static (DiscoveryKind Kind, string ServiceType)? ClassifyService(IService service)
    {
        foreach (var (mdnsService, kind) in MdnsServices)
        {
            if (ServiceMatches(service, mdnsService))
            {
                return (kind, mdnsService);
            }
        }

        return null;
    }

    private static bool ServiceMatches(IService service, string serviceType)
    {
        var expected = serviceType.TrimEnd('.');
        return Matches(service.ServiceName, expected) || Matches(service.Name, expected);

        static bool Matches(string? value, string expected) =>
            !string.IsNullOrWhiteSpace(value) &&
            (value.TrimEnd('.').Equals(expected, StringComparison.OrdinalIgnoreCase) ||
             value.Contains(expected, StringComparison.OrdinalIgnoreCase));
    }

    private static IReadOnlyList<IPAddress> GetSubnetHosts()
    {
        var hosts = new HashSet<string>(StringComparer.Ordinal);
        var ownAddresses = new HashSet<string>(StringComparer.Ordinal);

        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up ||
                    nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                {
                    continue;
                }

                var properties = nic.GetIPProperties();
                foreach (var unicast in properties.UnicastAddresses)
                {
                    if (unicast.Address.AddressFamily != AddressFamily.InterNetwork ||
                        IPAddress.IsLoopback(unicast.Address) ||
                        unicast.IPv4Mask is null)
                    {
                        continue;
                    }

                    ownAddresses.Add(unicast.Address.ToString());

                    // Scan the local /24 (bounded to 254 probes) regardless of wider masks.
                    var bytes = unicast.Address.GetAddressBytes();
                    for (var last = 1; last <= 254; last++)
                    {
                        if (last == bytes[3])
                        {
                            continue;
                        }

                        hosts.Add($"{bytes[0]}.{bytes[1]}.{bytes[2]}.{last}");
                    }
                }
            }
        }
        catch
        {
            // Return whatever candidates were gathered.
        }

        return hosts
            .Where(h => !ownAddresses.Contains(h))
            .Select(IPAddress.Parse)
            .ToList();
    }

    private static async Task<bool> IsPortOpenAsync(IPAddress address, int port, int timeoutMs, CancellationToken ct)
    {
        using var client = new TcpClient();
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(timeoutMs);
        try
        {
            await client.ConnectAsync(address, port, timeoutCts.Token).ConfigureAwait(false);
            return client.Connected;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return false;
        }
    }
}
