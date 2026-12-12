using Flurl.Http.Configuration;
using Imouto.BooruParser.Implementations.Danbooru;
using Microsoft.Extensions.Options;

namespace Imouto.BooruParser.Tests.Loaders.Fixtures;

public class DanbooruApiLoaderFixture
{
    private readonly IBooruApiLoader _loader = new DanbooruApiLoader(
        new FlurlClientCache(),
        Options.Create(new DanbooruSettings
        {
            PauseBetweenRequestsInMs = 0,
            // Some endpoints require the user id in the user agent.
            BotUserAgent = "UnitTestBot/1.0; user #530402"
        }));

    public IBooruApiLoader GetLoaderWithoutAuth() => _loader;
}
