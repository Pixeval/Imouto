using AwesomeAssertions;
using Flurl.Http.Configuration;
using Flurl.Http.Testing;
using Imouto.BooruParser.Implementations.Gelbooru;
using Microsoft.Extensions.Options;

namespace Imouto.BooruParser.Tests.Loaders;

public sealed class GelbooruLoaderTests
{
    private const string Endpoint = "https://gelbooru.com/index.php*";
    private const string Hash = "0123456789abcdef0123456789abcdef";

    private readonly GelbooruApiLoader _loader = new(new FlurlClientCache(), Options.Create(new GelbooruSettings
    {
        ApiKey = "test",
        UserId = 1,
        PauseBetweenRequestsInMs = 0
    }));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ShouldResolveTagsAndActiveNotesByIdOrMd5(bool byMd5)
    {
        using var http = new HttpTest();
        http.ForCallsTo(Endpoint).WithQueryParam("s", "post").RespondWith(
            $$"""
            {"post": [{
                "id": 42, "md5": "{{Hash}}", "created_at": "Sat Oct 22 02:03:36 -0500 2022",
                "rating": "sensitive", "owner": "art_studio", "tags": "blue_sky artist_name",
                "has_notes": "true", "sample_url": "https://example.org/sample.jpg"
            }]}
            """);
        http.ForCallsTo(Endpoint).WithQueryParam("s", "tag").RespondWith(
            """{"tag":[{"name":"artist_name","type":1}]}""");
        http.ForCallsTo(Endpoint).WithQueryParam("s", "note").RespondWith(
            """
            <notes>
                <note id="10" x="0" y="0" width="1" height="2" body="Last"/>
                <note id="3" is_active="false"/>
                <note id="2" x="7" y="13" width="23" height="31" body="&lt;b&gt;First&lt;/b&gt;"/>
            </notes>
            """);

        var post = byMd5
            ? await _loader.GetPostByMd5Async(Hash)
            : await _loader.GetPostAsync(42);

        http.ShouldHaveCalled(Endpoint).WithQueryParam("s", "post")
            .WithQueryParam(byMd5 ? "tags" : "id", byMd5 ? $"md5:{Hash}" : "42");
        http.ShouldHaveCalled(Endpoint).WithQueryParams(new { s = "tag", names = "blue_sky artist_name" });
        http.ShouldHaveCalled(Endpoint).WithQueryParams(new { s = "note", post_id = 42 });
        post.Should().NotBeNull();
        post.Id.Should().Be(new PostIdentity("42", Hash, PlatformType.Gelbooru));
        post.SampleUrl.Should().Be("https://example.org/sample.jpg");
        post.CreateDate.Should().Be(new DateTimeOffset(2022, 10, 22, 7, 3, 36, TimeSpan.Zero));
        post.Tags.Should().Equal(new Tag("general", "blue sky"), new Tag("artist", "artist name"));
        post.Notes.Should().Equal(
            new Note("2", "First", new Position(13, 7), new Size(23, 31)),
            new Note("10", "Last", new Position(0, 0), new Size(1, 2)));
    }

    [Fact]
    public async Task ShouldReportMissingIdWhenHtmlFallbackReturnsNotFound()
    {
        using var http = new HttpTest();
        http.RespondWith("{}").RespondWith("Not found", 404);

        var exception = await Assert.ThrowsAsync<PostNotFoundException>(() => _loader.GetPostAsync(42));

        http.ShouldHaveCalled(Endpoint).WithQueryParams(new { page = "post", s = "view", id = 42 });
        exception.PostId.Should().Be("42");
        exception.Booru.Should().Be("Gelbooru");
    }

    [Fact]
    public async Task ShouldReturnNullWhenMd5LookupAndHtmlFallbackFindNoPost()
    {
        using var http = new HttpTest();
        http.RespondWith("{}").RespondWith("<html><body>No results</body></html>");

        var post = await _loader.GetPostByMd5Async(Hash);

        http.ShouldHaveCalled(Endpoint).WithQueryParams(new { page = "post", s = "list", md5 = Hash });
        post.Should().BeNull();
    }

    [Fact]
    public async Task ShouldKeepSearchTagsWhenNavigatingBothDirections()
    {
        using var http = new HttpTest();
        http.RespondWith("""{"post":[{"id":42,"tags":"blue_sky"}]}""");

        var first = await _loader.SearchAsync("blue_sky");
        var next = await _loader.GetNextPageAsync(first);
        var previous = await _loader.GetPreviousPageAsync(next);

        first.Results.Single().Title.Should().Be("blue_sky");
        (first.PageNumber, next.PageNumber, previous.PageNumber).Should().Be((0, 1, 0));
        http.ShouldHaveCalled(Endpoint).WithQueryParams(new { tags = "blue_sky", pid = 0 }).Times(2);
        http.ShouldHaveCalled(Endpoint).WithQueryParams(new { tags = "blue_sky", pid = 1 }).Times(1);
    }
}
