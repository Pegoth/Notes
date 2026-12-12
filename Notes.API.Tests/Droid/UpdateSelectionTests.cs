using Notes.Droid.Update;

namespace Notes.API.Tests.Droid;

/// <summary>
///     The Android app's choice of the release to offer (linked from Notes.Droid, which a net11.0 project can't reference).
/// </summary>
public class UpdateSelectionTests
{
    private static GitHubRelease Release(string tag, bool draft = false, bool prerelease = false, string? asset = "")
        => new()
        {
            TagName    = tag,
            Draft      = draft,
            Prerelease = prerelease,
            Assets = asset is null
                         ? []
                         :
                         [
                             new()
                             {
                                 Id = tag.GetHashCode(),
                                 Name = asset == ""
                                            ? $"notes-{tag[UpdateSelection.TagPrefix.Length..]}.apk"
                                            : asset,
                                 Size = 1000
                             }
                         ]
        };

    [Theory]
    [InlineData("1.3.0", "1.4.0")]
    [InlineData("1.3", "1.4.0")]
    [InlineData("1.9.0", "1.10.0")]
    [InlineData("0.9.9.9", "1.4.0")]
    public void Pick_NewerRelease_IsOffered(string installed, string expected)
    {
        var update = UpdateSelection.Pick([Release("android-v1.2.0"), Release($"android-v{expected}"), Release("android-v1.3.0")], installed);

        Assert.Equal(expected, update?.Version);
    }

    [Theory]
    [InlineData("1.4.0")]
    [InlineData("1.4")]
    [InlineData("1.4.0.0")]
    [InlineData("1.5.0")]
    [InlineData("2.0")]
    public void Pick_SameOrOlderRelease_IsNotOffered(string installed)
        => Assert.Null(UpdateSelection.Pick([Release("android-v1.4.0"), Release("android-v1.3.0")], installed));

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("1")]
    [InlineData("1.3.0-beta")]
    [InlineData("1.2.3.4.5")]
    [InlineData("1.٣.0")]
    public void Pick_UnreadableInstalledVersion_IsNeverUpdated(string? installed)
        => Assert.Null(UpdateSelection.Pick([Release("android-v9.0.0")], installed));

    [Fact]
    public void Pick_NoReleases_OffersNothing()
        => Assert.Null(UpdateSelection.Pick([], "1.3.0"));

    [Fact]
    public void Pick_ReturnsTheApkAsset()
    {
        var release = Release("android-v1.4.0");
        release.Assets!.Insert(0,
                               new()
                               {
                                   Id   = 1,
                                   Name = "notes-1.4.0.apk.sha256",
                                   Size = 64
                               });

        release.Assets[1].Id   = 42;
        release.Assets[1].Size = 19_000_000;

        Assert.Equal(new("1.4.0", 42, 19_000_000), UpdateSelection.Pick([release], "1.3.0"));
    }

    [Fact]
    public void Pick_SkipsDraftsPrereleasesAndOtherTags()
    {
        var update = UpdateSelection.Pick([
                                              Release("android-v1.9.0", true),
                                              Release("android-v1.8.0", prerelease: true),
                                              Release("v1.7.0", asset: "notes-1.7.0.apk"),
                                              Release("android-v1.6.0-rc1", asset: "notes-1.6.0-rc1.apk"),
                                              Release("Android-v1.5.5", asset: "notes-1.5.5.apk"),
                                              Release("android-v1.5.0")
                                          ],
                                          "1.3.0");

        Assert.Equal("1.5.0", update?.Version);
    }

    [Fact]
    public void Pick_SkipsReleasesWithoutTheirApk()
    {
        var update = UpdateSelection.Pick([Release("android-v1.6.0", asset: null), Release("android-v1.5.5", asset: "notes-1.5.4.apk"), Release("android-v1.5.0")],
                                          "1.3.0");

        Assert.Equal("1.5.0", update?.Version);
    }
}