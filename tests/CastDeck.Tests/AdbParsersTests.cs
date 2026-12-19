using CastDeck.Models;
using CastDeck.Services;
using Xunit;

namespace CastDeck.Tests;

public class AdbParsersTests
{
    [Fact]
    public void ParseDevices_HandlesWirelessDevicesAndStates()
    {
        const string output = """
            * daemon not running; starting now at tcp:5037
            * daemon started successfully
            List of devices attached
            192.168.1.42:5555       device product:sabrina model:Chromecast_With_Google_TV device:sabrina transport_id:3
            192.168.1.57:5555       unauthorized transport_id:4
            emulator-5554           offline
            192.168.1.63:5555       no permissions (user in plugdev group; are your udev rules wrong?); see [http://developer.android.com/tools/device.html] transport_id:5

            """;

        var devices = AdbParsers.ParseDevices(output);

        Assert.Equal(4, devices.Count);

        var living = devices[0];
        Assert.Equal("192.168.1.42:5555", living.Serial);
        Assert.Equal("device", living.State);
        Assert.Equal("Chromecast_With_Google_TV", living.Model);
        Assert.Equal("sabrina", living.Product);
        Assert.Equal("sabrina", living.Device);
        Assert.Equal("3", living.TransportId);

        Assert.Equal("unauthorized", devices[1].State);
        Assert.Equal("4", devices[1].TransportId);
        Assert.Null(devices[1].Model);

        Assert.Equal("emulator-5554", devices[2].Serial);
        Assert.Equal("offline", devices[2].State);

        Assert.Equal("192.168.1.63:5555", devices[3].Serial);
        Assert.Equal("no permissions", devices[3].State);
        Assert.Equal("5", devices[3].TransportId);
    }

    [Fact]
    public void ParseDevices_NormalizesStateCasing()
    {
        var devices = AdbParsers.ParseDevices("List of devices attached\n10.0.0.5:5555 DEVICE transport_id:1\n");

        var device = Assert.Single(devices);
        Assert.Equal("device", device.State);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \n  ")]
    [InlineData("* daemon started successfully\nList of devices attached\n")]
    [InlineData("List of devices attached\nsome random words\n")]
    [InlineData("List of devices attached\nonlyone\n")]
    public void ParseDevices_ReturnsEmptyForEmptyOrNoiseOutput(string? output)
    {
        Assert.Empty(AdbParsers.ParseDevices(output));
    }

    [Fact]
    public void ParseProperties_ReadsBracketPairs()
    {
        const string output = """
            [ro.product.model]: [Chromecast with Google TV]
            [ro.product.manufacturer]: [Google]
            [ro.build.version.release]: [12]
            [ro.product.device]: [sabrina]
            [empty.value]: []
            [weird]: [a]: [b]
            garbage line
            [no.value.here]: [still fine]
            """;

        var props = AdbParsers.ParseProperties(output);

        Assert.Equal(7, props.Count);
        Assert.Equal("Chromecast with Google TV", props["ro.product.model"]);
        Assert.Equal("Google", props["ro.product.manufacturer"]);
        Assert.Equal("12", props["ro.build.version.release"]);
        Assert.Equal("sabrina", props["ro.product.device"]);
        Assert.Equal(string.Empty, props["empty.value"]);
        Assert.Equal("a]: [b", props["weird"]);
        Assert.Equal("still fine", props["no.value.here"]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not a property list at all")]
    public void ParseProperties_ReturnsEmptyForInvalidOutput(string? output)
    {
        Assert.Empty(AdbParsers.ParseProperties(output));
    }

    [Fact]
    public void ParsePackages_ReadsPackageLinesAndIgnoresNoise()
    {
        const string output = """
            package:com.google.android.youtube.tv
            package:com.netflix.ninja
            package:com.google.android.youtube.tv
            WARNING: linker: something
            package:
            package:com.disney.disneyplus
            """;

        var packages = AdbParsers.ParsePackages(output);

        Assert.Equal(3, packages.Count);
        Assert.Contains("com.google.android.youtube.tv", packages);
        Assert.Contains("com.netflix.ninja", packages);
        Assert.Contains("com.disney.disneyplus", packages);
        Assert.Contains("COM.NETFLIX.NINJA", packages);
        Assert.DoesNotContain("WARNING: linker: something", packages);
    }

    [Fact]
    public void ParsePackages_ReturnsEmptyForNullOrBlank()
    {
        Assert.Empty(AdbParsers.ParsePackages(null));
        Assert.Empty(AdbParsers.ParsePackages("   "));
    }

    [Fact]
    public void ParseResolvedComponent_ReturnsLastComponentLine()
    {
        const string output = """
            priority=0 preferredOrder=0 match=0x108000 specificIndex=-1 isDefault=true
            com.netflix.ninja/.MainActivity
            """;

        Assert.Equal("com.netflix.ninja/.MainActivity", AdbParsers.ParseResolvedComponent(output));
    }

    [Fact]
    public void ParseResolvedComponent_HandlesFullyQualifiedActivity()
    {
        const string output = "com.google.android.youtube.tv/com.google.android.apps.youtube.tv.activity.ShellActivity\r\n";

        Assert.Equal(
            "com.google.android.youtube.tv/com.google.android.apps.youtube.tv.activity.ShellActivity",
            AdbParsers.ParseResolvedComponent(output));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("No activity found")]
    [InlineData("priority=0 preferredOrder=0 match=0x108000\n")]
    [InlineData("android/.MainActivity")] // "android" has no package dot
    public void ParseResolvedComponent_ReturnsNullWhenNoComponent(string? output)
    {
        Assert.Null(AdbParsers.ParseResolvedComponent(output));
    }

    [Fact]
    public void ParseForegroundApp_PrefersTopResumedActivity()
    {
        const string output = """
            ACTIVITY MANAGER ACTIVITIES (dumpsys activity activities)
              Display #0 (activities from top to bottom):
                Stack #1:
                  mResumedActivity: ActivityRecord{8f1a2b u0 com.disney.disneyplus/.MainActivity t101}
                  topResumedActivity=ActivityRecord{1a2b3c u0 com.netflix.ninja/.MainActivity t123}
                  mCurrentFocus=Window{ab12 u0 com.netflix.ninja/com.netflix.ninja.MainActivity}
            """;

        var app = AdbParsers.ParseForegroundApp(output);

        Assert.NotNull(app);
        Assert.Equal("com.netflix.ninja", app!.Package);
        Assert.Equal(".MainActivity", app.Activity);
    }

    [Theory]
    [InlineData("mResumedActivity: ActivityRecord{abc u0 com.google.android.youtube.tv/com.google.android.apps.youtube.tv.activity.ShellActivity t42}", "com.google.android.youtube.tv", "com.google.android.apps.youtube.tv.activity.ShellActivity")]
    [InlineData("ResumedActivity: ActivityRecord{abc u0 com.netflix.ninja/.MainActivity t7}", "com.netflix.ninja", ".MainActivity")]
    [InlineData("mFocusedApp=ActivityRecord{9c1 u0 com.disney.disneyplus/.MainActivity t9}", "com.disney.disneyplus", ".MainActivity")]
    [InlineData("mCurrentFocus=Window{1234 u0 com.amazon.amazonvideo.livingroom/com.amazon.ignition.IgnitionActivity}", "com.amazon.amazonvideo.livingroom", "com.amazon.ignition.IgnitionActivity")]
    [InlineData("  topResumedActivity=ActivityRecord{1a2b3c u0 tv.twitch.android.app/tv.twitch.android.app.tv.TwitchTvActivity t10}", "tv.twitch.android.app", "tv.twitch.android.app.tv.TwitchTvActivity")]
    public void ParseForegroundApp_HandlesKnownDumpsysFormats(string line, string expectedPackage, string expectedActivity)
    {
        var output = "ACTIVITY MANAGER ACTIVITIES (dumpsys activity activities)\n  " + line + "\n";

        var app = AdbParsers.ParseForegroundApp(output);

        Assert.NotNull(app);
        Assert.Equal(expectedPackage, app!.Package);
        Assert.Equal(expectedActivity, app.Activity);
    }

    [Fact]
    public void ParseForegroundApp_IgnoresUnrelatedIdentifiers()
    {
        // "notTopResumedActivity" and "lastResumedActivity" must not be mistaken for the real fields.
        const string output = """
            lastResumedActivity=ActivityRecord{1 u0 com.fake.app/.Main t1}
            mFocusedApp=ActivityRecord{2 u0 com.real.app/.Main t2}
            """;

        var app = AdbParsers.ParseForegroundApp(output);

        Assert.NotNull(app);
        Assert.Equal("com.real.app", app!.Package);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ACTIVITY MANAGER ACTIVITIES (dumpsys activity activities)\n  nothing useful here\n")]
    [InlineData("mCurrentFocus=null\nmFocusedApp=null\n")]
    public void ParseForegroundApp_ReturnsNullWhenNothingResumed(string? output)
    {
        Assert.Null(AdbParsers.ParseForegroundApp(output));
    }

    [Fact]
    public void ParseMediaSessions_ReadsPackagesActiveFlagsAndPlaybackStates()
    {
        const string output = """
            Media Sessions
            Sessions Stack - have 3 sessions:
              package=com.netflix.ninja
                isActive=true
                state=PlaybackState {state=3, position=1234, buffered position=5678, speed=1.0}
              package=com.spotify.tv.android
                isActive=false
                state=PlaybackState {state=2, position=0, speed=0.0}
              package=com.broken.session
                isActive=true
              package=com.google.android.youtube.tv
                isActive=true
                state=PlaybackState {state=6, position=10}
            """;

        var sessions = AdbParsers.ParseMediaSessions(output);

        Assert.Equal(3, sessions.Count);

        Assert.Equal("com.netflix.ninja", sessions[0].Package);
        Assert.True(sessions[0].IsActive);
        Assert.Equal(3, sessions[0].PlaybackState);

        Assert.Equal("com.spotify.tv.android", sessions[1].Package);
        Assert.False(sessions[1].IsActive);
        Assert.Equal(2, sessions[1].PlaybackState);

        Assert.Equal("com.google.android.youtube.tv", sessions[2].Package);
        Assert.True(sessions[2].IsActive);
        Assert.Equal(6, sessions[2].PlaybackState);
    }

    [Fact]
    public void ParseMediaSessions_ReturnsEmptyForNullOrBlank()
    {
        Assert.Empty(AdbParsers.ParseMediaSessions(null));
        Assert.Empty(AdbParsers.ParseMediaSessions("   "));
        Assert.Empty(AdbParsers.ParseMediaSessions("Media Sessions\nSessions Stack - have 0 sessions:\n"));
    }

    [Fact]
    public void ResolvePlaybackStatus_NoSessionsIsUnknown()
    {
        Assert.Equal(PlaybackStatus.Unknown, AdbParsers.ResolvePlaybackStatus("com.netflix.ninja", Array.Empty<MediaSessionInfo>()));
    }

    [Fact]
    public void ResolvePlaybackStatus_PrefersForegroundAppSessionOverBackgroundAudio()
    {
        var sessions = new[]
        {
            new MediaSessionInfo("com.spotify.tv.android", true, 3),
            new MediaSessionInfo("com.netflix.ninja", true, 2),
        };

        Assert.Equal(PlaybackStatus.Paused, AdbParsers.ResolvePlaybackStatus("com.netflix.ninja", sessions));
        Assert.Equal(PlaybackStatus.Playing, AdbParsers.ResolvePlaybackStatus("com.spotify.tv.android", sessions));
    }

    [Fact]
    public void ResolvePlaybackStatus_FallsBackToActiveSessionWhenForegroundUnknown()
    {
        var sessions = new[]
        {
            new MediaSessionInfo("com.spotify.tv.android", false, 2),
            new MediaSessionInfo("com.netflix.ninja", true, 3),
        };

        Assert.Equal(PlaybackStatus.Playing, AdbParsers.ResolvePlaybackStatus("com.google.android.tvlauncher", sessions));
        Assert.Equal(PlaybackStatus.Playing, AdbParsers.ResolvePlaybackStatus(null, sessions));
    }

    [Fact]
    public void ResolvePlaybackStatus_TrustsPlayingStateEvenWhenSessionNotActive()
    {
        var sessions = new[]
        {
            new MediaSessionInfo("com.google.android.youtube.tv", false, 3),
        };

        Assert.Equal(PlaybackStatus.Playing, AdbParsers.ResolvePlaybackStatus("com.google.android.youtube.tv", sessions));
    }

    [Theory]
    [InlineData(2, PlaybackStatus.Paused)]
    [InlineData(3, PlaybackStatus.Playing)]
    [InlineData(4, PlaybackStatus.Playing)]
    [InlineData(5, PlaybackStatus.Playing)]
    [InlineData(6, PlaybackStatus.Buffering)]
    [InlineData(8, PlaybackStatus.Buffering)]
    [InlineData(1, PlaybackStatus.Stopped)]
    [InlineData(7, PlaybackStatus.Stopped)]
    public void ResolvePlaybackStatus_MapsPlaybackStateCodes(int state, PlaybackStatus expected)
    {
        var sessions = new[] { new MediaSessionInfo("com.netflix.ninja", true, state) };

        Assert.Equal(expected, AdbParsers.ResolvePlaybackStatus("com.netflix.ninja", sessions));
    }

    [Fact]
    public void ResolvePlaybackStatus_UnknownStateOrIdleSessionStaysUnknown()
    {
        Assert.Equal(
            PlaybackStatus.Unknown,
            AdbParsers.ResolvePlaybackStatus("com.netflix.ninja", new[] { new MediaSessionInfo("com.netflix.ninja", true, 0) }));
        Assert.Equal(
            PlaybackStatus.Unknown,
            AdbParsers.ResolvePlaybackStatus("com.netflix.ninja", new[] { new MediaSessionInfo("com.netflix.ninja", false, 0) }));
    }

    [Fact]
    public void ResolvePlaybackStatus_PrefersActivePlayingSessionOverBuffering()
    {
        var sessions = new[]
        {
            new MediaSessionInfo("com.other.app", true, 6),
            new MediaSessionInfo("com.other.app", true, 3),
        };

        Assert.Equal(PlaybackStatus.Playing, AdbParsers.ResolvePlaybackStatus(null, sessions));
    }
}
