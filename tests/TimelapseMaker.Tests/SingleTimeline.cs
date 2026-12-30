using TimelapseMaker.Core;

namespace TimelapseMaker.Tests;

/// <summary>Lets tests of projects with one timeline use the project as if it were that timeline.</summary>
internal static class SingleTimeline
{
    public static readonly Strings L = Strings.For(AppLanguage.English);

    extension(Project p)
    {
        public int LockedCount => p.Current.LockedCount;
        public List<ImageItem> Sequence() => p.Current.Sequence();
        public List<ImageItem> Rejected() => p.Current.Rejected();
        public bool IsNew(ImageItem image) => p.Current.IsNew(image);
        public void Lock() => p.Current.Lock();
        public Task UnlockAsync() => p.Current.UnlockAsync();
        public Task<AddResult> AddAsync(IEnumerable<PhotoSource> sources) => p.Current.AddAsync(sources);
        public Task<AddResult> CheckForNewAsync(CancellationToken ct = default) => p.CheckForNewAsync(new TimelapseSettings(), L, ct: ct);
    }
}
