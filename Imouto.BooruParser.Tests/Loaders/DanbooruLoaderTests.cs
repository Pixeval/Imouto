using AwesomeAssertions;
using Imouto.BooruParser.Implementations;
using Imouto.BooruParser.Tests.Loaders.Fixtures;

namespace Imouto.BooruParser.Tests.Loaders;

[Trait("Category", "Integration")]
public class DanbooruLoaderTests(DanbooruApiLoaderFixture loaderFixture) : IClassFixture<DanbooruApiLoaderFixture>
{
    private readonly DanbooruApiLoaderFixture _loaderFixture = loaderFixture;

    public class GetPostAsyncMethod(DanbooruApiLoaderFixture loaderFixture) : DanbooruLoaderTests(loaderFixture)
    {
        [Fact]
        public async Task ShouldReturnPostWithoutCredentials()
        {
            var loader = _loaderFixture.GetLoaderWithoutAuth();

            var post = await loader.GetPostAsync(5773061);

            const string md5 = "543f49b2d9fd4e31d8cb10ceaff6cad7";
            post.Id.Should().Be(new PostIdentity("5773061", md5, PlatformType.Danbooru));
            post.OriginalUrl.Should().EndWith($"/original/54/3f/{md5}.jpg");
            post.SampleUrl.Should().EndWith($"/sample/54/3f/sample-{md5}.jpg");
            post.PreviewUrl.Should().EndWith($"/180x180/54/3f/{md5}.jpg");
            post.FileResolution.Should().Be(new Size(1000, 1414));
            post.ByteSize.Should().Be(151135);
            post.CreateDate.Should().Be(new DateTimeOffset(2022, 10, 25, 12, 1, 24, 980, TimeSpan.Zero));
            post.Uploader.Id.Should().Be("508969");
            post.Tags.Should().Contain(new Tag("artist", "jewel (the black canvas)"));
        }

        [Fact]
        public async Task ShouldThrowPostNotFoundException()
        {
            var loader = _loaderFixture.GetLoaderWithoutAuth();

            Func<Task> action = () => loader.GetPostAsync("999999999");

            var exception = await action.Should().ThrowAsync<PostNotFoundException>();
            exception.Which.PostId.Should().Be("999999999");
            exception.Which.Booru.Should().Be("Danbooru");
        }
    }

    public class LoadSearchResultAsyncMethod(DanbooruApiLoaderFixture loaderFixture)
        : DanbooruLoaderTests(loaderFixture)
    {
        [Fact]
        public async Task ShouldNavigateSearch()
        {
            var loader = _loaderFixture.GetLoaderWithoutAuth();

            var searchResult = await loader.SearchAsync("1girl");
            searchResult.Results.Should().NotBeEmpty();
            searchResult.PageNumber.Should().Be(1);

            var searchResultNext = await loader.GetNextPageAsync(searchResult);
            searchResultNext.Results.Should().NotBeEmpty();
            searchResultNext.PageNumber.Should().Be(2);

            var searchResultPrev = await loader.GetPreviousPageAsync(searchResultNext);
            searchResultPrev.Results.Should().NotBeEmpty();
            searchResultPrev.PageNumber.Should().Be(1);
        }

        [Theory]
        [InlineData("746310ab23d72e075755fd426469e31c", "3630304", true)]
        [InlineData("4ff6bfa1745692b8eaf4ba2d2208c207", "5031817", false)]
        public async Task ShouldFindPostByMd5(string hash, string id, bool banned)
        {
            var loader = _loaderFixture.GetLoaderWithoutAuth();
            var result = await loader.SearchAsync($"md5:{hash}");

            var preview = Assert.Single(result.Results);
            preview.Id.Should().Be(id);
            preview.IsBanned.Should().Be(banned);
            preview.IsDeleted.Should().BeFalse();
            preview.Md5Hash.Should().Be(banned ? null : hash);
            preview.Title.Should().NotBeNullOrWhiteSpace();
        }
    }

    public class LoadNotesHistoryAsyncMethod(DanbooruApiLoaderFixture loaderFixture)
        : DanbooruLoaderTests(loaderFixture)
    {
        [Fact]
        public async Task ShouldGetUpToDateTime()
        {
            var loader = _loaderFixture.GetLoaderWithoutAuth();

            var token = TestContext.Current.CancellationToken;
            var result = await loader.GetNoteHistoryToDateTimeAsync(DateTimeOffset.UtcNow.AddHours(-1), ct: token)
                .ToListAsync(token);

            result.Should().NotBeEmpty();
            result.Should().OnlyHaveUniqueItems(x => x.HistoryId);
        }

        [Fact]
        public async Task ShouldGetFirstPage()
        {
            var loader = _loaderFixture.GetLoaderWithoutAuth();

            var firstPage = await loader.GetNoteHistoryFirstPageAsync(ct: TestContext.Current.CancellationToken);

            firstPage.Should().NotBeEmpty();
        }

        [Fact]
        public async Task ShouldLoadNotesHistoryFromId()
        {
            var loader = _loaderFixture.GetLoaderWithoutAuth();
            var token = TestContext.Current.CancellationToken;
            var page = await loader.GetNoteHistoryPageAsync(new("3"), ct: token);
            var result = await loader.GetNoteHistoryFromIdToPresentAsync(page.Results[^1].HistoryId, ct: token)
                .ToListAsync(token);

            result.Should().HaveCountGreaterThanOrEqualTo(299);
            result.Should().OnlyHaveUniqueItems(x => x.HistoryId);
        }
    }

    public class LoadTagHistory(DanbooruApiLoaderFixture loaderFixture) : DanbooruLoaderTests(loaderFixture)
    {
        [Fact]
        public async Task ShouldGetUpToDateTime()
        {
            var loader = _loaderFixture.GetLoaderWithoutAuth();

            var result = await loader.GetTagHistoryToDateTimeAsync(DateTime.Now.AddHours(-1), ct: TestContext.Current.CancellationToken)
                .ToListAsync(TestContext.Current.CancellationToken);

            result.Should().NotBeEmpty();
            result.Should().OnlyHaveUniqueItems(x => x.HistoryId);
        }

        [Fact]
        public async Task ShouldGetFirstPage()
        {
            var loader = _loaderFixture.GetLoaderWithoutAuth();

            var firstPage = await loader.GetTagHistoryFirstPageAsync(ct: TestContext.Current.CancellationToken);

            firstPage.Should().HaveCount(100);
        }

        [Fact]
        public async Task ShouldGetFirstPageWith1000Results()
        {
            var loader = _loaderFixture.GetLoaderWithoutAuth();

            var firstPage = await loader.GetTagHistoryFirstPageAsync(1000, ct: TestContext.Current.CancellationToken);

            firstPage.Should().HaveCount(1000);
        }

        [Fact]
        public async Task ShouldLoadTagsHistoryFromId()
        {
            var loader = _loaderFixture.GetLoaderWithoutAuth();
            var token = TestContext.Current.CancellationToken;
            var page = await loader.GetTagHistoryPageAsync(new("3"), ct: token);
            var result = await loader.GetTagHistoryFromIdToPresentAsync(page.Results[^1].HistoryId, ct: token)
                .ToListAsync(token);

            result.Should().HaveCountGreaterThanOrEqualTo(299);
            result.Should().OnlyHaveUniqueItems(x => x.HistoryId);
        }

        [Fact]
        public async Task ShouldLoadTagsHistoryWithParentChanges()
        {
            var loader = _loaderFixture.GetLoaderWithoutAuth();
            var page = await loader.GetTagHistoryPageAsync(
                new SearchToken("a43125946"),
                ct: TestContext.Current.CancellationToken);

            var removed = page.Results.Single(x => x.HistoryId == 43126039);
            removed.PostId.Should().Be("5679055");
            removed.ParentId.Should().BeNull();
            removed.ParentChanged.Should().BeTrue();

            var unchanged = page.Results.Single(x => x.HistoryId == 43126026);
            unchanged.ParentId.Should().Be("5404959");
            unchanged.ParentChanged.Should().BeFalse();
        }

        [Theory]
        [InlineData(null, "b")]
        [InlineData("a100", "a")]
        [InlineData("b10000", "b")]
        public async Task ShouldReturnNextCursor(string? page, string prefix)
        {
            var loader = _loaderFixture.GetLoaderWithoutAuth();
            var result = await loader.GetTagHistoryPageAsync(
                page is null ? null : new SearchToken(page),
                ct: TestContext.Current.CancellationToken);

            var id = prefix == "b"
                ? result.Results.Min(x => x.HistoryId)
                : result.Results.Max(x => x.HistoryId);
            result.NextToken.Should().Be(new SearchToken($"{prefix}{id}"));
        }

        [Fact]
        public async Task ShouldAdvanceNumberedPage()
        {
            var loader = _loaderFixture.GetLoaderWithoutAuth();
            var result = await loader.GetTagHistoryPageAsync(new("2"), ct: TestContext.Current.CancellationToken);

            result.NextToken.Should().Be(new SearchToken("3"));
        }
    }

    public class LoadPopularAsyncMethod(DanbooruApiLoaderFixture loaderFixture) : DanbooruLoaderTests(loaderFixture)
    {
        [Theory]
        [InlineData(PopularType.Day)]
        [InlineData(PopularType.Week)]
        [InlineData(PopularType.Month)]
        public async Task ShouldLoadPopularPosts(PopularType period)
        {
            var loader = _loaderFixture.GetLoaderWithoutAuth();
            var result = await loader.GetPopularPostsAsync(period);

            result.Results.Should().NotBeEmpty();
            result.Results[0].Id.Should().NotBeEmpty();
            result.Results[0].Title.Should().NotBeNullOrWhiteSpace();
            result.Results[0].Md5Hash.Should().NotBeNullOrWhiteSpace();
        }
    }

    public class LoadPostMetadataAsyncMethod(DanbooruApiLoaderFixture loaderFixture)
        : DanbooruLoaderTests(loaderFixture)
    {
        [Theory]
        [InlineData(2392459, "2392457", "2392458", "5697808e5f466160e3168f60bacd8e10")]
        [InlineData(5032478, null, "5038060", "0167ee4665c7cb7a26fcb02f4deefc07")]
        [InlineData(5314036, null, "6851213", "58da060fe06e9d27f12269da6ef8dbbb")]
        public async Task ShouldLoadParentAndChildren(int id, string? parent, string child, string hash)
        {
            var loader = _loaderFixture.GetLoaderWithoutAuth();
            var post = await loader.GetPostAsync(id);

            (post.Parent?.Id).Should().Be(parent);
            post.ChildrenIds.Should().Contain(new PostIdentity(child, hash, PlatformType.Danbooru));
        }

        [Theory]
        [InlineData(5666656, 17)]
        [InlineData(4278890, 411)]
        public async Task ShouldLoadUgoiraFilesAndFrameDelays(int id, int frameCount)
        {
            var loader = _loaderFixture.GetLoaderWithoutAuth();
            var post = await loader.GetPostAsync(id);

            post.OriginalUrl.Should().EndWith(".zip");
            post.SampleUrl.Should().EndWith(".webm");
            post.PreviewUrl.Should().EndWith(".jpg");
            post.UgoiraFrameDelays.Should().HaveCount(frameCount);
            post.UgoiraFrameDelays.Should().OnlyContain(delay => delay > 0);
        }

        [Fact]
        public async Task ShouldLoadNotes()
        {
            var loader = _loaderFixture.GetLoaderWithoutAuth();
            var post = await loader.GetPostAsync(5176287);

            var note = post.Notes!.Single(x => x.Id == "3187987");
            note.Text.Should().NotBeNullOrWhiteSpace();
            note.Point.Should().Be(new Position(469, 1448));
            note.Size.Should().Be(new Size(56, 147));
        }

        [Fact]
        public async Task ShouldLoadMetaTags()
        {
            var loader = _loaderFixture.GetLoaderWithoutAuth();
            var post = await loader.GetPostAsync(3811474);

            post.Tags.Should().Contain(new Tag("meta", "absurdres"));
        }

        [Fact]
        public async Task ShouldLoadMultiplePoolsWithPositions()
        {
            var loader = _loaderFixture.GetLoaderWithoutAuth();
            var post = await loader.GetPostAsync(599785);

            var pools = await post.PoolsGetter!(post);

            pools.Should().HaveCountGreaterThan(1);
            pools.Should().OnlyHaveUniqueItems(pool => pool.Id);
            pools.Should().OnlyContain(pool => pool.Position >= 0);
        }

        [Fact]
        public async Task ShouldMapRatings()
        {
            var loader = _loaderFixture.GetLoaderWithoutAuth();

            (await loader.GetPostAsync(5765281)).SafeRating.IsGeneral.Should().BeTrue();
            (await loader.GetPostAsync(5372463)).SafeRating.IsSensitive.Should().BeTrue();
            (await loader.GetPostAsync(5026269)).SafeRating.IsQuestionable.Should().BeTrue();
            (await loader.GetPostAsync(236059)).SafeRating.IsExplicit.Should().BeTrue();
        }

        [Fact]
        public async Task ShouldKeepAvailableFilesOnDeletedPosts()
        {
            var loader = _loaderFixture.GetLoaderWithoutAuth();
            var post = await loader.GetPostAsync(5707498);

            post.ExistState.Should().Be(ExistState.MarkDeleted);
            post.OriginalUrl.Should().EndWith("048ada39ac99ff0b1b23ddc0c428b02b.jpg");
            post.Tags.Should().NotBeEmpty();
        }

        [Theory]
        [InlineData("5069825")]
        [InlineData("5767795")]
        public async Task ShouldGetBannedPostWithSomeData(string id)
        {
            var loader = _loaderFixture.GetLoaderWithoutAuth();
            var post = await loader.GetPostAsync(id);

            post.ExistState.Should().Be(ExistState.MarkDeleted);
            post.OriginalUrl.Should().BeNullOrEmpty();
            post.Tags.Should().NotBeEmpty();
        }

        [Fact]
        public async Task ShouldGetByMd5WithFullData()
        {
            const string hash = "7fb1c60a41e2f71684835e9c9bdaa2d9";
            var loader = _loaderFixture.GetLoaderWithoutAuth();
            var post = await loader.GetPostByMd5Async(hash);

            post.Should().NotBeNull();
            post.Id.Should().Be(new PostIdentity("7492612", hash, PlatformType.Danbooru));
            post.OriginalUrl.Should().EndWith($"{hash}.jpg");
            var pools = await post.PoolsGetter!(post);
            pools.Should().Contain(pool => pool.Position > 0);
        }

        [Fact]
        public async Task ShouldGetBannedPostByMd5WithSomeData()
        {
            var loader = _loaderFixture.GetLoaderWithoutAuth();
            var post = await loader.GetPostByMd5Async("b9b933c1835d043ec38cbefbe78554eb");

            post.Should().NotBeNull();
            post.Id.Id.Should().Be("5767795");
            post.ExistState.Should().Be(ExistState.MarkDeleted);
            post.OriginalUrl.Should().BeNullOrEmpty();
            post.Tags.Should().NotBeEmpty();
        }
    }
}
