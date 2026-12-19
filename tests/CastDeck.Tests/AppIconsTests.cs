using CastDeck.Models;
using CastDeck.Services;
using CastDeck.ViewModels;
using Xunit;

namespace CastDeck.Tests;

public sealed class AppIconsTests
{
    [Fact]
    public void EveryBuiltin_HasParseableIconGeometry()
    {
        foreach (var builtin in StreamingCatalog.Builtins)
        {
            Assert.False(string.IsNullOrWhiteSpace(builtin.IconPath), $"{builtin.Id} is missing icon data.");
            var geometry = AppIcons.TryParse(builtin.IconPath);
            Assert.NotNull(geometry);
            Assert.True(geometry!.Bounds.Width > 0 && geometry.Bounds.Height > 0, $"{builtin.Id} has empty bounds.");
            Assert.True(geometry.IsFrozen);
        }
    }

    [Fact]
    public void BuiltinLookup_MatchesCatalogIds()
    {
        foreach (var builtin in StreamingCatalog.Builtins)
        {
            Assert.Equal(builtin.IconPath, AppIcons.ForBuiltin(builtin.Id));
        }

        Assert.Null(AppIcons.ForBuiltin("does-not-exist"));
        Assert.Null(AppIcons.ForBuiltin(""));
        Assert.Null(AppIcons.ForBuiltin(null));
    }

    [Fact]
    public void CustomOptions_StartWithMonogramAndHaveUniqueParseableIcons()
    {
        var options = AppIcons.CustomOptions;

        Assert.Equal(string.Empty, options[0].Key);
        Assert.Equal("Monogram", options[0].Name);
        Assert.Null(options[0].Geometry);
        Assert.True(options[0].HasNoGeometry);
        Assert.False(options[0].HasGeometry);
        Assert.True(options.Count >= 10);

        Assert.Equal(options.Count, options.Select(o => o.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        foreach (var option in options.Skip(1))
        {
            Assert.False(string.IsNullOrWhiteSpace(option.Key));
            Assert.False(string.IsNullOrWhiteSpace(option.Name));
            Assert.True(option.HasGeometry, $"{option.Key} did not parse.");
            Assert.False(option.HasNoGeometry);
            Assert.NotNull(option.Geometry);
            Assert.True(option.Geometry!.Bounds.Width > 0 && option.Geometry.Bounds.Height > 0);
        }
    }

    [Theory]
    [InlineData("tv", "tv")]
    [InlineData("MOVIE", "movie")]
    [InlineData("  Music  ", "music")]
    [InlineData("unknown", "")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void NormalizeCustomKey_ReturnsCanonicalKeyOrEmpty(string? input, string expected)
    {
        Assert.Equal(expected, AppIcons.NormalizeCustomKey(input));
    }

    [Fact]
    public void ForCustom_ReturnsPathOnlyForKnownIcons()
    {
        Assert.NotNull(AppIcons.ForCustom("movie"));
        Assert.NotNull(AppIcons.ForCustom("MOVIE"));
        Assert.NotNull(AppIcons.ForCustom(" tv "));
        Assert.Null(AppIcons.ForCustom(""));
        Assert.Null(AppIcons.ForCustom("nope"));
        Assert.Null(AppIcons.ForCustom(null));
    }

    [Fact]
    public void TryParse_InvalidDataReturnsNull()
    {
        Assert.Null(AppIcons.TryParse(null));
        Assert.Null(AppIcons.TryParse(""));
        Assert.Null(AppIcons.TryParse("not a path"));
    }

    [Fact]
    public void TryParse_UsesNonzeroFillRule()
    {
        // Both squares wind the same way. Nonzero fills the centre (winding 2); even-odd leaves a hole.
        var nested = AppIcons.TryParse("M 2 2 L 22 2 L 22 22 L 2 22 Z M 8 8 L 16 8 L 16 16 L 8 16 Z");

        Assert.NotNull(nested);
        Assert.True(nested!.FillContains(new System.Windows.Point(12, 12)));
        Assert.False(nested.FillContains(new System.Windows.Point(1, 1)));
    }

    [Fact]
    public void ServiceViewModel_ExposesIconForBuiltinsAndCustomApps()
    {
        var youtube = new ServiceViewModel(StreamingCatalog.Builtins.First(b => b.Id == "youtube"));
        Assert.True(youtube.HasIcon);
        Assert.False(youtube.HasNoIcon);
        Assert.NotNull(youtube.IconGeometry);

        var monogram = new ServiceViewModel(new ServiceDefinition(
            "x", "X", "X", "#6EAEFF", new[] { "com.example.x" }, IsCustom: true));
        Assert.False(monogram.HasIcon);
        Assert.True(monogram.HasNoIcon);
        Assert.Null(monogram.IconGeometry);

        var withIcon = new ServiceViewModel(new ServiceDefinition(
            "x", "X", "X", "#6EAEFF", new[] { "com.example.x" }, IsCustom: true, IconPath: AppIcons.ForCustom("tv")));
        Assert.True(withIcon.HasIcon);
        Assert.NotNull(withIcon.IconGeometry);
    }

    [Fact]
    public void CreateCustomRecord_NormalizesIconKey()
    {
        var record = StreamingCatalog.CreateCustomRecord("Test App", "com.test.tvapp", Array.Empty<CustomAppRecord>(), " MOVIE ");
        Assert.Equal("movie", record.IconKey);

        var plain = StreamingCatalog.CreateCustomRecord("Plain App", "com.test.plain", Array.Empty<CustomAppRecord>());
        Assert.Null(plain.IconKey);

        var unknown = StreamingCatalog.CreateCustomRecord("Unknown Icon", "com.test.unknown", Array.Empty<CustomAppRecord>(), "not-an-icon");
        Assert.Null(unknown.IconKey);
    }

    [Fact]
    public void Combine_CarriesCustomIconPath()
    {
        var record = new CustomAppRecord
        {
            Id = "a",
            Name = "Movie App",
            Monogram = "MA",
            ColorHex = "#6EAEFF",
            Package = "com.example.movie",
            IconKey = "movie",
        };

        var combined = StreamingCatalog.Combine(new[] { record });
        var service = combined[^1];

        Assert.Equal(AppIcons.ForCustom("movie"), service.IconPath);
        Assert.NotNull(AppIcons.TryParse(service.IconPath));
    }
}
