using System;
using System.Collections.Generic;
using System.IO;
using BetterKingdom.Collectors;
using BetterKingdom.Collectors.IndependentShop;

internal static class Program
{
    private static int Main()
    {
        try
        {
            PlacementOnlyArchitecture();
            IslandIdentityAndCleanup();
            PlacementEligibility();
            CustomArtAndClearance();
            Console.WriteLine("Independent Collector Shop v0.1.5 offline checks passed.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    private static void PlacementOnlyArchitecture()
    {
        string source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "IndependentShopRuntime.cs"));
        string plugin = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "IndependentShopPlugin.cs"));
        True(!source.Contains("IndependentCollectorPayable", StringComparison.Ordinal), "placement code has no custom Payable component");
        True(!source.Contains("AddComponent<Payable", StringComparison.Ordinal), "placement never activates a Payable component");
        True(!source.Contains("PayableManager", StringComparison.Ordinal), "placement does not register or clean up Payables");
        True(!source.Contains("HarmonyPatch", StringComparison.Ordinal) && !plugin.Contains("PatchAll", StringComparison.Ordinal), "no pickup Harmony patch is installed");
        True(!source.Contains("base.OnEnable(", StringComparison.Ordinal) &&
            !source.Contains("base.OnDisable(", StringComparison.Ordinal) &&
            !source.Contains("base.Awake(", StringComparison.Ordinal) &&
            !source.Contains("base.Start(", StringComparison.Ordinal) &&
            !source.Contains("base.OnDestroy(", StringComparison.Ordinal), "no injected lifecycle callback reenters native base lifecycle");
        True(!source.Contains(".AddShop(", StringComparison.Ordinal), "no ShopPlanner.AddShop call");
        True(!source.Contains(".SetPlacedShop(", StringComparison.Ordinal), "no ShopPlanner.SetPlacedShop call");
        True(!source.Contains("QueueNewShopForPlacement(", StringComparison.Ordinal), "no native shop placement queue call");
        True(source.Contains("GetShopPrefab(PayableShop.ShopType.Scythe)", StringComparison.Ordinal), "native Scythe prefab is queried only for visuals");
        True(source.Contains("IndependentShopArt.TryCreate(source", StringComparison.Ordinal), "fresh mod-owned root uses original kiosk pixel art");
        True(source.Contains("root.AddComponent<IndependentShopMarker>()", StringComparison.Ordinal), "building carries a mod-owned identity marker");
        True(source.Contains("if (_root != null)", StringComparison.Ordinal) &&
            source.Contains("TrackWallStateChange(kingdom)", StringComparison.Ordinal) &&
            !source.Contains("ValidatePlacedShop(", StringComparison.Ordinal), "live island root prevents repeated placement scans and movement-based invalidation");
        True(source.Contains("CleanupAllOwnedRoots(\"scene instance changed\")", StringComparison.Ordinal), "scene changes clean up old mod-owned buildings");
        True(source.Contains("CleanupAllOwnedRoots(\"runtime destroyed\")", StringComparison.Ordinal), "runtime unload cleans up the building");
        True(plugin.Contains("purchases=disabled (placement-only v0.1.5)", StringComparison.Ordinal), "plugin explicitly reports purchases disabled");
        True(source.Contains("[HideFromIl2Cpp]", StringComparison.Ordinal), "managed placement helper is hidden from IL2CPP injection");
        True(!source.Contains("AddComponent<BoxCollider2D>", StringComparison.Ordinal), "visual building has no player-blocking collider");
        True(!source.Contains("ValidatePlacedShop(", StringComparison.Ordinal), "ordinary updates do not revalidate against moving occupancy colliders");
        True(source.Contains("_record.HasPosition) candidates.Insert(0, _record.X)", StringComparison.Ordinal), "saved location is checked first and falls back to safe candidates");
        True(source.Contains("TrackWallStateChange(kingdom)", StringComparison.Ordinal), "wall changes are checked and invalidate unsafe mod-owned placement");
        True(source.Contains("CleanupAllOwnedRoots(\"active scene changed\")", StringComparison.Ordinal), "active scene changes trigger explicit cleanup");
        True(source.Contains("measured edge-gap=", StringComparison.Ordinal), "placement diagnostics include measured neighboring-shop distance");
        True(source.Contains("CurrentVisualVersion", StringComparison.Ordinal), "outdated or duplicate mod-owned roots are replaced safely");
        True(source.Contains("CurrentPlacementPolicyVersion", StringComparison.Ordinal) &&
            source.Contains("UpgradeSavedPlacementPolicy", StringComparison.Ordinal), "old saved coordinates are revalidated after placement-policy upgrades");
    }

    private static void IslandIdentityAndCleanup()
    {
        Equal("campaign-A:land:3", PrototypeRules.IslandIdentity("campaign-A", 3), "stable island identity");
        True(PrototypeRules.IslandIdentity("campaign-A", 3) != PrototypeRules.IslandIdentity("campaign-A", 4), "different islands have separate records");
        True(PrototypeRules.IslandIdentity("campaign-A", 3) != PrototypeRules.IslandIdentity("campaign-B", 3), "different campaigns have separate records");
        True(PrototypeRules.IslandIdentity("", 0) == null, "missing campaign key fails closed");
        Equal(PrototypeRules.IdentityTransition.CampaignOrIslandChanged,
            PrototypeRules.CompareIdentity(null, 0, "campaign-A:land:3", 1), "initial island identity initializes placement");
        Equal(PrototypeRules.IdentityTransition.SceneInstanceChanged,
            PrototypeRules.CompareIdentity("campaign-A:land:3", 8, "campaign-A:land:3", 9), "same island scene reload recreates at most one root");
        Equal(PrototypeRules.IdentityTransition.None,
            PrototypeRules.CompareIdentity("campaign-A:land:3", 9, "campaign-A:land:3", 9), "same scene does not instantiate another root");
        Equal(PrototypeRules.IdentityTransition.CampaignOrIslandChanged,
            PrototypeRules.CompareIdentity("campaign-A:land:3", 9, "campaign-A:land:4", 10), "island transition cleans old root and loads island record");
    }

    private static void PlacementEligibility()
    {
        var stone = new CandidateSegment(-10f, -4f, true, true, 2, 2);
        True(PrototypeRules.IsEligible(stone, -7f, 0f, 1f, true, true, 2), "Stone-or-better protected interval with ground and space accepted");
        True(!PrototypeRules.IsEligible(stone, -7f, 0f, 1f, false, true, 2), "missing ground rejected");
        True(!PrototypeRules.IsEligible(stone, -7f, 0f, 1f, true, false, 2), "occupied footprint rejected");
        True(!PrototypeRules.IsEligible(new CandidateSegment(-10f, -4f, true, true, 1, 2), -7f, 0f, 1f, true, true, 2), "Wood boundary rejected");
        True(!PrototypeRules.IsEligible(new CandidateSegment(-10f, -4f, false, true, 2, 2), -7f, 0f, 1f, true, true, 2), "damaged wall rejected");
        True(!PrototypeRules.IsEligible(new CandidateSegment(-2f, 2f, true, true, 2, 2), 0f, 0f, 1f, true, true, 2), "central segment rejected");

        List<float> ordered = PrototypeRules.CandidateXs(new List<CandidateSegment>
        {
            new CandidateSegment(6f, 12f, true, true, 2, 2),
            new CandidateSegment(-12f, -6f, true, true, 2, 2)
        }, 0f, 1f, null);
        True(ordered.Count > 0 && ordered[0] > 0f && Math.Abs(ordered[0]) == 7f,
            "deterministic placement prefers the nearest eligible slot on the right");
        var legacyRecord = new ShopRecord
        { CampaignKey = "campaign-A", Island = 3, X = 17.18f, Y = 0f, HasPosition = true, PlacementPolicyVersion = 1 };
        True(PrototypeRules.UpgradeSavedPlacementPolicy(legacyRecord, 2), "old farthest-first position is invalidated once");
        True(!legacyRecord.HasPosition && legacyRecord.X == 0f && legacyRecord.PlacementPolicyVersion == 2,
            "legacy placement is re-evaluated using the corrected policy");
        True(!PrototypeRules.UpgradeSavedPlacementPolicy(legacyRecord, 2), "placement migration is idempotent");
        True(PrototypeRules.ContinuousGround(0f, 6f, new List<GroundSpan>
        { new GroundSpan(0f, 3f, 0f, false), new GroundSpan(3f, 6f, 0f, false) }, 0.01f, out float groundY), "adjacent ground spans accepted");
        Equal(0f, groundY, "ground level preserved");
        True(!PrototypeRules.ContinuousGround(0f, 6f, new List<GroundSpan>
        { new GroundSpan(0f, 2.9f, 0f, false), new GroundSpan(3.1f, 6f, 0f, false) }, 0.01f, out _), "ground gap rejected");
    }

    private static void CustomArtAndClearance()
    {
        string assetPath = Path.Combine(AppContext.BaseDirectory, "collector-kiosk.px");
        True(ShopPixelAsset.TryParse(File.ReadAllText(assetPath), out ShopPixelAsset asset, out string error),
            "embedded kiosk pixel art parses: " + error);
        Equal(128, asset.Width, "updated kiosk pixel source width");
        Equal(64, asset.Height, "updated kiosk pixel source height");
        True(asset.ResizeNearest(256, 128).Width == 256, "nearest-neighbor native pixel scaling");

        var segments = new List<CandidateSegment>
        {
            new CandidateSegment(-12f, -4f, true, true, 2, 2),
            new CandidateSegment(4f, 12f, true, true, 2, 2)
        };
        var blockers = new List<PlacementBlocker> { new PlacementBlocker(-4f, -2f), new PlacementBlocker(2f, 4f) };
        List<float> candidates = PrototypeRules.CandidateXs(segments, 0f, 1f, blockers);
        bool left = false, right = false;
        for (int i = 0; i < candidates.Count; i++)
        {
            left |= candidates[i] < 0f;
            right |= candidates[i] > 0f;
            for (int b = 0; b < blockers.Count; b++)
                True(PrototypeRules.HasMeasuredShopClearance(candidates[i], 1f, blockers[b]), "native shop gaps derive from measured footprints");
        }
        True(left && right, "independent shop may use either side when each has a valid segment");
        True(candidates.Count > 0 && candidates[0] > 0f, "right-side candidates are preferred before left-side fallback");
        float previousRightDistance = -1f;
        bool leftSeen = false;
        for (int i = 0; i < candidates.Count; i++)
        {
            if (candidates[i] < 0f) leftSeen = true;
            else
            {
                True(!leftSeen, "all right-side candidates precede left-side fallbacks");
                float distance = Math.Abs(candidates[i]);
                True(previousRightDistance < 0f || distance >= previousRightDistance,
                    "right-side candidates are ordered nearest to farthest from center");
                previousRightDistance = distance;
            }
        }
        True(!HudParityRules.ShouldReplaceDayClockStatus(false, true, true),
            "original statistics remain until the unified pixel renderer is ready");

        string runtime = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "IndependentShopRuntime.cs"));
        string artSource = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "IndependentShopArt.cs"));
        True(!runtime.Contains(".SetPlacedShop(", StringComparison.Ordinal) &&
            !runtime.Contains(".AddShop(", StringComparison.Ordinal) &&
            !runtime.Contains("QueueNewShopForPlacement(", StringComparison.Ordinal), "no native shop registry writes");
        True(!runtime.Contains("AddComponent<Collider2D>", StringComparison.Ordinal) &&
            !runtime.Contains("AddComponent<Payable", StringComparison.Ordinal), "no collider or payment component on the kiosk");
        True(runtime.Contains("slotIndex < 4", StringComparison.Ordinal) &&
            runtime.Contains("Collector Bag Display Slot", StringComparison.Ordinal) &&
            runtime.Contains("bagObject.AddComponent<SpriteRenderer>()", StringComparison.Ordinal), "four independent decorative bag renderers are created");
        True(artSource.Contains("ImageConversion.LoadImage", StringComparison.Ordinal) &&
            artSource.Contains("new Il2CppStructArray<byte>(pngBytes)", StringComparison.Ordinal), "embedded PNGs use the verified IL2CPP Unity image loader");
        True(artSource.Contains("TextureFormat.RGBA32, false", StringComparison.Ordinal) &&
            artSource.Contains("FilterMode.Point", StringComparison.Ordinal) &&
            artSource.Contains("TextureWrapMode.Clamp", StringComparison.Ordinal) &&
            artSource.Contains("Sprite.Create", StringComparison.Ordinal) &&
            artSource.Contains("sortingLayerID", StringComparison.Ordinal) && artSource.Contains("sortingOrder", StringComparison.Ordinal),
            "runtime PNG sprites use point/clamp/no-mipmap, native PPU, material, and sorting metadata");
        PngDimensions shop = ReadPngDimensions(Path.Combine(AppContext.BaseDirectory, "collector-shop.png"));
        PngDimensions bag = ReadPngDimensions(Path.Combine(AppContext.BaseDirectory, "collector-bag.png"));
        PngDimensions satchel = ReadPngDimensions(Path.Combine(AppContext.BaseDirectory, "collector-satchel.png"));
        Equal(128, shop.Width, "shop production PNG width"); Equal(64, shop.Height, "shop production PNG height");
        Equal(14, bag.Width, "bag slot production PNG width"); Equal(20, bag.Height, "bag slot production PNG height");
        Equal(16, satchel.Width, "Collector satchel production PNG width"); Equal(16, satchel.Height, "Collector satchel production PNG height");
        True(shop.HasAlpha && bag.HasAlpha && satchel.HasAlpha, "production sprites are RGBA PNGs");
    }

    private static PngDimensions ReadPngDimensions(string path)
    {
        byte[] png = File.ReadAllBytes(path);
        byte[] signature = { 137, 80, 78, 71, 13, 10, 26, 10 };
        True(png.Length > 26, "PNG file has an IHDR chunk");
        for (int i = 0; i < signature.Length; i++) True(png[i] == signature[i], "PNG signature is valid");
        int width = (png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19];
        int height = (png[20] << 24) | (png[21] << 16) | (png[22] << 8) | png[23];
        return new PngDimensions(width, height, png[25] == 6);
    }

    private sealed class PngDimensions
    {
        internal readonly int Width;
        internal readonly int Height;
        internal readonly bool HasAlpha;
        internal PngDimensions(int width, int height, bool hasAlpha) { Width = width; Height = height; HasAlpha = hasAlpha; }
    }

    private static void True(bool value, string label)
    { if (!value) throw new InvalidOperationException("FAILED: " + label); }

    private static void Equal<T>(T expected, T actual, string label)
    { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new InvalidOperationException("FAILED: " + label); }
}
