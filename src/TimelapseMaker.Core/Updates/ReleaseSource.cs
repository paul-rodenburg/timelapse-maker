using Velopack;
using Velopack.Logging;
using Velopack.Sources;

namespace TimelapseMaker.Core;

/// <summary>GitHub has no Windows version of the app at all, which differs from being up to date.</summary>
public sealed class NoReleasesException : Exception;

/// <summary>Finds updates among the releases on GitHub.</summary>
public sealed class ReleaseSource(bool prereleases, IFileDownloader? downloader = null)
    : GithubSource(Repository, accessToken: null, prerelease: prereleases, downloader: downloader)
{
    public const string Owner = "paul-rodenburg/timelapse-maker", Repository = "https://github.com/" + Owner;

    private readonly bool _prereleases = prereleases;

    /// <summary>Must stay the same forever, or installed versions no longer recognize newer ones.</summary>
    public const string PackageId = "TimelapseMakerApp";

    public override async Task<VelopackAssetFeed> GetReleaseFeed(IVelopackLogger logger, string? appId,
        string channel, Guid? stagingId, VelopackAsset? latestLocalRelease)
    {
        var feed = await base.GetReleaseFeed(logger, appId, channel, stagingId, latestLocalRelease);
        feed.Assets = feed.Assets.Where(a => a.PackageId == PackageId && (_prereleases || !a.Version.IsPrerelease)).ToArray();
        if (!feed.Assets.Any(a => a.Type == VelopackAssetType.Full)) throw new NoReleasesException();
        return feed;
    }
}
