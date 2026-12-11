using HtmlAgilityPack;

namespace Imouto.BooruParser.Extensions;

internal static class HtmlNodeExtensions
{
    public static string GetRequiredAttribute(this HtmlNode node, string name) =>
        node.Attributes[name]?.Value ?? throw new FormatException($"Missing attribute '{name}' on <{node.Name}>.");
}
