using AwesomeAssertions;
using Flurl.Http.Configuration;
using Flurl.Http.Testing;
using Imouto.BooruParser.Implementations.Rule34;
using Microsoft.Extensions.Options;

namespace Imouto.BooruParser.Tests.Loaders;

public sealed class Rule34LoaderTests
{
    private const string Endpoint = "https://api.rule34.xxx/index.php*";
    private const string Hash = "0123456789abcdef0123456789abcdef";

    private readonly Rule34ApiLoader _loader = new(new FlurlClientCache(), Options.Create(new Rule34Settings
    {
        ApiKey = "test",
        UserId = 1,
        BotUserAgent = "Imouto.Tests",
        PauseBetweenRequestsInMs = 0
    }));

    [Fact]
    public async Task ShouldPreferDetailedTagsWhenLookingUpById()
    {
        using var http = new HttpTest();
        http.RespondWith(
            $$"""
            [{
                "id": 42, "hash": "{{Hash}}", "rating": "explicit", "change": 86400,
                "owner": "art_studio", "tags": "blue_sky artist_name",
                "tag_info": [{"type":"tag","tag":"blue_sky"}, {"type":"artist","tag":"artist_name"}]
            }]
            """);

        var post = await _loader.GetPostAsync(42);

        http.ShouldHaveCalled(Endpoint).WithQueryParams(new { s = "post", id = 42, fields = "tag_info" });
        http.CallLog.Should().ContainSingle();
        post.Id.Should().Be(new PostIdentity("42", Hash, PlatformType.Rule34));
        post.Tags.Should().Equal(new Tag("general", "blue sky"), new Tag("artist", "artist name"));
        post.Uploader.Name.Should().Be("art studio");
        post.CreateDate.Should().Be(DateTimeOffset.UnixEpoch.AddDays(1));
    }

    [Fact]
    public async Task ShouldFallBackToPlainTagsAndLoadActiveNotesByMd5()
    {
        using var http = new HttpTest();
        http.RespondWith(
            $$"""
            [{
                "id": 42, "hash": "{{Hash}}", "rating": "explicit", "owner": "studio",
                "tags": "blue_sky  clouds", "has_notes": true
            }]
            """);
        http.RespondWith(
            """
            <notes>
                <note id="10" x="0" y="0" width="1" height="2" body="Last"/>
                <note id="3" is_active="False"/>
                <note id="2" x="7" y="13" width="23" height="31" body="A &amp; B"/>
            </notes>
            """);

        var post = await _loader.GetPostByMd5Async(Hash);

        http.ShouldHaveCalled(Endpoint).WithQueryParams(new { tags = $"md5:{Hash}", fields = "tag_info" });
        http.ShouldHaveCalled(Endpoint).WithQueryParams(new { s = "note", post_id = 42 });
        post.Should().NotBeNull();
        post.Tags.Should().Equal(new Tag("general", "blue sky"), new Tag("general", "clouds"));
        post.Notes.Should().Equal(
            new Note("2", "A & B", new Position(13, 7), new Size(23, 31)),
            new Note("10", "Last", new Position(0, 0), new Size(1, 2)));
    }

    [Fact]
    public async Task ShouldThrowForMissingIdButReturnNullForMissingHash()
    {
        using var http = new HttpTest();
        http.RespondWith("[]");

        var exception = await Assert.ThrowsAsync<PostNotFoundException>(() => _loader.GetPostAsync(42));
        exception.PostId.Should().Be("42");
        exception.Booru.Should().Be("Rule34");
        (await _loader.GetPostByMd5Async(Hash)).Should().BeNull();
    }

    [Fact]
    public async Task ShouldKeepSearchTagsWhenNavigatingBothDirections()
    {
        using var http = new HttpTest();
        http.RespondWith("""[{"id":42,"tags":"blue_sky"}]""");

        var first = await _loader.SearchAsync("blue_sky");
        var next = await _loader.GetNextPageAsync(first);
        var previous = await _loader.GetPreviousPageAsync(next);

        first.Results.Single().Title.Should().Be("blue_sky");
        (first.PageNumber, next.PageNumber, previous.PageNumber).Should().Be((0, 1, 0));
        http.ShouldHaveCalled(Endpoint).WithQueryParams(new { tags = "blue_sky", pid = 0 }).Times(2);
        http.ShouldHaveCalled(Endpoint).WithQueryParams(new { tags = "blue_sky", pid = 1 }).Times(1);
    }
}
