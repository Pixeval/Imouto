using Flurl.Http.Configuration;
using Imouto.BooruParser.Implementations.Yandere;
using Microsoft.Extensions.Options;

namespace Imouto.BooruParser.Tests.Loaders.Fixtures;

public class YandereApiLoaderFixture
{
    private readonly IBooruApiLoader _loader = new YandereApiLoader(
        new FlurlClientCache(),
        Options.Create(new YandereSettings
        {
            PauseBetweenRequestsInMs = 0,
            BotUserAgent = "UnitTestBot/1.0"
        }));

    public IBooruApiLoader GetLoader() => _loader;
}
