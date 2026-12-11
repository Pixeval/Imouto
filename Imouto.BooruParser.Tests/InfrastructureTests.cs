using System.Diagnostics;
using AwesomeAssertions;
using Imouto.BooruParser.Implementations;
using Imouto.BooruParser.Implementations.Danbooru;
using Imouto.BooruParser.Implementations.Gelbooru;
using Imouto.BooruParser.Implementations.Rule34;
using Imouto.BooruParser.Implementations.Sankaku;
using Imouto.BooruParser.Implementations.Yandere;
using Microsoft.Extensions.DependencyInjection;
using Misaki;
using Moq;
using Xunit;

namespace Imouto.BooruParser.Tests;

public class InfrastructureTests
{
    [Fact]
    public async Task MisakiResolvesSinglePageFromTheSavedPost()
    {
        var post = new Post(
            new("123", "", PlatformType.Danbooru),
            "https://example.org/original.png",
            "https://example.org/sample.jpg",
            "https://example.org/preview.jpg",
            ExistState.Exist,
            DateTimeOffset.UnixEpoch,
            new Uploader("1", "artist", PlatformType.Danbooru),
            null,
            new Size(1200, 900),
            12345,
            SafeRating.General,
            [],
            null);
        var restored = Post.Deserialize(post.Serialize());
        using var provider = new ServiceCollection().AddBooruParsers().BuildServiceProvider();
        var service = provider.GetRequiredKeyedService<IGetArtworkService>(IPlatformInfo.Danbooru);
        var page = await service.GetPageAsync(restored, 0, TestContext.Current.CancellationToken);
        Assert.Equal(1, ((IPagedArtwork) restored).PageCount);
        Assert.Equal(post.SampleUrl, Assert.IsType<FileSource>(page.Display).Uri.AbsoluteUri);
        var original = Assert.IsType<FileSource>(page.Original);
        Assert.Equal(post.OriginalUrl, original.Uri.AbsoluteUri);
        Assert.Equal(post.ByteSize, original.ByteSize);
        var preview = Assert.IsType<FileSource>(Assert.Single(page.Previews));
        Assert.Equal(post.PreviewUrl, preview.Uri.AbsoluteUri);
        Assert.Equal(post.Uploader, Assert.Single(((IArtworkInfo) restored).Uploaders));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => service.GetPageAsync(restored, 1, TestContext.Current.CancellationToken).AsTask());
    }

    [Fact]
    public async Task DanbooruUgoiraUsesTheZipAndKeepsItsWebmPreview()
    {
        var post = new Post(
            new("123", "", PlatformType.Danbooru),
            "https://example.org/original.zip",
            "https://example.org/sample.webm",
            "https://example.org/cover.jpg",
            ExistState.Exist,
            DateTimeOffset.UnixEpoch,
            new Uploader("1", "artist", PlatformType.Danbooru),
            null,
            new Size(1200, 900),
            12345,
            SafeRating.General,
            [],
            null)
        {
            UgoiraFrameDelays = [100, 150]
        };
        var restored = Post.Deserialize(post.Serialize());
        using var provider = new ServiceCollection().AddBooruParsers().BuildServiceProvider();
        var service = provider.GetRequiredKeyedService<IGetArtworkService>(IPlatformInfo.Danbooru);
        var page = await service.GetPageAsync(restored, 0, TestContext.Current.CancellationToken);

        var zip = Assert.IsType<ZipFrameSource>(page.Display);
        Assert.Equal(post.OriginalUrl, zip.Uri.AbsoluteUri);
        Assert.Equal(post.UgoiraFrameDelays, zip.Delays);
        Assert.Null(page.Original);
        Assert.Equal(
            new[] { post.PreviewUrl, post.SampleUrl },
            page.Previews.Cast<FileSource>().Select(source => source.Uri.AbsoluteUri));
        var cover = Assert.Single(((IArtworkInfo) restored).Thumbnails);
        Assert.Equal(post.PreviewUrl, cover.Uri.AbsoluteUri);
    }

    [Fact]
    public async Task ThrottlerSpacesEveryCall()
    {
        var throttler = Throttler.Get(Guid.NewGuid().ToString());
        var delay = TimeSpan.FromMilliseconds(50);
        var stopwatch = Stopwatch.StartNew();

        await throttler.UseAsync(delay, TestContext.Current.CancellationToken);
        await throttler.UseAsync(delay, TestContext.Current.CancellationToken);
        await throttler.UseAsync(delay, TestContext.Current.CancellationToken);

        stopwatch.Elapsed.Should().BeGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(80));
    }

    [Fact]
    public void DependencyInjectionReusesLoaderInstancesAcrossInterfaces()
    {
        var services = new ServiceCollection();
        services.Configure<DanbooruSettings>(x => x.BotUserAgent = "UnitTestBot/1.0");
        services.Configure<YandereSettings>(x => x.BotUserAgent = "UnitTestBot/1.0");
        services.Configure<GelbooruSettings>(x =>
        {
            x.ApiKey = "test";
            x.UserId = 1;
        });
        services.Configure<Rule34Settings>(x =>
        {
            x.ApiKey = "test";
            x.UserId = 1;
            x.BotUserAgent = "UnitTestBot/1.0";
        });
        services.Configure<SankakuSettings>(_ => { });
        services.AddBooruParsers();

        using var provider = services.BuildServiceProvider();
        var loaders = provider.GetServices<IBooruApiLoader>().ToArray();
        var accessors = provider.GetServices<IBooruApiAccessor>().ToArray();

        loaders.Should().ContainSingle(x => ReferenceEquals(x, provider.GetRequiredService<DanbooruApiLoader>()));
        loaders.Should().ContainSingle(x => ReferenceEquals(x, provider.GetRequiredService<YandereApiLoader>()));
        loaders.Should().ContainSingle(x => ReferenceEquals(x, provider.GetRequiredService<SankakuApiLoader>()));
        loaders.Should().ContainSingle(x => ReferenceEquals(x, provider.GetRequiredService<GelbooruApiLoader>()));
        loaders.Should().ContainSingle(x => ReferenceEquals(x, provider.GetRequiredService<Rule34ApiLoader>()));
        accessors.Should().ContainSingle(x => ReferenceEquals(x, provider.GetRequiredService<DanbooruApiLoader>()));
        accessors.Should().ContainSingle(x => ReferenceEquals(x, provider.GetRequiredService<YandereApiLoader>()));
        accessors.Should().ContainSingle(x => ReferenceEquals(x, provider.GetRequiredService<SankakuApiLoader>()));
    }

    [Fact]
    public async Task HistoryEnumeratorsStopOnEmptyPage()
    {
        var token = TestContext.Current.CancellationToken;
        var loader = new Mock<IBooruApiLoader>();
        loader.Setup(x => x.GetTagHistoryPageAsync(null, 100, token))
            .ReturnsAsync(new HistorySearchResult<TagHistoryEntry>([], null));
        loader.Setup(x => x.GetNoteHistoryPageAsync(null, 100, token))
            .ReturnsAsync(new HistorySearchResult<NoteHistoryEntry>([], null));

        var tags = await loader.Object
            .GetTagHistoryToDateTimeAsync(DateTimeOffset.UtcNow, ct: token)
            .ToListAsync(token);
        var notes = await loader.Object
            .GetNoteHistoryToDateTimeAsync(DateTimeOffset.UtcNow, ct: token)
            .ToListAsync(token);

        tags.Should().BeEmpty();
        notes.Should().BeEmpty();
    }
}
