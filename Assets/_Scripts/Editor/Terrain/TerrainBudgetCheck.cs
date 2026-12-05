using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

public struct TerrainTileBudgetResult
{
    public bool isOverBudget;
    public int decalCount;
    public int propCount;
    public int maskResolution;
    public int meshVertexCount;
    public int ribbonVertexCount;
    public string summary;
}

public struct TerrainBudgetInput
{
    public Vector2Int tileCoordinate;
    public int decalCount;
    public int propCount;
    public int ribbonVertexCount;
    public int groundVertexCount;
    public int maskResolution;
    public float diskMegabytes;
    public int flowFieldMapCount;
    public int navGridCellCount;
}

public struct TerrainBudgetFinding
{
    public TerrainPlatformTier tier;
    public string what;
    public float actual;
    public float limit;
    public string plainMessage;
}

public static class TerrainBudgetCheck
{
    private const int DefaultFlowFieldMapCount = 50;
    private const int FlowFieldBytesPerCell = 12;
    private const float BytesPerMegabyte = 1048576f;

    public static TerrainTileBudgetResult Evaluate(TerrainTile tile)
    {
        TerrainTileBudgetResult result = new TerrainTileBudgetResult();
        CountMarkers(tile, out result.decalCount, out result.propCount);

        MeshFilter groundMeshFilter = tile.GetComponentInChildren<MeshFilter>(true);
        bool hasMesh = groundMeshFilter != null && groundMeshFilter.sharedMesh != null;
        result.meshVertexCount = hasMesh ? groundMeshFilter.sharedMesh.vertexCount : 0;
        result.maskResolution = TerrainTileAssets.MaskResolutionFor(tile);

        Transform ribbonsRoot = tile.transform.Find("Ribbons");
        if (ribbonsRoot != null)
        {
            foreach (MeshFilter ribbonMeshFilter in ribbonsRoot.GetComponentsInChildren<MeshFilter>(true))
            {
                if (ribbonMeshFilter.sharedMesh != null)
                    result.ribbonVertexCount += ribbonMeshFilter.sharedMesh.vertexCount;
            }
        }

        TerrainBudgetInput input = new TerrainBudgetInput
        {
            tileCoordinate = tile.tileCoordinate,
            decalCount = result.decalCount,
            propCount = result.propCount,
            ribbonVertexCount = result.ribbonVertexCount,
            groundVertexCount = result.meshVertexCount,
            maskResolution = result.maskResolution,
            diskMegabytes = 0f,
            flowFieldMapCount = 0,
            navGridCellCount = 0
        };

        TerrainPlatformProfile activeProfile = TerrainPlatformProfile.Active;
        TerrainPlatformProfile[] allTierProfiles = CreateAllTierPresets();
        List<TerrainBudgetFinding> findings;
        try
        {
            for (int profileIndex = 0; profileIndex < allTierProfiles.Length; profileIndex++)
            {
                if (allTierProfiles[profileIndex].tier != activeProfile.tier)
                    continue;
                Object.DestroyImmediate(allTierProfiles[profileIndex]);
                allTierProfiles[profileIndex] = activeProfile;
            }
            findings = FindOverBudget(input, allTierProfiles);
        }
        finally
        {
            foreach (TerrainPlatformProfile temporaryProfile in allTierProfiles)
            {
                if (temporaryProfile != null && temporaryProfile != activeProfile)
                    Object.DestroyImmediate(temporaryProfile);
            }
        }

        result.isOverBudget = findings.Count > 0;

        int decalsPlusProps = result.decalCount + result.propCount;
        bool overMarkers = decalsPlusProps > activeProfile.maxDecalsPlusPropsPerTile;
        bool overMask = result.maskResolution > activeProfile.defaultMaskResolution;
        bool overMesh = result.meshVertexCount > activeProfile.maxGroundVerticesPerTile;
        bool overRibbons = result.ribbonVertexCount > activeProfile.maxRibbonVerticesPerTile;
        bool overInteractableProps = result.propCount > activeProfile.maxInteractablePropsPerTile;

        string markerPart = decalsPlusProps + " / " + activeProfile.maxDecalsPlusPropsPerTile + " decals+props" + (overMarkers ? " OVER" : "");
        string maskPart = "mask " + result.maskResolution + (overMask ? " OVER" : "");
        string meshPart = result.meshVertexCount + " verts" + (overMesh ? " OVER" : "");
        string interactablePart = "Interactable props " + result.propCount + " / " + activeProfile.maxInteractablePropsPerTile + (overInteractableProps ? " OVER" : "");
        result.summary = markerPart + ", " + interactablePart + ", " + maskPart + ", " + meshPart;
        if (result.ribbonVertexCount > 0)
            result.summary += ", " + result.ribbonVertexCount + " ribbon verts" + (overRibbons ? " OVER" : "");

        if (findings.Count > 0)
        {
            List<string> plainMessages = new List<string>(findings.Count);
            foreach (TerrainBudgetFinding finding in findings)
                plainMessages.Add(finding.plainMessage);
            result.summary += " | " + string.Join(" ", plainMessages);
        }
        return result;
    }

    public static bool TryEvaluateByCoordinate(Vector2Int coordinate, out TerrainTileBudgetResult result)
    {
        TerrainTile[] openTiles = Object.FindObjectsByType<TerrainTile>(FindObjectsInactive.Include);
        foreach (TerrainTile openTile in openTiles)
        {
            if (openTile.tileCoordinate != coordinate)
                continue;
            result = Evaluate(openTile);
            return true;
        }
        result = default;
        return false;
    }

    public static TerrainPlatformProfile[] CreateAllTierPresets()
    {
        return new TerrainPlatformProfile[]
        {
            TerrainPlatformProfile.CreatePreset(TerrainPlatformTier.PC),
            TerrainPlatformProfile.CreatePreset(TerrainPlatformTier.SteamDeck),
            TerrainPlatformProfile.CreatePreset(TerrainPlatformTier.Switch)
        };
    }

    public static float FlowFieldMegabytes(int mapCount, int cellCount)
    {
        int effectiveMapCount = mapCount <= 0 ? DefaultFlowFieldMapCount : mapCount;
        return (float)effectiveMapCount * cellCount * FlowFieldBytesPerCell / BytesPerMegabyte;
    }

    public static List<TerrainBudgetFinding> FindOverBudget(in TerrainBudgetInput input, IReadOnlyList<TerrainPlatformProfile> profiles)
    {
        List<TerrainBudgetFinding> findings = new List<TerrainBudgetFinding>();
        for (int profileIndex = 0; profileIndex < profiles.Count; profileIndex++)
        {
            TerrainPlatformProfile profile = profiles[profileIndex];
            if (profile == null)
                continue;

            AddIfOver(findings, input, profile, "decals and props", input.decalCount + input.propCount, profile.maxDecalsPlusPropsPerTile, false);
            AddIfOver(findings, input, profile, "interactable props", input.propCount, profile.maxInteractablePropsPerTile, false);
            AddIfOver(findings, input, profile, "ribbon vertices", input.ribbonVertexCount, profile.maxRibbonVerticesPerTile, false);
            AddIfOver(findings, input, profile, "ground vertices", input.groundVertexCount, profile.maxGroundVerticesPerTile, false);
            if (input.diskMegabytes > 0f)
                AddIfOver(findings, input, profile, "disk megabytes", input.diskMegabytes, profile.maxDiskMegabytesPerWildernessTile, true);
            AddIfOver(findings, input, profile, "mask resolution", input.maskResolution, profile.defaultMaskResolution, false);
        }
        return findings;
    }

    private static void AddIfOver(List<TerrainBudgetFinding> findings, in TerrainBudgetInput input, TerrainPlatformProfile profile,
        string what, float actual, float limit, bool useOneDecimal)
    {
        if (actual <= limit)
            return;

        string numberFormat = useOneDecimal ? "F1" : "N0";
        string plainMessage = "Tile (" + input.tileCoordinate.x.ToString(CultureInfo.InvariantCulture) + ", "
            + input.tileCoordinate.y.ToString(CultureInfo.InvariantCulture) + "): "
            + actual.ToString(numberFormat, CultureInfo.InvariantCulture) + " " + what + ". "
            + TierDisplayName(profile.tier) + " allows " + limit.ToString(numberFormat, CultureInfo.InvariantCulture) + ".";
        findings.Add(new TerrainBudgetFinding
        {
            tier = profile.tier,
            what = what,
            actual = actual,
            limit = limit,
            plainMessage = plainMessage
        });
    }

    private static string TierDisplayName(TerrainPlatformTier tier)
    {
        switch (tier)
        {
            case TerrainPlatformTier.SteamDeck:
                return "Steam Deck";
            case TerrainPlatformTier.Switch:
                return "Switch";
            default:
                return "PC";
        }
    }

    // Each marker component is one placed instance, so the count is the component count.
    private static void CountMarkers(TerrainTile tile, out int decalCount, out int propCount)
    {
        decalCount = tile.GetComponentsInChildren<TerrainDecalMarker>(true).Length;
        propCount = tile.GetComponentsInChildren<TerrainScatterMarker>(true).Length;
    }
}
