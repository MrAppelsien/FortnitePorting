using System;
using System.Collections.Generic;
using System.Linq;
using CUE4Parse_Conversion.Textures;
using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Exports.Animation;
using CUE4Parse.UE4.Assets.Exports.Texture;
using CUE4Parse.UE4.Assets.Objects;
using CUE4Parse.UE4.Objects.UObject;
using CUE4Parse.Utils;
using FortnitePorting.CUE4Parse.Models.Fortnite;
using FortnitePorting.CUE4Parse.Models.Fortnite.Enums;
using FortnitePorting.Exporting.Styles;
using FortnitePorting.Extensions;
using Serilog;

namespace FortnitePorting.Models.Assets.Asset;

public partial class AssetInfo : Base.BaseAssetInfo
{
    public new AssetItem Asset
    {
        get => (AssetItem) base.Asset;
        private init => base.Asset = value;
    }
    
    public AssetInfo(AssetItem asset)
    {
        Asset = asset;
        if (Asset.CreationData.Object is null) return;
        
        foreach (var channel in CosmeticVariants.Channels(Asset.CreationData.Object))
        {
            StyleInfos.Add(new AssetStyleInfo(channel, Asset.IconDisplayImage));
        }

        if (Asset.CreationData.ExportType is EExportType.Emote)
        {
            var maleBaseAnimation = Asset.CreationData.Object.GetOrDefault<UAnimMontage?>("Animation");
            maleBaseAnimation ??= Asset.CreationData.Object.GetOrDefault<UAnimMontage?>("FrontEndAnimation");
            
            var femaleBaseAnimation = Asset.CreationData.Object.GetOrDefault<UAnimMontage?>("AnimationFemaleOverride");
            var animationOverrides = Asset.CreationData.Object.GetOrDefault<FStructFallback[]>("AnimationOverrides", []);

            var sizedAnimations = new Dictionary<string, UAnimMontage>();

            if (maleBaseAnimation is not null)
                sizedAnimations.Add($"Male Medium ({maleBaseAnimation.Name})", maleBaseAnimation);
            
            if (femaleBaseAnimation is not null)
                sizedAnimations.Add($"Female Medium ({femaleBaseAnimation.Name})", femaleBaseAnimation);

            foreach (var animationOverride in animationOverrides)
            {
                var montage = animationOverride.GetOrDefault<UAnimMontage?>("EmoteMontage");
                if (montage is null) continue;
                
                var gender = animationOverride.GetEnumOrDefault<EFortCustomGender>("Gender").ToString();
                var bodyType = animationOverride.GetEnumOrDefault<EFortCustomBodyType>("BodyType").ToString();
                sizedAnimations.Add($"{gender} {bodyType} ({montage.Name})", montage);
            }

            if (sizedAnimations.Count > 0)
            {
                var sizedStyleDatas = sizedAnimations
                    .Select(kvp => new AnimStyleData(kvp.Key, kvp.Value))
                    .ToArray();
            
                StyleInfos.Add(new AssetStyleInfo("Animation Type", sizedStyleDatas));
            }
        }
        
        if (Asset.CreationData.ExportType is EExportType.Prefab)
        {
            var playsetProps = Asset.CreationData.Object.GetOrDefault<FSoftObjectPath[]>("AssociatedPlaysetProps", []); 
            
            var styleDatas = new List<ObjectStyleData>();
            foreach (var playsetPropPath in playsetProps)
            {
                if (!playsetPropPath.TryLoad(out var prop))
                    continue;
                
                var propIcon = prop.GetAnyOrDefault<UTexture2D>("SmallPreviewImage", "LargePreviewImage", "Icon", "LargeIcon");
                propIcon ??= prop.GetDataListItem<UTexture2D>("SmallPreviewImage", "LargePreviewImage", "Icon", "LargeIcon");
        
                if (propIcon?.Decode()?.ToWriteableBitmap() is not { } propBitmap)
                    continue;
                
                styleDatas.Add(new ObjectStyleData(prop.Name, prop, propBitmap)
                {
                    AssociatedExportType = EExportType.Prop
                });
            }
            
            StyleInfos.Add(new AssetStyleInfo("Individual Props", styleDatas)
            {
                RequiredSelection = false,
                MultiSelect = true,
                SelectedStyleIndex = -1
            });
        }
    }
    
    public AssetInfo(AssetItem asset, IEnumerable<string> stylePaths)
    {
        Asset = asset;
        if (Asset.CreationData.Object is null) return;

        var styleObjects = new List<UObject>();
        foreach (var stylePath in stylePaths)
        {
            if (UEParse.Provider.TryLoadPackageObject(stylePath, out var styleObject))
            {
                styleObjects.Add(styleObject);
            }
        }
        
        var styleInfo = new AssetStyleInfo("Styles", styleObjects, Asset.IconDisplayImage);
        if (styleInfo.StyleDatas.Count > 0) StyleInfos.Add(styleInfo);
    }
    
    public BaseStyleData[] GetSelectedStyles()
    {
        return StyleInfos
            .SelectMany<AssetStyleInfo, BaseStyleData>(info => info.MultiSelect ? info.SelectedItems : [info.SelectedStyle])
            .ToArray();
    }
    
    public BaseStyleData[] GetAllStyles()
    {
        return StyleInfos
            .SelectMany<AssetStyleInfo, BaseStyleData>(info => info.StyleDatas)
            .ToArray();
    }
}