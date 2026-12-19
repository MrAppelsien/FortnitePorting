using System.Collections.Concurrent;
using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Objects;
using CUE4Parse.UE4.Objects.UObject;
using FortnitePorting.CUE4Parse.Extensions;
using FortnitePorting.Exporting;

namespace FortnitePorting.Cli;

public static class Weapons
{
    public const string SEARCH_DESCRIPTION = "Only the weapons whose id or name contains this";
    public const string LIST_DESCRIPTION = "Each weapon's path, name and stats row (DataTable:Row), for dump";

    private static readonly RegistryFilter Filter = new(
        ClassNames: ["FortWeaponRangedItemDefinition", "FortWeaponMeleeItemDefinition", "FortWeaponMeleeDualWieldItemDefinition",
            "FortCreativeWeaponRangedItemDefinition", "FortCreativeWeaponMeleeItemDefinition", "AthenaGadgetItemDefinition"],
        AllowNames: [],
        HideNames: [],
        DisallowedNames: ["_Harvest", "Weapon_Pickaxe_", "Weapons_Pickaxe_", "Dev_WID"],
        LoadHiddenAssets: true);

    public static async Task<List<string>> ListAsync(GameFiles files, string? search, CancellationToken cancellationToken)
    {
        var weapons = new ConcurrentBag<(UObject Asset, string Name)>();
        await Parallel.ForEachAsync(Filter.Apply(files.AssetRegistry),
            new ParallelOptions { MaxDegreeOfParallelism = Math.Max(2, Environment.ProcessorCount / 2), CancellationToken = cancellationToken },
            async (entry, _) =>
            {
                if (await files.Provider.SafeLoadPackageObjectAsync(entry.ObjectPath) is { } asset)
                    weapons.Add((asset, Outfits.DisplayName(asset)));
            });

        return weapons
            .Where(weapon => search is null || weapon.Asset.Name.Contains(search, StringComparison.OrdinalIgnoreCase) || weapon.Name.Contains(search, StringComparison.OrdinalIgnoreCase))
            .OrderBy(weapon => weapon.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(weapon => weapon.Asset.Name, StringComparer.OrdinalIgnoreCase)
            .Select(weapon => $"{weapon.Asset.GetPathName()}\t{weapon.Name}\t{StatsRow(weapon.Asset)}")
            .ToList();
    }

    private static string StatsRow(UObject weapon) =>
        weapon.TryGetValue(out FStructFallback handle, "WeaponStatHandle")
        && handle.TryGetValue(out FPackageIndex table, "DataTable")
        && handle.TryGetValue(out FName row, "RowName")
            ? $"{table.ResolvedObject?.GetPathName() ?? table.Name}:{row.Text}"
            : "";
}
