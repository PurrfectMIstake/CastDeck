using System.Text.RegularExpressions;

namespace CastDeck.Services;

/// <summary>Extracts a YouTube video id from common link formats.</summary>
public static class YouTubeLinkParser
{
    private static readonly Regex IdRegex = new("^[A-Za-z0-9_-]{11}$", RegexOptions.Compiled);

    private static readonly HashSet<string> YouTubeHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "youtube.com",
        "www.youtube.com",
        "m.youtube.com",
        "music.youtube.com",
        "youtu.be",
        "www.youtu.be",
        "youtube-nocookie.com",
        "www.youtube-nocookie.com",
    };

    public static bool TryParse(string? input, out string videoId)
    {
        return TryParse(input, out videoId, out _);
    }

    public static bool TryParse(string? input, out string videoId, out string canonicalUrl)
    {
        videoId = string.Empty;
        canonicalUrl = string.Empty;

        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        var text = input.Trim();
        if (IdRegex.IsMatch(text))
        {
            videoId = text;
            canonicalUrl = ToWatchUrl(videoId);
            return true;
        }

        var candidate = text.Contains("://", StringComparison.Ordinal) ? text : "https://" + text;
        if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri))
        {
            return false;
        }

        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
        {
            return false;
        }

        var host = uri.Host.TrimEnd('.');
        if (!YouTubeHosts.Contains(host))
        {
            return false;
        }

        string? id = null;
        if (host.Equals("youtu.be", StringComparison.OrdinalIgnoreCase) || host.Equals("www.youtu.be", StringComparison.OrdinalIgnoreCase))
        {
            id = FirstPathSegment(uri.AbsolutePath);
        }
        else
        {
            id = GetQueryValue(uri.Query, "v");
            if (string.IsNullOrEmpty(id))
            {
                var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
                if (segments.Length >= 2 && segments[0] is "shorts" or "live" or "embed" or "v" or "watch")
                {
                    id = segments[1];
                }
            }
        }

        if (string.IsNullOrEmpty(id) || !IdRegex.IsMatch(id))
        {
            return false;
        }

        videoId = id;
        canonicalUrl = ToWatchUrl(videoId);
        return true;
    }

    public static string ToWatchUrl(string videoId) => $"https://www.youtube.com/watch?v={videoId}";

    private static string? FirstPathSegment(string absolutePath)
    {
        var segments = absolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return segments.Length > 0 ? segments[0] : null;
    }

    private static string? GetQueryValue(string query, string key)
    {
        var trimmed = query.TrimStart('?');
        if (trimmed.Length == 0)
        {
            return null;
        }

        foreach (var pair in trimmed.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var equals = pair.IndexOf('=');
            var name = equals >= 0 ? pair[..equals] : pair;
            if (!name.Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var value = equals >= 0 ? pair[(equals + 1)..] : string.Empty;
            return Uri.UnescapeDataString(value.Replace('+', ' '));
        }

        return null;
    }
}
