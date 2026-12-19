using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace CastDeck.Services;

/// <summary>Validation and normalization for LAN TV endpoints (IPv4 + port).</summary>
public static class EndpointUtil
{
    public const int DefaultAdbPort = 5555;

    public static bool IsValidIPv4(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var trimmed = value.Trim();
        if (!IPAddress.TryParse(trimmed, out var address) || address.AddressFamily != AddressFamily.InterNetwork)
        {
            return false;
        }

        // Reject shorthand forms such as "192.168.1" that IPAddress.TryParse accepts.
        return Regex.IsMatch(trimmed, @"^\d{1,3}(\.\d{1,3}){3}$") && trimmed.Split('.').All(part =>
        {
            return int.TryParse(part, out var octet) && octet is >= 0 and <= 255;
        });
    }

    public static bool TryNormalizeIPv4(string? value, out string host)
    {
        host = string.Empty;
        if (!IsValidIPv4(value))
        {
            return false;
        }

        host = IPAddress.Parse(value!.Trim()).ToString();
        return true;
    }

    public static bool TryParsePort(string? value, out int port)
    {
        port = 0;
        if (string.IsNullOrWhiteSpace(value) || !int.TryParse(value.Trim(), out var parsed))
        {
            return false;
        }

        if (parsed is < 1 or > 65535)
        {
            return false;
        }

        port = parsed;
        return true;
    }

    /// <summary>Normalizes an IPv4 endpoint. A missing port defaults to 5555.</summary>
    public static bool TryNormalizeEndpoint(string? input, out string endpoint, out string error, int defaultPort = DefaultAdbPort)
    {
        endpoint = string.Empty;
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(input))
        {
            error = "Enter the TV's IP address.";
            return false;
        }

        var text = input.Trim();
        if (text.Contains("://", StringComparison.Ordinal))
        {
            if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || !TryNormalizeIPv4(uri.Host, out var uriHost))
            {
                error = "Enter an IPv4 address, for example 192.168.1.42:5555.";
                return false;
            }

            var uriPort = uri.IsDefaultPort ? defaultPort : uri.Port;
            if (uriPort is < 1 or > 65535)
            {
                error = "Port must be between 1 and 65535.";
                return false;
            }

            endpoint = $"{uriHost}:{uriPort}";
            return true;
        }

        if (!text.Contains(':'))
        {
            if (!TryNormalizeIPv4(text, out var hostOnly))
            {
                error = "Enter a valid IPv4 address, for example 192.168.1.20.";
                return false;
            }

            endpoint = $"{hostOnly}:{defaultPort}";
            return true;
        }

        var parts = text.Split(':');
        if (parts.Length != 2 || !TryNormalizeIPv4(parts[0], out var host) || !TryParsePort(parts[1], out var port))
        {
            error = "Enter a valid IPv4 address and port, for example 192.168.1.42:5555.";
            return false;
        }

        endpoint = $"{host}:{port}";
        return true;
    }

    public static bool TryBuildHostPort(string? host, string? portText, out string hostPort, out string hostNormalized, out int port, out string error)
    {
        hostPort = string.Empty;
        hostNormalized = string.Empty;
        port = 0;
        error = string.Empty;

        if (!TryNormalizeIPv4(host, out hostNormalized))
        {
            error = "Enter a valid IPv4 address, for example 192.168.1.20.";
            return false;
        }

        if (!TryParsePort(portText, out port))
        {
            error = "Enter a port number between 1 and 65535.";
            return false;
        }

        hostPort = $"{hostNormalized}:{port}";
        return true;
    }
}
