using CUE4Parse.UE4.Objects.GameplayTags;
using CUE4Parse.Utils;
using FortnitePorting.Exporting.Styles;

namespace FortnitePorting.Cli;

public static class Styles
{
    public static string Key(this CosmeticChannel channel) => Key(channel.Tag, channel.Name);

    public static string Key(this CosmeticStyle style) => Key(style.Tag, style.Name);

    // like the app: a channel left out gets its first style, or all of them for a folder
    public static ExportStyleBase[] Select(IReadOnlyList<CosmeticChannel> channels, IReadOnlyDictionary<string, string> chosen, bool allByDefault)
    {
        if (chosen.Keys.FirstOrDefault(key => !channels.Any(channel => channel.Key().Equals(key, StringComparison.OrdinalIgnoreCase))) is { } unknownKey)
            throw new ArgumentException($"No style channel {unknownKey}: it has {string.Join(", ", channels.Select(channel => channel.Key()))}");

        return channels
            .SelectMany(channel => chosen.TryGetValue(channel.Key(), out var key)
                ? [channel.Styles.FirstOrDefault(style => style.Key().Equals(key, StringComparison.OrdinalIgnoreCase))
                   ?? throw new ArgumentException($"No style {key} in {channel.Key()}: it has {string.Join(", ", channel.Styles.Select(style => style.Key()))}")]
                : allByDefault ? channel.Styles : channel.Styles[..1])
            .Select(style => style.ToExportStyle())
            .ToArray<ExportStyleBase>();
    }

    private static string Key(FGameplayTag tag, string name)
    {
        if (!tag.IsValid()) return name;

        var tagName = tag.TagName.Text;
        return tagName.StartsWith("Cosmetics.Variant.") ? tagName.SubstringAfter("Cosmetics.Variant.").SubstringAfter('.') : tagName.SubstringAfterLast('.');
    }
}
