using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using Imouto.BooruParser.Implementations.Sankaku;
using Misaki;

namespace Imouto.BooruParser;

public static class BooruApiLoaderExtensions
{
    public static Task<Post> GetPostAsync(this IBooruApiLoader loader, int postId)
    {
        if (loader is SankakuApiLoader)
            throw new InvalidOperationException("Sankaku doesn't support getting post by int id");

        return loader.GetPostAsync(postId.ToString());
    }

    public static Task FavoritePostAsync(this IBooruApiAccessor loader, int postId)
    {
        if (loader is SankakuApiLoader)
            throw new InvalidOperationException("Sankaku doesn't support fav post by int id");

        return loader.PostFavoriteAsync(postId.ToString(), true);
    }

    public static int GetIntId(this PostIdentity postIdentity)
    {
        if (int.TryParse(postIdentity.Id, out var intId))
            return intId;

        throw new InvalidOperationException("This is probably is sankaku post, which doesn't support int id");
    }
}

public interface IBooruApiLoader : IGetArtworkService
{
    async Task<IArtworkInfo> IGetArtworkService.GetArtworkAsync(string id, CancellationToken token)
        => await GetPostAsync(id);

    ValueTask<ArtworkPage> IGetArtworkService.GetPageAsync(
        IPagedArtwork artwork,
        int pageIndex,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (artwork is not Post post || artwork.Platform != Platform)
            throw new ArgumentException("Expected a post from this Booru service.", nameof(artwork));
        if (pageIndex is not 0)
            throw new ArgumentOutOfRangeException(nameof(pageIndex));
        return ValueTask.FromResult(post.GetPage());
    }

    Task<Post> GetPostAsync(string postId);

    Task<Post?> GetPostByMd5Async(string md5);

    Task<SearchResult> SearchAsync(string tags);

    Task<SearchResult> GetNextPageAsync(SearchResult results);

    Task<SearchResult> GetPreviousPageAsync(SearchResult results);

    Task<SearchResult> GetPopularPostsAsync(PopularType type);

    Task<HistorySearchResult<TagHistoryEntry>> GetTagHistoryPageAsync(
        SearchToken? token,
        int limit = 100,
        CancellationToken ct = default);

    Task<HistorySearchResult<NoteHistoryEntry>> GetNoteHistoryPageAsync(
        SearchToken? token,
        int limit = 100,
        CancellationToken ct = default);
}

public interface IBooruApiAccessor : IPostFavoriteService;

/// <param name="Page">For danbooru: b{lowest-history-id-on-current-page}</param>
public record SearchToken(string Page);

public record SearchResult(IReadOnlyList<PostPreview> Results, string SearchTags, int PageNumber);

public record HistorySearchResult<T>(
    IReadOnlyList<T> Results,
    SearchToken? NextToken)
{
    public long? OldestHistoryId { get; init; }
}

public record PostPreview(string Id, string? Md5Hash, string Title, bool IsBanned, bool IsDeleted);

/// <summary>
/// OriginalUrl, SampleUrl and PostIdentity.Md5 are nulls when post is banned
/// </summary>
public record Post(
    PostIdentity Id,
    string OriginalUrl,
    string? SampleUrl,
    string? PreviewUrl,
    ExistState ExistState,
    DateTimeOffset CreateDate,
    Uploader Uploader,
    string? Source,
    Size FileResolution,
    ulong ByteSize,
    SafeRating SafeRating,
    IReadOnlyList<Tag> Tags,
    IReadOnlyList<Note>? Notes,
    PostIdentity? Parent = null) : IPagedArtwork, ISerializable
{
    [JsonIgnore]
    string IIdentityInfo.Id => Id.Id;

    [JsonIgnore]
    string IPlatformInfo.Platform => Id.Platform;

    [JsonIgnore]
    ILookup<ITagCategory, ITag> IArtworkInfo.Tags => Tags.ToLookup(t => t.Category, ITag (t) => t);

    [JsonIgnore]
    [field: AllowNull, MaybeNull]
    IReadOnlyCollection<FileSource> IArtworkInfo.Thumbnails => field ??= UgoiraFrameDelays is { Count: > 0 }
        ?
        [
            .. GetPreviewSources().Where(source =>
                !source.Uri.AbsolutePath.EndsWith(".webm", StringComparison.OrdinalIgnoreCase))
        ]
        : GetPreviewSources();

    private List<FileSource> GetPreviewSources()
    {
        var previews = new List<FileSource>();
        if (Uri.TryCreate(PreviewUrl, UriKind.Absolute, out var preview))
        {
            var size = IImageSize.Uniform(this, Id.PlatformType switch
            {
                PlatformType.Danbooru => 180,
                PlatformType.Gelbooru or PlatformType.Rule34 => 250,
                PlatformType.Yandere => 300,
                PlatformType.Sankaku => 600,
                _ => 100
            });
            previews.Add(new FileSource(size, preview));
        }
        if (Uri.TryCreate(SampleUrl, UriKind.Absolute, out var sample) && sample != preview)
        {
            var size = Id.PlatformType is PlatformType.Yandere
                ? IImageSize.Uniform(this, 1500)
                : IImageSize.FixWidth(this, Id.PlatformType switch
                {
                    PlatformType.Danbooru or PlatformType.Gelbooru or PlatformType.Rule34 => 850,
                    PlatformType.Sankaku => 2000,
                    _ => 1000
                });
            previews.Add(new FileSource(size, sample));
        }
        return previews;
    }

    internal ArtworkPage GetPage()
    {
        var previews = GetPreviewSources();
        var original = Uri.TryCreate(OriginalUrl, UriKind.Absolute, out var uri)
            ? new FileSource(this, uri)
            {
                ByteSize = ByteSize
            }
            : null;
        if (original is not null && UgoiraFrameDelays is { Count: > 0 } delays)
        {
            var zip = new ZipFrameSource(this, original.Uri, delays);
            return new ArtworkPage(zip)
            {
                Previews = [.. previews.Where(source => source.Uri != original.Uri)]
            };
        }
        var display = previews.PickMax() ?? original ?? previews.FirstOrDefault()
            ?? throw new InvalidOperationException($"Post {Id.Id} has no available image.");
        if (original?.Uri == display.Uri)
        {
            display = original;
            original = null;
        }
        return new ArtworkPage(display, original)
        {
            Previews =
            [
                .. previews.Where(source => source.Uri != display.Uri && source.Uri != original?.Uri)
            ]
        };
    }

    [JsonIgnore]
    IReadOnlyDictionary<string, object> IArtworkInfo.AdditionalInfo => new Dictionary<string, object>();

    [JsonIgnore]
    ImageType IArtworkInfo.ImageType => UgoiraFrameDelays is { Count: > 0 }
        ? ImageType.SingleAnimatedImage
        : ImageType.SingleImage;

    [JsonIgnore]
    int IArtworkInfo.TotalFavorite => -1;

    [JsonIgnore]
    int IArtworkInfo.TotalView => -1;

    [JsonIgnore]
    bool IArtworkInfo.IsFavorite => false;

    [JsonIgnore]
    public bool IsAiGenerated => false;

    [JsonIgnore]
    string IArtworkInfo.Description => "";

    [JsonIgnore]
    public Uri WebsiteUri => new(Id.PlatformType switch
    {
        PlatformType.Danbooru => "https://danbooru.donmai.us/posts/" + Id.Id,
        PlatformType.Gelbooru => "https://gelbooru.com/index.php?page=post&s=view&id=" + Id.Id,
        PlatformType.Sankaku => "https://chan.sankakucomplex.com/posts/show/" + Id.Id,
        PlatformType.Yandere => "https://yande.re/post/show/" + Id.Id,
        PlatformType.Rule34 => "https://rule34.xxx/index.php?page=post&s=view&id=" + Id.Id,
        _ => throw new ArgumentOutOfRangeException(nameof(Id.PlatformType))
    });

    [JsonIgnore]
    public Uri AppUri => new Uri($"pixeval://{Id.PlatformType}/{Id.Id}");

    [JsonIgnore]
    IReadOnlyList<IUser> IArtworkInfo.Authors => [];

    [JsonIgnore]
    IReadOnlyList<IUser> IArtworkInfo.Uploaders => [Uploader];

    [JsonIgnore]
    string IArtworkInfo.Title => "";

    [JsonIgnore]
    int IImageSize.Width => FileResolution.Width;

    [JsonIgnore]
    int IImageSize.Height => FileResolution.Height;

    int IPagedArtwork.PageCount => 1;

    public IReadOnlyList<int>? UgoiraFrameDelays { get; init; }

    public IReadOnlyList<PostIdentity>? ChildrenIds { get; init; }

    public IReadOnlyList<Pool>? Pools { get; init; }

    [JsonIgnore]
    public Func<Post, Task<IReadOnlyList<PostIdentity>>>? ChildrenIdsGetter { get => SwapReturn(ref field); init; }

    [JsonIgnore]
    public Func<Post, Task<IReadOnlyList<Pool>>>? PoolsGetter { get => SwapReturn(ref field); init; }

    [JsonIgnore]
    public Func<Post, Task<IReadOnlyList<Note>>>? NotesGetter { get => SwapReturn(ref field); init; }

    private static T? SwapReturn<T>(ref T? field) where T : class
    {
        var temp = field;
        field = null;
        return temp;
    }

    public string Serialize() => JsonSerializer.Serialize(this, PostJsonSerializerContext.Default.Post);

    public static Post Deserialize(string data) => JsonSerializer.Deserialize(data, PostJsonSerializerContext.Default.Post)!;

    [JsonIgnore]
    public string SerializeKey => typeof(Post).FullName!;
}

public enum ExistState { Exist, MarkDeleted, Deleted }

public enum PopularType { Day, Week, Month }

public record Pool(string Id, string Name, int Position);

public record Note(string Id, string Text, Position Point, Size Size);

public record Tag(string Type, string Name) : ITag
{
    [JsonIgnore] public ITagCategory Category => new TagCategory(Type);

    [JsonIgnore] public string Description => "";

    [JsonIgnore] public string TranslatedName { get; init; } = "";
}

public record PostIdentity(string Id, string Md5Hash, PlatformType PlatformType) : IIdentityInfo
{
    [JsonIgnore] public string Platform { get; } = PlatformType.GetString();

    public PostIdentity Fork(string id, string md5Hash) => new(id, md5Hash, PlatformType);

    public PostIdentity? TryFork(string? id, string? md5Hash)
    {
        if (id is null || md5Hash is null)
            return null;
        return new(id, md5Hash, PlatformType);
    }

    public PostIdentity? TryFork(long id, string? md5Hash)
    {
        if (id is 0 || md5Hash is null)
            return null;
        return new(id.ToString(), md5Hash, PlatformType);
    }

    public PostIdentity? TryFork(long? id, string? md5Hash)
    {
        if (id is { } i and not 0 && md5Hash is not null)
            return new(i.ToString(), md5Hash, PlatformType);
        return null;
    }
}

public enum PlatformType
{
    Danbooru,
    Gelbooru,
    Sankaku,
    Yandere,
    Rule34
}

public static class PlatformTypeHelper
{
    public static string GetString(this PlatformType type) =>
        type switch
        {
            PlatformType.Danbooru => "danbooru",
            PlatformType.Gelbooru => "gelbooru",
            PlatformType.Sankaku => "sankaku",
            PlatformType.Yandere => "yandere",
            PlatformType.Rule34 => "rule34",
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };
}

public record Uploader(string Id, string Name, PlatformType Platform) : IUser
{
    string IPlatformInfo.Platform => Platform.GetString();

    [JsonIgnore]
    public string Description => "";

    [JsonIgnore]
    public Uri WebsiteUri { get; } = new(Platform switch
    {
        PlatformType.Danbooru => "https://danbooru.donmai.us/users/" + Id,
        PlatformType.Gelbooru => "https://gelbooru.com/index.php?page=account&s=profile&id=" + Id,
        PlatformType.Sankaku => "https://chan.sankakucomplex.com/users/" + Name,
        PlatformType.Yandere => "https://yande.re/user/show/" + Id,
        PlatformType.Rule34 => "https://rule34.xxx/index.php?page=account&s=profile&uname=" + Name,
        _ => throw new ArgumentOutOfRangeException(nameof(Platform))
    });

    [JsonIgnore]
    public Uri? AppUri => null;

    [JsonIgnore]
    public IReadOnlyCollection<FileSource> Avatar => [];

    [JsonIgnore]
    public IReadOnlyDictionary<string, Uri> ContactInformation => new Dictionary<string, Uri>();

    [JsonIgnore]
    public IReadOnlyDictionary<string, object> AdditionalInfo => new Dictionary<string, object>();
}

public record struct Position(int Top, int Left);

public record struct Size(int Width, int Height);

public record TagHistoryEntry(
    long HistoryId,
    DateTimeOffset UpdatedAt,
    string PostId,
    string? ParentId,
    bool ParentChanged);

public record NoteHistoryEntry(long HistoryId, string PostId, DateTimeOffset UpdatedAt);

[JsonSerializable(typeof(Size))]
[JsonSerializable(typeof(Position))]
[JsonSerializable(typeof(Uploader))]
[JsonSerializable(typeof(PostIdentity))]
[JsonSerializable(typeof(Pool))]
[JsonSerializable(typeof(Tag))]
[JsonSerializable(typeof(Note))]
[JsonSerializable(typeof(Post))]
public partial class PostJsonSerializerContext : JsonSerializerContext;
