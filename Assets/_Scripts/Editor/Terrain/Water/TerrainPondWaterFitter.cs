#if UNITY_EDITOR
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;

// A pond is a hollow plateau plus a water body. When the hollow is moved or reshaped, the water body's box and level follow it,
// so the pond stays one thing to edit. A water body without fitsHollow is left alone.
[InitializeOnLoad]
public static class TerrainPondWaterFitter
{
    // The box must cover the whole hollow: water only draws inside the box, so a smaller one shows as a square sheet.
    public const float BoxMarginMetres = 2f;
    private const float BoxHalfHeightMetres = 50f;

    static TerrainPondWaterFitter()
    {
        TerrainTerraceEvents.PlateauChanged -= FitWaterBodiesOf;
        TerrainTerraceEvents.PlateauChanged += FitWaterBodiesOf;
    }

    private static void FitWaterBodiesOf(TerrainPlateau hollow)
    {
        if (hollow == null) return;
        foreach (TerrainWaterBody body in Object.FindObjectsByType<TerrainWaterBody>(FindObjectsInactive.Exclude))
        {
            if (body.fitsHollow != hollow) continue;
            TerrainGeneratedMarker marker = body.GetComponent<TerrainGeneratedMarker>();
            if (marker != null && marker.locked) continue;
            using (TerrainGeneratedLockWatcher.SuppressLocking())
            {
                if (Fit(body)) TerrainWaterEvents.RaiseBody(body);
            }
        }
    }

    // Returns true when the box or the level changed.
    public static bool Fit(TerrainWaterBody body)
    {
        TerrainPlateau hollow = body.fitsHollow;
        if (hollow == null) return false;
        List<float2> outline = hollow.BuildDetailedOutlineWorld();
        if (outline.Count < 3) return false;

        float2 minimum = outline[0];
        float2 maximum = outline[0];
        float lowestRimGround = float.MaxValue;
        Dictionary<Vector2Int, TerrainTileData> tileDataByCoordinate = new Dictionary<Vector2Int, TerrainTileData>();
        for (int pointIndex = 0; pointIndex < outline.Count; pointIndex++)
        {
            minimum = math.min(minimum, outline[pointIndex]);
            maximum = math.max(maximum, outline[pointIndex]);
            float groundHeight;
            if (TryGroundHeightWithoutPlateaus(outline[pointIndex], tileDataByCoordinate, out groundHeight)) lowestRimGround = math.min(lowestRimGround, groundHeight);
        }

        // No tile data under the rim (the pond was dragged off the world): keep the level it had.
        float waterLevel = lowestRimGround == float.MaxValue ? body.waterLevelMetres : lowestRimGround - body.waterBelowRimMetres;
        Vector3 boundsMin = new Vector3(minimum.x - BoxMarginMetres, waterLevel - BoxHalfHeightMetres, minimum.y - BoxMarginMetres);
        Vector3 boundsMax = new Vector3(maximum.x + BoxMarginMetres, waterLevel + BoxHalfHeightMetres, maximum.y + BoxMarginMetres);
        if (body.boundsMin == boundsMin && body.boundsMax == boundsMax && Mathf.Approximately(body.waterLevelMetres, waterLevel)) return false;

        Undo.RecordObject(body, "Fit pond water to its hollow");
        body.boundsMin = boundsMin;
        body.boundsMax = boundsMax;
        body.waterLevelMetres = waterLevel;
        EditorUtility.SetDirty(body);
        return true;
    }

    private static bool TryGroundHeightWithoutPlateaus(float2 worldPoint, Dictionary<Vector2Int, TerrainTileData> tileDataByCoordinate, out float groundHeight)
    {
        Vector2Int coordinate = TerrainTile.CoordinateContaining(new Vector3(worldPoint.x, 0f, worldPoint.y));
        TerrainTileData tileData;
        if (!tileDataByCoordinate.TryGetValue(coordinate, out tileData))
        {
            TerrainTile openTile = TerrainTileCreator.FindTileAt(coordinate);
            tileData = openTile != null && openTile.tileData != null
                ? openTile.tileData
                : AssetDatabase.LoadAssetAtPath<TerrainTileData>(TerrainTileAssets.TileDataPath(coordinate));
            tileDataByCoordinate[coordinate] = tileData;
        }

        groundHeight = tileData != null ? tileData.SampleBilinearExcludingRiver(worldPoint.x, worldPoint.y) : 0f;
        return tileData != null;
    }
}
#endif
