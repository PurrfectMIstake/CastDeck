using CastDeck.Models;
using CastDeck.Services;
using Xunit;

namespace CastDeck.Tests;

public class StreamingCatalogTests
{
    private static readonly string[] CustomPalette =
    {
        "#6EAEFF", "#F59E6C", "#B58CFF", "#5CE1C3", "#FF8FA3", "#FFD166", "#7CD992", "#F78BD8",
    };

    [Fact]
    public void Builtins_ContainsExpectedStreamingServices()
    {
        var names = StreamingCatalog.Builtins.Select(b => b.Name).ToList();

        Assert.Equal(16, StreamingCatalog.Builtins.Count);
        Assert.Equal(StreamingCatalog.Builtins.Count, StreamingCatalog.Builtins.Select(b => b.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(StreamingCatalog.YouTubeId, StreamingCatalog.Builtins[0].Id);
        Assert.Contains("YouTube", names);
        Assert.Contains("Netflix", names);
        Assert.Contains("Disney+", names);
        Assert.Contains("Prime Video", names);
        Assert.Contains("Max", names);
        Assert.Contains("Hulu", names);
        Assert.Contains("Apple TV", names);
    }

    [Fact]
    public void Builtins_AreWellFormed()
    {
        foreach (var builtin in StreamingCatalog.Builtins)
        {
            Assert.False(builtin.IsCustom);
            Assert.False(string.IsNullOrWhiteSpace(builtin.Id));
            Assert.False(string.IsNullOrWhiteSpace(builtin.Name));
            Assert.False(string.IsNullOrWhiteSpace(builtin.Monogram));
            Assert.Matches("^#[0-9A-Fa-f]{6}$", builtin.ColorHex);
            Assert.NotEmpty(builtin.Packages);
            Assert.All(builtin.Packages, p => Assert.True(StreamingCatalog.IsValidPackage(p), $"Invalid package '{p}' in {builtin.Name}"));
            Assert.Equal(builtin.Packages[0], builtin.PrimaryPackage);
            Assert.Equal(string.Join(", ", builtin.Packages), builtin.PackageLabel);
        }
    }

    [Fact]
    public void Builtins_UseDistinctLaunchPackages()
    {
        var allPackages = StreamingCatalog.Builtins.SelectMany(b => b.Packages).ToList();
        Assert.Equal(allPackages.Count, allPackages.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void Combine_AppendsCustomAppsAfterBuiltins()
    {
        var custom = new[]
        {
            new CustomAppRecord { Id = "abc", Name = "Curiosity Stream", Monogram = "CS", ColorHex = "#5CE1C3", Package = "com.curiositystream.androidtv", IconKey = "movie" },
            new CustomAppRecord { Id = "def", Name = "Broken", Monogram = "BR", ColorHex = "#6EAEFF", Package = "  " },
        };

        var combined = StreamingCatalog.Combine(custom);

        Assert.Equal(StreamingCatalog.Builtins.Count + 1, combined.Count);
        var added = combined[^1];
        Assert.True(added.IsCustom);
        Assert.Equal("custom:abc", added.Id);
        Assert.Equal("Curiosity Stream", added.Name);
        Assert.Equal(new[] { "com.curiositystream.androidtv" }, added.Packages);
        Assert.Equal(AppIcons.ForCustom("movie"), added.IconPath);
        Assert.DoesNotContain(combined, s => s.Name == "Broken");
    }

    [Theory]
    [InlineData("com.example.tvapp", true)]
    [InlineData("tv.pluto.android", true)]
    [InlineData("a.b", true)]
    [InlineData("com.curiositystream.androidtv", true)]
    [InlineData("com.example_app.two", true)]
    [InlineData(" com.example.tvapp ", true)]
    [InlineData("single", false)]
    [InlineData("1com.example", false)]
    [InlineData("com..example", false)]
    [InlineData("com.example.", false)]
    [InlineData(".com.example", false)]
    [InlineData("com.exa mple", false)]
    [InlineData("com.example-app", false)]
    [InlineData("com.1example", false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData(null, false)]
    public void IsValidPackage_ValidatesAndroidPackageNames(string? package, bool expected)
    {
        Assert.Equal(expected, StreamingCatalog.IsValidPackage(package));
    }

    [Fact]
    public void IsYouTubePackage_RecognizesAllYouTubeVariants()
    {
        Assert.True(StreamingCatalog.IsYouTubePackage("com.google.android.youtube.tv"));
        Assert.True(StreamingCatalog.IsYouTubePackage("com.google.android.youtube.tvunplugged"));
        Assert.True(StreamingCatalog.IsYouTubePackage("com.google.android.youtube"));
        Assert.True(StreamingCatalog.IsYouTubePackage("COM.GOOGLE.ANDROID.YOUTUBE.TV"));
        Assert.False(StreamingCatalog.IsYouTubePackage("com.netflix.ninja"));
        Assert.False(StreamingCatalog.IsYouTubePackage("com.google.android.youtube.tv.beta"));
        Assert.False(StreamingCatalog.IsYouTubePackage(""));
        Assert.False(StreamingCatalog.IsYouTubePackage(null));
    }

    [Fact]
    public void FindInstalledPackage_ReturnsFirstCandidatePresentOnTv()
    {
        var service = new ServiceDefinition("max", "Max", "M", "#7B5CFF", new[] { "com.wbd.stream", "com.hbo.hbonow" });
        var installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "com.hbo.hbonow", "com.netflix.ninja" };

        Assert.Equal("com.hbo.hbonow", StreamingCatalog.FindInstalledPackage(service, installed));
        Assert.Null(StreamingCatalog.FindInstalledPackage(service, new HashSet<string> { "com.netflix.ninja" }));
        Assert.Null(StreamingCatalog.FindInstalledPackage(service, null));
        Assert.Null(StreamingCatalog.FindInstalledPackage(service, Array.Empty<string>()));
    }

    [Fact]
    public void FindInstalledPackage_PrefersEarlierCandidateWhenSeveralInstalled()
    {
        var installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "com.hbo.hbonow", "com.wbd.stream" };
        var max = StreamingCatalog.Builtins.First(b => b.Id == "max");

        Assert.Equal("com.wbd.stream", StreamingCatalog.FindInstalledPackage(max, installed));
    }

    [Fact]
    public void ResolveLaunchPackage_FallsBackToPrimaryWhenUnknownOrMissing()
    {
        var max = StreamingCatalog.Builtins.First(b => b.Id == "max");

        Assert.Equal("com.wbd.stream", StreamingCatalog.ResolveLaunchPackage(max, null));
        Assert.Equal("com.wbd.stream", StreamingCatalog.ResolveLaunchPackage(max, new HashSet<string>()));
        Assert.Equal("com.wbd.stream", StreamingCatalog.ResolveLaunchPackage(max, new HashSet<string> { "com.other.app" }));
        Assert.Equal("com.hbo.hbonow", StreamingCatalog.ResolveLaunchPackage(max, new HashSet<string> { "com.hbo.hbonow" }));
    }

    [Theory]
    [InlineData("com.netflix.ninja", "Netflix")]
    [InlineData("COM.NETFLIX.NINJA", "Netflix")]
    [InlineData("com.google.android.youtube.tv", "YouTube")]
    [InlineData("com.disney.disneyplus", "Disney+")]
    [InlineData("com.google.android.tvlauncher", "Home")]
    [InlineData("com.google.android.apps.tv.launcherx", "Home")]
    [InlineData("com.android.vending", "Play Store")]
    [InlineData("com.android.systemui", "System UI")]
    [InlineData("com.android.tv.settings", "Settings")]
    [InlineData("com.example.customapp", "com.example.customapp")]
    [InlineData("", "Unknown")]
    [InlineData(null, "Unknown")]
    public void DescribeForegroundPackage_MapsPackagesToFriendlyNames(string? package, string expected)
    {
        Assert.Equal(expected, StreamingCatalog.DescribeForegroundPackage(package));
    }

    [Theory]
    [InlineData("com.google.android.tvlauncher", true)]
    [InlineData("com.google.android.apps.tv.launcherx", true)]
    [InlineData("com.example.leanbacklauncher", true)]
    [InlineData("com.netflix.ninja", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsLauncherPackage_DetectsHomeScreens(string? package, bool expected)
    {
        Assert.Equal(expected, StreamingCatalog.IsLauncherPackage(package));
    }

    [Fact]
    public void CreateCustomRecord_CreatesNormalizedRecord()
    {
        var record = StreamingCatalog.CreateCustomRecord("  Curiosity Stream  ", " com.curiositystream.androidtv ", Array.Empty<CustomAppRecord>());

        Assert.Equal("Curiosity Stream", record.Name);
        Assert.Equal("com.curiositystream.androidtv", record.Package);
        Assert.Equal("CS", record.Monogram);
        Assert.Equal(32, record.Id.Length);
        Assert.Contains(record.ColorHex, CustomPalette);
    }

    [Fact]
    public void CreateCustomRecord_AllowsNameOfMaxLength()
    {
        var name = new string('A', StreamingCatalog.MaxNameLength);
        var record = StreamingCatalog.CreateCustomRecord(name, "com.example.app", Array.Empty<CustomAppRecord>());

        Assert.Equal(name, record.Name);
    }

    [Theory]
    [InlineData(null, "com.example.app")]
    [InlineData("", "com.example.app")]
    [InlineData("   ", "com.example.app")]
    [InlineData("Name", null)]
    [InlineData("Name", "")]
    [InlineData("Name", "not a package")]
    [InlineData("Name", "com.1bad")]
    [InlineData("Name", "single")]
    public void CreateCustomRecord_RejectsMissingOrInvalidFields(string? name, string? package)
    {
        Assert.Throws<ArgumentException>(() => StreamingCatalog.CreateCustomRecord(name, package, Array.Empty<CustomAppRecord>()));
    }

    [Fact]
    public void CreateCustomRecord_RejectsOverlongName()
    {
        var name = new string('A', StreamingCatalog.MaxNameLength + 1);
        var ex = Assert.Throws<ArgumentException>(() => StreamingCatalog.CreateCustomRecord(name, "com.example.app", Array.Empty<CustomAppRecord>()));
        Assert.Contains("32", ex.Message);
    }

    [Fact]
    public void CreateCustomRecord_RejectsDuplicateOfBuiltinPackage()
    {
        var ex = Assert.Throws<ArgumentException>(() =>
            StreamingCatalog.CreateCustomRecord("My Netflix", "COM.NETFLIX.NINJA", Array.Empty<CustomAppRecord>()));

        Assert.Contains("already in the catalog", ex.Message);
    }

    [Fact]
    public void CreateCustomRecord_RejectsDuplicateOfExistingCustomApp()
    {
        var existing = new[]
        {
            new CustomAppRecord { Id = "1", Name = "Custom", Package = "com.example.tvapp" },
        };

        var ex = Assert.Throws<ArgumentException>(() =>
            StreamingCatalog.CreateCustomRecord("Another", "Com.Example.TVApp", existing));

        Assert.Contains("already in the catalog", ex.Message);
    }

    [Theory]
    [InlineData("Curiosity Stream", "CS")]
    [InlineData("Netflix", "NE")]
    [InlineData("Hulu", "HU")]
    [InlineData("Apple TV+", "AT")]
    [InlineData("Prime-Video", "PV")]
    [InlineData("my_app", "MA")]
    [InlineData("X", "X")]
    [InlineData("   ", "TV")]
    [InlineData("A B C", "AB")]
    public void MakeMonogram_UsesFirstLetters(string name, string expected)
    {
        Assert.Equal(expected, StreamingCatalog.MakeMonogram(name));
    }

    [Fact]
    public void PickColor_IsDeterministicAndUsesCustomPalette()
    {
        var first = StreamingCatalog.PickColor("com.example.tvapp");
        var second = StreamingCatalog.PickColor("com.example.tvapp");

        Assert.Equal(first, second);
        Assert.Contains(first, CustomPalette);
    }
}
