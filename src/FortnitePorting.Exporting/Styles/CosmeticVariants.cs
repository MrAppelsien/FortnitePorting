using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Objects;
using CUE4Parse.UE4.Objects.Core.i18N;
using CUE4Parse.UE4.Objects.Core.Math;
using CUE4Parse.UE4.Objects.GameplayTags;
using CUE4Parse.UE4.Objects.UObject;

namespace FortnitePorting.Exporting.Styles;

public record CosmeticChannel(string Name, FGameplayTag Tag, CosmeticStyle[] Styles);

public record CosmeticStyle(string Name, FStructFallback StyleData, FGameplayTag Tag)
{
    public virtual ExportStructStyle ToExportStyle() => new() { StyleData = StyleData };
}

public record CosmeticUniversalStyle() : CosmeticStyle(CosmeticVariants.UNIVERSAL_STYLE, new FStructFallback(), default);

public record CosmeticColorStyle(string Name, FStructFallback StyleData, FStructFallback ColorData, FLinearColor Color, bool IsParamSet) : CosmeticStyle(Name, StyleData, default)
{
    public override ExportStructStyle ToExportStyle() => new ExportColorStyle { StyleData = StyleData, ColorData = ColorData, IsParamSet = IsParamSet };
}

public static class CosmeticVariants
{
    public const string UNIVERSAL_STYLE = "Universal";

    public static IEnumerable<CosmeticChannel> Channels(UObject asset)
    {
        foreach (var variant in asset.GetOrDefault("ItemVariants", Array.Empty<UObject>()))
        {
            if (OptionsName(variant) is not { } optionsName) continue;

            // TODO: MaterialsToAlterForAllVariantMaterialParams handling (example in Wonder Onesie color styles)
            var styles = variant.ExportType switch
            {
                "FortCosmeticRichColorVariant" => ColorSwatchStyles(variant),
                "FortCosmeticMaterialParameterSetVariant" => ParamSetStyles(variant),
                _ => OptionStyles(variant, optionsName)
            };

            if (styles.Length > 0)
                yield return new CosmeticChannel(variant.GetOrDefault("VariantChannelName", new FText("Style")).Text, variant.GetOrDefault<FGameplayTag>("VariantChannelTag"), styles);
        }
    }

    private static string? OptionsName(UObject variant) => variant.ExportType switch
    {
        "FortCosmeticCharacterPartVariant" => "PartOptions",
        "FortCosmeticMaterialVariant" => "MaterialOptions",
        "FortCosmeticParticleVariant" => "ParticleOptions",
        "FortCosmeticMeshVariant" => "MeshOptions",
        "FortCosmeticGameplayTagVariant" => "GenericTagOptions",
        "FortCosmeticRichColorVariant" => "InlineVariant",
        "FortCosmeticMaterialParameterSetVariant" => "MaterialParameterSetChoices",
        "FortCosmeticMorphTargetVariant" => "MorphTargetOptions",
        "FortCosmeticLoadoutTagDrivenVariant" => "Variants",
        _ => null
    };

    private static CosmeticStyle[] OptionStyles(UObject variant, string optionsName)
    {
        var options = variant.GetOrDefault(optionsName, Array.Empty<FStructFallback>());
        if (options.Length == 0) return [];

        // TODO: If the universal style is added and VariantName is "", use RequiredCondition value as name?
        var styles = options
            .Where(option => option.GetOrDefault<FText?>("VariantName") is { } variantName && !variantName.Text.Equals("Empty", StringComparison.OrdinalIgnoreCase))
            .Select(option => new CosmeticStyle(option.Get<FText>("VariantName").Text, option, option.GetOrDefault<FGameplayTag>("CustomizationVariantTag")));

        return (variant.ExportType is "FortCosmeticLoadoutTagDrivenVariant" ? styles.Prepend(new CosmeticUniversalStyle()) : styles).ToArray();
    }

    private static CosmeticStyle[] ColorSwatchStyles(UObject colorVariant)
    {
        if (!colorVariant.TryGetValue(out FStructFallback inlineVar, "InlineVariant")
            || !inlineVar.TryGetValue(out FStructFallback richColorVar, "RichColorVar")
            || !richColorVar.TryGetValue(out FSoftObjectPath swatchPath, "ColorSwatchForChoices")
            || !swatchPath.TryLoad(out UObject colorSwatch)
            || !colorSwatch.TryGetValue(out FStructFallback[] colorPairs, "ColorPairs"))
            return [];

        return colorPairs.Select(color =>
        {
            var colorValue = color.GetOrDefault<FLinearColor>("ColorValue");
            var colorName = color.GetOrDefault("ColorName", new FName(colorValue.Hex));
            return new CosmeticColorStyle(colorName.PlainText, richColorVar, color, colorValue, false);
        }).ToArray<CosmeticStyle>();
    }

    private static CosmeticStyle[] ParamSetStyles(UObject colorVariant)
    {
        if (!colorVariant.TryGetValue(out FStructFallback inlineVar, "InlineVariant")
            || !inlineVar.TryGetValue(out UObject paramSet, "MaterialParameterSetChoices")
            || !paramSet.TryGetValue(out FStructFallback[] choices, "Choices"))
            return [];

        var colorStyles = new List<CosmeticStyle>();
        foreach (var color in choices)
        {
            if (!color.TryGetValue(out FInstancedStruct uiStruct, "UITileDisplayData")
                || !uiStruct.NonConstStruct.TryGetValue(out FLinearColor colorValue, "Color"))
                continue;

            var colorName = color.GetOrDefault("DisplayName", new FText(colorValue.Hex));
            colorStyles.Add(new CosmeticColorStyle(colorName.Text, inlineVar, color, colorValue, true));
        }

        return colorStyles.ToArray();
    }
}
