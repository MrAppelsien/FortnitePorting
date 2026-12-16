using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CUE4Parse_Conversion.Textures;
using CUE4Parse.GameTypes.FN.Enums;
using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Exports.Texture;
using CUE4Parse.UE4.Assets.Objects;
using CUE4Parse.UE4.Objects.Core.Math;
using CUE4Parse.UE4.Objects.UObject;
using CUE4Parse.Utils;
using FortnitePorting.Exporting.Styles;
using FortnitePorting.Extensions;
using SkiaSharp;
using AssetLoader = FortnitePorting.Models.Assets.Loading.AssetLoader;
using SkiaExtensions = FortnitePorting.Extensions.SkiaExtensions;

namespace FortnitePorting.Models.Assets;

public partial class AssetStyleInfo : ObservableObject
{
    [ObservableProperty] private string _channelName;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsVisible))] private ObservableCollection<BaseStyleData> _styleDatas = [];
    public bool IsVisible => StyleDatas.Count > 1;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(SelectionMode))] private bool _multiSelect = false;
    public SelectionMode SelectionMode => MultiSelect ? SelectionMode.Multiple : SelectionMode.Single;
    
    [ObservableProperty, NotifyPropertyChangedFor(nameof(SelectedStyle))] private int _selectedStyleIndex;
    [ObservableProperty] private ObservableCollection<BaseStyleData> _selectedItems = [];

    public BaseStyleData SelectedStyle => StyleDatas[SelectedStyleIndex];
    
    [ObservableProperty] private bool _requiredSelection = true;
    
    public AssetStyleInfo(CosmeticChannel channel, Bitmap fallbackPreviewImage)
    {
        ChannelName = channel.Name.ToLower().TitleCase();

        foreach (var style in channel.Styles)
        {
            StyleDatas.Add(style switch
            {
                CosmeticColorStyle color => new AssetColorStyleData(color.Name, color.StyleData, color.ColorData, CreateColorDisplayImage(color.Color).ToWriteableBitmap(), color.IsParamSet),
                CosmeticUniversalStyle => new AssetStyleData(style.Name, style.StyleData, UEParse.Provider.LoadPackageObject<UTexture2D>("/Game/UI/Foundation/Textures/Icons/Locker/T_Ui_Elastic_NoColor").Decode()!.ToWriteableBitmap()),
                // TODO: Add color-based icons for color styles?
                _ => new AssetStyleData(style.StyleData, style.StyleData.TryGetValue(out UTexture2D previewTexture, "PreviewImage") ? previewTexture.Decode()!.ToWriteableBitmap() : fallbackPreviewImage)
            });
        }

        SelectedStyleIndex = 0;
    }
    
    public AssetStyleInfo(string channelName, IEnumerable<UObject> styles, Bitmap fallbackPreviewImage)
    {
        MultiSelect = true;
        ChannelName = channelName;
        
        foreach (var style in styles)
        {
            var previewBitmap = fallbackPreviewImage;
            if (AssetLoader.GetIconPath(style) is { } iconPath
                && UEParse.Provider.TryLoadPackageObject<UTexture2D>(iconPath, out var texture)
                && texture.Decode()?.ToSkBitmap() is { } iconBitmap)
            {
                var rarity = style.GetOrDefault("Rarity", EFortRarity.Uncommon);
                if (style.GetDataListItem<FName?>("Rarity") is { } dataListRarityName
                        && Enum.TryParse(dataListRarityName.Text.SubstringAfter("::"), out EFortRarity dataListRarity))
                    rarity = dataListRarity;
                
                var image = CreateDisplayImage(iconBitmap, rarity);
                previewBitmap = image.ToWriteableBitmap();
            }
            

            StyleDatas.Add(new ObjectStyleData(style.Name, style, previewBitmap));
        }

        SelectedStyleIndex = 0;
    }
    
    public AssetStyleInfo(string channelName, IEnumerable<BaseStyleData> styles, bool multiSelect = false)
    {
        MultiSelect = multiSelect;
        ChannelName = channelName;
        
        foreach (var style in styles)
        {
            StyleDatas.Add(style);
        }

        SelectedStyleIndex = 0;
    }
    
    public SKBitmap CreateDisplayImage(SKBitmap iconBitmap, EFortRarity rarity = EFortRarity.Uncommon)
    {
        var bitmap = new SKBitmap(64, 64, iconBitmap.ColorType, SKAlphaType.Opaque);
        using (var canvas = new SKCanvas(bitmap))
        {
            var colors = UEParse.RarityColors[(int) rarity];
            var backgroundRect = new SKRect(0, 0, bitmap.Width, bitmap.Height);
            var backgroundPaint = new SKPaint { Shader = SkiaExtensions.RadialGradient(bitmap.Height, colors.Color1, colors.Color3) };
            canvas.DrawRect(backgroundRect, backgroundPaint);
            canvas.DrawBitmap(iconBitmap, backgroundRect);
        }

        return bitmap;
    }
    
    public SKBitmap CreateColorDisplayImage(FLinearColor color)
    {
        var bitmap = new SKBitmap(64, 64, SKColorType.Rgba8888, SKAlphaType.Opaque);
        using (var canvas = new SKCanvas(bitmap))
        {
            var backgroundRect = new SKRect(0, 0, bitmap.Width, bitmap.Height);
            var backgroundPaint = new SKPaint { Shader = SKShader.CreateColor(SKColor.Parse(color.Hex)) };
            canvas.DrawRect(backgroundRect, backgroundPaint);
        }

        return bitmap;
    }
}