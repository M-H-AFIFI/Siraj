using Siraj.Core.Updates;
using Xunit;

namespace Siraj.Core.Tests;

public class UpdaterTest
{
    [Fact]
    public void AppVersionParsesAndCompares()
    {
        Assert.True(AppVersion.TryParse("v1.2.3", out var v123));
        Assert.Equal(new AppVersion(1, 2, 3), v123);

        Assert.True(AppVersion.TryParse("win-v1.10.0", out var v110));
        Assert.True(v110.IsNewerThan(v123));
        Assert.False(v123.IsNewerThan(v110));
        Assert.False(v123.IsNewerThan(v123));

        Assert.True(AppVersion.TryParse("1.4", out var v140));
        Assert.Equal("1.4.0", v140.ToString());
        Assert.False(AppVersion.TryParse("no-version", out _));
    }

    [Fact]
    public void UpdateFeedParserParsesGitHubReleasesManifestAndChecksums()
    {
        Assert.Equal(
            "https://api.github.com/repos/M-H-AFIFI/Siraj/releases?per_page=10",
            UpdateFeedParser.BuildFeedUrl("M-H-AFIFI/Siraj"));
        Assert.Equal(
            "https://siraj.app/windows-latest.json",
            UpdateFeedParser.BuildFeedUrl("https://siraj.app/windows-latest.json"));

        string ghJson = """
        [
          {
            "tag_name": "assets-2026",
            "draft": false,
            "prerelease": false,
            "assets": [{ "name": "mushaf.zip", "browser_download_url": "https://example.com/mushaf.zip", "size": 100 }]
          },
          {
            "tag_name": "v2.0.0-beta",
            "draft": false,
            "prerelease": true,
            "assets": [{ "name": "SirajSetup-2.0.0-x64.exe", "browser_download_url": "https://example.com/beta.exe", "size": 500 }]
          },
          {
            "tag_name": "v1.0.5",
            "draft": false,
            "prerelease": false,
            "body": "Bug fixes",
            "assets": [
              { "name": "SirajSetup-1.0.5-x64.exe", "browser_download_url": "https://example.com/105-x64.exe", "size": 70000000 },
              { "name": "SHA256SUMS.txt", "browser_download_url": "https://example.com/SHA256SUMS.txt", "size": 120 }
            ]
          },
          {
            "tag_name": "win-v1.1.0",
            "draft": false,
            "prerelease": false,
            "body": "Taskbar bar & updater",
            "assets": [
              { "name": "SirajSetup-1.1.0-x64.exe", "browser_download_url": "https://example.com/110-x64.exe", "size": 75000000 },
              { "name": "SirajSetup-1.1.0-arm64.exe", "browser_download_url": "https://example.com/110-arm64.exe", "size": 72000000 },
              { "name": "SHA256SUMS.txt", "browser_download_url": "https://example.com/110-SHA256SUMS.txt", "size": 240 }
            ]
          }
        ]
        """;

        var x64 = UpdateFeedParser.ParseGitHubReleasesJson(ghJson, "x64");
        Assert.NotNull(x64);
        Assert.Equal("1.1.0", x64!.Version.ToString());
        Assert.Equal("SirajSetup-1.1.0-x64.exe", x64.FileName);
        Assert.Equal("https://example.com/110-x64.exe", x64.DownloadUrl);
        Assert.Equal("https://example.com/110-SHA256SUMS.txt", x64.Sha256SumsUrl);
        Assert.Equal("Taskbar bar & updater", x64.Notes);

        var arm64 = UpdateFeedParser.ParseGitHubReleasesJson(ghJson, "arm64");
        Assert.NotNull(arm64);
        Assert.Equal("SirajSetup-1.1.0-arm64.exe", arm64!.FileName);

        string sha = new string('a', 64);
        string manifestJson = $$"""
        {
          "version": "1.2.0",
          "notes": "Direct feed update",
          "assets": {
            "x64": {
              "fileName": "SirajSetup-1.2.0-x64.exe",
              "url": "https://cdn.example.com/SirajSetup-1.2.0-x64.exe",
              "sha256": "{{sha.ToUpperInvariant()}}",
              "size": 74000000
            }
          }
        }
        """;
        var manifest = UpdateFeedParser.ParseManifestJson("\uFEFF" + manifestJson, "x64");
        Assert.NotNull(manifest);
        Assert.Equal("1.2.0", manifest!.Version.ToString());
        Assert.Equal(sha, manifest.Sha256);
        Assert.Null(UpdateFeedParser.ParseManifestJson(manifestJson, "arm64"));

        string sums = $"{sha}  SirajSetup-1.2.0-x64.exe\n{new string('b', 64)} *SirajSetup-1.2.0-arm64.exe\n";
        Assert.Equal(sha, UpdateFeedParser.ParseSha256Sums(sums, "SirajSetup-1.2.0-x64.exe"));
        Assert.Equal(new string('b', 64), UpdateFeedParser.ParseSha256Sums(sums, "sirajsetup-1.2.0-arm64.exe"));
        Assert.Null(UpdateFeedParser.ParseSha256Sums("not-a-hash  SirajSetup-1.2.0-x64.exe", "SirajSetup-1.2.0-x64.exe"));
    }

    [Fact]
    public void DetectsV110UpgradeFromV100ViaGitHubReleasesAndManifest()
    {
        var v100 = AppVersion.FromAssemblyVersion(new Version(1, 0, 0, 0));
        var v110 = new AppVersion(1, 1, 0);
        string shaX64 = new string('c', 64);
        string shaArm64 = new string('d', 64);

        string releasesJson = """
        [
          {
            "tag_name": "v1.1.0",
            "draft": false,
            "prerelease": false,
            "html_url": "https://github.com/M-H-AFIFI/Siraj/releases/tag/v1.1.0",
            "published_at": "2026-11-28T20:00:00Z",
            "body": "Lower background memory usage in the system tray, smoother page transitions, and reliable update checks.",
            "assets": [
              {
                "name": "SirajSetup-1.1.0-x64.exe",
                "browser_download_url": "https://github.com/M-H-AFIFI/Siraj/releases/download/v1.1.0/SirajSetup-1.1.0-x64.exe",
                "size": 59244544
              },
              {
                "name": "SirajSetup-1.1.0-arm64.exe",
                "browser_download_url": "https://github.com/M-H-AFIFI/Siraj/releases/download/v1.1.0/SirajSetup-1.1.0-arm64.exe",
                "size": 57461760
              },
              {
                "name": "SHA256SUMS.txt",
                "browser_download_url": "https://github.com/M-H-AFIFI/Siraj/releases/download/v1.1.0/SHA256SUMS.txt",
                "size": 182
              },
              {
                "name": "windows-latest.json",
                "browser_download_url": "https://github.com/M-H-AFIFI/Siraj/releases/download/v1.1.0/windows-latest.json",
                "size": 612
              }
            ]
          },
          {
            "tag_name": "v1.0.0",
            "draft": false,
            "prerelease": false,
            "html_url": "https://github.com/M-H-AFIFI/Siraj/releases/tag/v1.0.0",
            "published_at": "2026-11-26T21:10:00Z",
            "body": "Initial Windows release.",
            "assets": [
              {
                "name": "SirajSetup-1.0.0-x64.exe",
                "browser_download_url": "https://github.com/M-H-AFIFI/Siraj/releases/download/v1.0.0/SirajSetup-1.0.0-x64.exe",
                "size": 59200000
              },
              {
                "name": "SirajSetup-1.0.0-arm64.exe",
                "browser_download_url": "https://github.com/M-H-AFIFI/Siraj/releases/download/v1.0.0/SirajSetup-1.0.0-arm64.exe",
                "size": 57400000
              }
            ]
          }
        ]
        """;

        var ghX64 = UpdateFeedParser.ParseGitHubReleasesJson(releasesJson, "x64");
        Assert.NotNull(ghX64);
        Assert.Equal(v110, ghX64!.Version);
        Assert.True(ghX64.Version.IsNewerThan(v100));
        Assert.False(ghX64.Version.IsNewerThan(v110));
        Assert.Equal("SirajSetup-1.1.0-x64.exe", ghX64.FileName);
        Assert.Equal("https://github.com/M-H-AFIFI/Siraj/releases/download/v1.1.0/SirajSetup-1.1.0-x64.exe", ghX64.DownloadUrl);
        Assert.Equal("https://github.com/M-H-AFIFI/Siraj/releases/download/v1.1.0/SHA256SUMS.txt", ghX64.Sha256SumsUrl);

        var ghArm64 = UpdateFeedParser.ParseGitHubReleasesJson(releasesJson, "ARM64");
        Assert.NotNull(ghArm64);
        Assert.Equal(v110, ghArm64!.Version);
        Assert.True(ghArm64.Version.IsNewerThan(v100));
        Assert.Equal("SirajSetup-1.1.0-arm64.exe", ghArm64.FileName);

        string sumsContent = $"{shaArm64}  SirajSetup-1.1.0-arm64.exe\r\n{shaX64}  SirajSetup-1.1.0-x64.exe\r\n";
        Assert.Equal(shaX64, UpdateFeedParser.ParseSha256Sums(sumsContent, ghX64.FileName));
        Assert.Equal(shaArm64, UpdateFeedParser.ParseSha256Sums(sumsContent, ghArm64.FileName));

        string windowsLatestJson = $$"""
        {
          "version": "1.1.0",
          "publishedAt": "2026-11-28T20:00:00Z",
          "notes": "Lower background memory usage in the system tray, smoother page transitions, and reliable update checks.",
          "assets": {
            "x64": {
              "fileName": "SirajSetup-1.1.0-x64.exe",
              "url": "https://github.com/M-H-AFIFI/Siraj/releases/download/v1.1.0/SirajSetup-1.1.0-x64.exe",
              "sha256": "{{shaX64}}",
              "size": 59244544
            },
            "arm64": {
              "fileName": "SirajSetup-1.1.0-arm64.exe",
              "url": "https://github.com/M-H-AFIFI/Siraj/releases/download/v1.1.0/SirajSetup-1.1.0-arm64.exe",
              "sha256": "{{shaArm64}}",
              "size": 57461760
            }
          }
        }
        """;

        var manifestX64 = UpdateFeedParser.ParseManifestJson(windowsLatestJson, "x64");
        Assert.NotNull(manifestX64);
        Assert.Equal(v110, manifestX64!.Version);
        Assert.True(manifestX64.Version.IsNewerThan(v100));
        Assert.Equal(shaX64, manifestX64.Sha256);

        var manifestArm64 = UpdateFeedParser.ParseManifestJson(windowsLatestJson, "arm64");
        Assert.NotNull(manifestArm64);
        Assert.Equal(v110, manifestArm64!.Version);
        Assert.Equal(shaArm64, manifestArm64.Sha256);
    }
}
