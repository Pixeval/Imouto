using AwesomeAssertions;
using Imouto.BooruParser.Implementations;
using Imouto.BooruParser.Tests.Loaders.Fixtures;

namespace Imouto.BooruParser.Tests.Loaders;

[Trait("Category", "Integration")]
public class YandereLoaderTests(YandereApiLoaderFixture loaderFixture) : IClassFixture<YandereApiLoaderFixture>
{
    private readonly YandereApiLoaderFixture _loaderFixture = loaderFixture;

    public class GetPostAsyncMethod(YandereApiLoaderFixture loaderFixture) : YandereLoaderTests(loaderFixture)
    {
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task ShouldReturnPost(bool byMd5)
        {
            const string md5 = "5569d245d4c85921a0da173d87391862";
            var loader = _loaderFixture.GetLoader();
            var post = byMd5
                ? await loader.GetPostByMd5Async(md5)
                : await loader.GetPostAsync(408517);

            post.Should().NotBeNull();
            post.Id.Should().Be(new PostIdentity("408517", md5, PlatformType.Yandere));
            post.OriginalUrl.Should().StartWith($"https://files.yande.re/image/{md5}/");
            post.SampleUrl.Should().StartWith($"https://files.yande.re/sample/{md5}/");
            post.PreviewUrl.Should().StartWith($"https://files.yande.re/jpeg/{md5}/");
            post.FileResolution.Should().Be(new Size(1383, 4393));
            post.ByteSize.Should().Be(5455985);
            post.CreateDate.Should().Be(new DateTimeOffset(2017, 9, 6, 5, 38, 17, TimeSpan.Zero));
            post.Uploader.Id.Should().Be("25882");
            post.SafeRating.IsQuestionable.Should().BeTrue();
            post.Tags.Should().Contain(tag => tag.Type == "artist" && tag.Name == "yuran");
        }

        [Fact]
        public async Task ShouldThrowPostNotFoundException()
        {
            var loader = _loaderFixture.GetLoader();

            Func<Task> action = () => loader.GetPostAsync("999999999");

            var exception = await action.Should().ThrowAsync<PostNotFoundException>();
            exception.Which.PostId.Should().Be("999999999");
            exception.Which.Booru.Should().Be("Yande.re");
        }
    }

    public class SearchAsyncMethod(YandereApiLoaderFixture loaderFixture) : YandereLoaderTests(loaderFixture)
    {
        [Fact]
        public async Task ShouldNavigateSearch()
        {
            var loader = _loaderFixture.GetLoader();
            var searchResult = await loader.SearchAsync("no_bra");

            searchResult.Results.Should().HaveCountGreaterThan(1);
            searchResult.PageNumber.Should().Be(1);
            foreach (var preview in searchResult.Results)
            {
                preview.Title.Split(' ').Should().Contain("no_bra");
                preview.IsDeleted.Should().BeFalse();
                preview.IsBanned.Should().BeFalse();
            }

            var post = await loader.GetPostAsync(searchResult.Results[0].Id);
            post.Tags.Select(x => x.Name).Should().Contain("no bra");

            var searchResultNext = await loader.GetNextPageAsync(searchResult);
            searchResultNext.Results.Should().NotBeEmpty();
            searchResultNext.PageNumber.Should().Be(2);

            var searchResultPrev = await loader.GetPreviousPageAsync(searchResultNext);
            searchResultPrev.Results.Should().NotBeEmpty();
            searchResultPrev.PageNumber.Should().Be(1);
        }
    }

    public class LoadNotesHistoryAsyncMethod(YandereApiLoaderFixture loaderFixture) : YandereLoaderTests(loaderFixture)
    {
        [Fact]
        public async Task ShouldLoadNotesHistory()
        {
            var loader = _loaderFixture.GetLoader();

            var result = await loader.GetNoteHistoryToDateTimeAsync(DateTime.Now.AddHours(-5), ct: TestContext.Current.CancellationToken)
                .ToListAsync(TestContext.Current.CancellationToken);

            result.Should().HaveCountGreaterThanOrEqualTo(25);
            result.Should().OnlyContain(x => x.HistoryId == -1);
        }

        [Theory]
        [InlineData(null, "2")]
        [InlineData("2", "3")]
        public async Task ShouldReturnNextNumberToken(string? page, string expected)
        {
            var loader = _loaderFixture.GetLoader();
            var result = await loader.GetNoteHistoryPageAsync(
                page is null ? null : new SearchToken(page),
                ct: TestContext.Current.CancellationToken);

            result.NextToken.Should().Be(new SearchToken(expected));
        }
    }

    public class GetTagHistoryPageAsyncMethod(YandereApiLoaderFixture loaderFixture) : YandereLoaderTests(loaderFixture)
    {
        [Fact]
        public async Task ShouldLoadTagsHistoryToDate()
        {
            var loader = _loaderFixture.GetLoader();

            var result = await loader.GetTagHistoryToDateTimeAsync(DateTimeOffset.Now.AddHours(-1), ct: TestContext.Current.CancellationToken)
                .ToListAsync(TestContext.Current.CancellationToken);

            result.Should().NotBeEmpty();
            result[0].HistoryId.Should().BeGreaterThan(0);
            result[0].PostId.Should().NotBeEmpty();
            result[0].UpdatedAt.Should().BeAfter(DateTimeOffset.Now.AddHours(-2));
        }

        [Theory]
        [InlineData(null, "2")]
        [InlineData("2", "3")]
        public async Task ShouldReturnNextNumberToken(string? page, string expected)
        {
            var loader = _loaderFixture.GetLoader();
            var result = await loader.GetTagHistoryPageAsync(
                page is null ? null : new SearchToken(page),
                ct: TestContext.Current.CancellationToken);

            result.NextToken.Should().Be(new SearchToken(expected));
        }

        [Fact]
        public async Task ShouldGetTagHistoryFromIdToPresent()
        {
            var loader = _loaderFixture.GetLoader();
            var firstTagHistoryPage = await loader.GetTagHistoryFirstPageAsync(ct: TestContext.Current.CancellationToken);
            firstTagHistoryPage.Should().NotBeEmpty();

            var result = await loader.GetTagHistoryFromIdToPresentAsync(firstTagHistoryPage[^1].HistoryId, ct: TestContext.Current.CancellationToken)
                .ToListAsync(TestContext.Current.CancellationToken);

            result.Should().NotBeEmpty();
            result.DistinctBy(x => x.HistoryId).Should().HaveCount(result.Count);
            result.Select(x => x.HistoryId).Should().BeInAscendingOrder();
            result.Should().OnlyContain(x => x.HistoryId > firstTagHistoryPage.Last().HistoryId);
        }
    }

    public class GetPopularPostsAsyncMethod(YandereApiLoaderFixture loaderFixture) : YandereLoaderTests(loaderFixture)
    {
        [Theory]
        [InlineData(PopularType.Day)]
        [InlineData(PopularType.Week)]
        [InlineData(PopularType.Month)]
        public async Task ShouldLoadPopularPosts(PopularType period)
        {
            var loader = _loaderFixture.GetLoader();
            var result = await loader.GetPopularPostsAsync(period);

            result.Results.Should().HaveCountGreaterThan(20);
            result.Results.Should().OnlyContain(x => !x.IsDeleted && !x.IsBanned);
        }
    }

    public class LoadPostMetadataAsyncMethod(YandereApiLoaderFixture fixture) : YandereLoaderTests(fixture)
    {
        [Fact]
        public async Task ShouldLoadParentsAndChildren()
        {
            var loader = _loaderFixture.GetLoader();

            var post = await loader.GetPostAsync(507625);

            post.Parent.Should().Be(new PostIdentity("507843", "6d951445ccc66bd525a9e8ec386f9b03", PlatformType.Yandere));
            post.ChildrenIds.Should().ContainInOrder(
                new PostIdentity("536313", "9c40357dc4818f82f5d9a16a29f20b2b", PlatformType.Yandere),
                new PostIdentity("962046", "ee0578d4eba0419b2a60d934ddc7a7ac", PlatformType.Yandere));
            post.ChildrenIds.Should().NotContain(post.Id);
        }

        [Fact]
        public async Task ShouldIncludeChildrenOlderThanTheParent()
        {
            var loader = _loaderFixture.GetLoader();

            var post = await loader.GetPostAsync(801490);

            post.ChildrenIds.Should().Contain(child => child.Id == "709435");
        }

        [Fact]
        public async Task ShouldLoadNotes()
        {
            var loader = _loaderFixture.GetLoader();

            var post = await loader.GetPostAsync(321139);

            post.Notes.Should().Contain(new Note("4625", "Hmm.....!", new Position(72, 824), new Size(109, 274)));
        }

        [Fact]
        public async Task ShouldLoadPoolsMetadata()
        {
            var loader = _loaderFixture.GetLoader();

            var post = await loader.GetPostAsync(572039);

            post.Pools.Should().Contain(new Pool("96746", "Sword Art Online Alicization Animation Artworks", 22));
        }
    }
}
