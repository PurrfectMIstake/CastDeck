using CastDeck.Services;
using Xunit;

namespace CastDeck.Tests;

public class YouTubeLinkParserTests
{
    private const string ExpectedId = "dQw4w9WgXcQ";
    private const string ExpectedUrl = "https://www.youtube.com/watch?v=dQw4w9WgXcQ";

    [Theory]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("http://www.youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ&t=42s")]
    [InlineData("https://www.youtube.com/watch?list=PL123&v=dQw4w9WgXcQ&index=2")]
    [InlineData("https://www.youtube.com/watch?feature=share&v=dQw4w9WgXcQ")]
    [InlineData("https://m.youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://music.youtube.com/watch?v=dQw4w9WgXcQ&list=RDAMVM")]
    [InlineData("https://youtu.be/dQw4w9WgXcQ")]
    [InlineData("https://youtu.be/dQw4w9WgXcQ?si=abc123&t=10")]
    [InlineData("https://www.youtu.be/dQw4w9WgXcQ")]
    [InlineData("youtu.be/dQw4w9WgXcQ")]
    [InlineData("www.youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/shorts/dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/shorts/dQw4w9WgXcQ?feature=share")]
    [InlineData("https://www.youtube.com/live/dQw4w9WgXcQ?feature=share")]
    [InlineData("https://www.youtube.com/embed/dQw4w9WgXcQ")]
    [InlineData("https://www.youtube-nocookie.com/embed/dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/v/dQw4w9WgXcQ")]
    [InlineData("dQw4w9WgXcQ")]
    [InlineData("  https://www.youtube.com/watch?v=dQw4w9WgXcQ  ")]
    [InlineData("HTTPS://WWW.YOUTUBE.COM/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com./watch?v=dQw4w9WgXcQ")]
    public void TryParse_AcceptsSupportedLinkFormats(string input)
    {
        var ok = YouTubeLinkParser.TryParse(input, out var videoId, out var canonicalUrl);

        Assert.True(ok);
        Assert.Equal(ExpectedId, videoId);
        Assert.Equal(ExpectedUrl, canonicalUrl);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not a youtube link")]
    [InlineData("https://vimeo.com/123456789")]
    [InlineData("https://www.youtube.com/watch?v=short")]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQextra")]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXc!")]
    [InlineData("https://youtu.be/")]
    [InlineData("https://youtu.be/short")]
    [InlineData("https://www.youtube.com/playlist?list=PL1234567890")]
    [InlineData("https://www.youtube.com/channel/UC1234567890")]
    [InlineData("https://www.youtube.com/@somechannel")]
    [InlineData("ftp://youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("javascript:alert(1)")]
    [InlineData("https://evil.com/youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://youtube.com.evil.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/watch?v=")]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ%20")]
    public void TryParse_RejectsInvalidInput(string? input)
    {
        var ok = YouTubeLinkParser.TryParse(input, out var videoId, out var canonicalUrl);

        Assert.False(ok);
        Assert.Equal(string.Empty, videoId);
        Assert.Equal(string.Empty, canonicalUrl);
    }

    [Fact]
    public void TryParse_TwoArgumentOverloadMatches()
    {
        Assert.True(YouTubeLinkParser.TryParse("https://youtu.be/dQw4w9WgXcQ", out var videoId));
        Assert.Equal(ExpectedId, videoId);
    }

    [Fact]
    public void ToWatchUrl_BuildsCanonicalWatchUrl()
    {
        Assert.Equal(ExpectedUrl, YouTubeLinkParser.ToWatchUrl(ExpectedId));
    }

    [Fact]
    public void TryParse_AcceptsIdsContainingHyphenAndUnderscore()
    {
        Assert.True(YouTubeLinkParser.TryParse("abc-_123XYZ", out var videoId, out var url));
        Assert.Equal("abc-_123XYZ", videoId);
        Assert.Equal("https://www.youtube.com/watch?v=abc-_123XYZ", url);
    }
}
