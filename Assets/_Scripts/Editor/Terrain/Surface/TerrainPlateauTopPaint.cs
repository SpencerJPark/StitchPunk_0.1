#if UNITY_EDITOR
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

// A plateau with paintsTop owns the ground layer of its top: the compositor asks here, so the paint follows the plateau when it is
// moved or reshaped. A ramp is a way up from the lower ground and is never painted, whatever the plateau's top is.
public static class TerrainPlateauTopPaint
{
    public static bool AnyLoadedPlateauPaintsItsTop()
    {
        List<TerrainPlateau> plateaus = TerrainSurfaceTileAssembly.FindLoadedPlateaus();
        for (int plateauIndex = 0; plateauIndex < plateaus.Count; plateauIndex++)
            if (plateaus[plateauIndex].paintsTop) return true;
        return false;
    }

    // Returns true when any texel of the tile's mask was repainted.
    public static bool PaintLoadedPlateauTopsInto(TerrainTile tile, int resolution, Color32[] maskInOut)
    {
        // Same list and order the field is built from, so a field plateau index indexes it directly.
        List<TerrainPlateau> plateaus = TerrainSurfaceTileAssembly.FindLoadedPlateaus();
        bool anyPaints = false;
        bool[] paintsTop = new bool[plateaus.Count];
        Color32[] topColours = new Color32[plateaus.Count];
        for (int plateauIndex = 0; plateauIndex < plateaus.Count; plateauIndex++)
        {
            paintsTop[plateauIndex] = plateaus[plateauIndex].paintsTop;
            topColours[plateauIndex] = TerrainSplatCodec.ColourOfLayer(plateaus[plateauIndex].topLayer);
            anyPaints |= paintsTop[plateauIndex];
        }
        if (!anyPaints) return false;
        if (!TerrainSurfaceTileAssembly.TryBuildFieldForTile(tile, out TerrainSurfaceField field)) return false;

        Vector2 tileCentre = TerrainTile.CenterOfTile(tile.tileCoordinate);
        float halfTile = TerrainTile.TileSizeMetres * 0.5f;
        return PaintInto(field, paintsTop, topColours, new float2(tileCentre.x - halfTile, tileCentre.y - halfTile), TerrainTile.TileSizeMetres, resolution, maskInOut);
    }

    // Scanline fill per outline: a per-texel field sample tests every edge of every outline and a river channel has thousands.
    public static bool PaintInto(TerrainSurfaceField field, IReadOnlyList<bool> paintsTop, IReadOnlyList<Color32> topColours,
        float2 tileMinCornerWorld, float tileSizeMetres, int resolution, Color32[] maskInOut)
    {
        float texelSizeMetres = tileSizeMetres / resolution;
        List<int> paintingPlateaus = new List<int>();
        for (int plateauIndex = 0; plateauIndex < field.PlateauCount; plateauIndex++)
            if (plateauIndex < paintsTop.Count && paintsTop[plateauIndex] && field.IsPlateauActive(plateauIndex)) paintingPlateaus.Add(plateauIndex);
        if (paintingPlateaus.Count == 0) return false;
        // Parents first, so a stacked plateau's own layer lands over its parent's.
        paintingPlateaus.Sort((int left, int right) => field.StackDepth(left).CompareTo(field.StackDepth(right)));

        bool[] onRamp = new bool[resolution * resolution];
        float2[] rampCorners = new float2[4];
        List<float> crossings = new List<float>();
        for (int rampIndex = 0; rampIndex < field.RampCount; rampIndex++)
        {
            field.GetRampFootprintCorners(rampIndex, rampCorners);
            FillPolygon(rampCorners, tileMinCornerWorld, texelSizeMetres, resolution, crossings, onRamp, null, default, null);
        }

        bool paintedAny = false;
        for (int listIndex = 0; listIndex < paintingPlateaus.Count; listIndex++)
        {
            int plateauIndex = paintingPlateaus[listIndex];
            paintedAny |= FillPolygon(field.ResolvedOutline(plateauIndex), tileMinCornerWorld, texelSizeMetres, resolution, crossings, null, maskInOut, topColours[plateauIndex], onRamp);
        }
        return paintedAny;
    }

    // Marks flagsOut, or writes colour into maskOut except where skipWhere is set. Texel centres are tested, as the field's own point test does.
    private static bool FillPolygon(IReadOnlyList<float2> polygon, float2 tileMinCornerWorld, float texelSizeMetres, int resolution,
        List<float> crossings, bool[] flagsOut, Color32[] maskOut, Color32 colour, bool[] skipWhere)
    {
        if (polygon.Count < 3) return false;
        float minimumZ = float.MaxValue;
        float maximumZ = float.MinValue;
        for (int pointIndex = 0; pointIndex < polygon.Count; pointIndex++)
        {
            minimumZ = math.min(minimumZ, polygon[pointIndex].y);
            maximumZ = math.max(maximumZ, polygon[pointIndex].y);
        }
        int firstRow = math.max(0, (int)math.ceil((minimumZ - tileMinCornerWorld.y) / texelSizeMetres - 0.5f));
        int lastRow = math.min(resolution - 1, (int)math.floor((maximumZ - tileMinCornerWorld.y) / texelSizeMetres - 0.5f));

        bool wroteAny = false;
        for (int row = firstRow; row <= lastRow; row++)
        {
            float rowWorldZ = tileMinCornerWorld.y + (row + 0.5f) * texelSizeMetres;
            crossings.Clear();
            for (int pointIndex = 0, previousIndex = polygon.Count - 1; pointIndex < polygon.Count; previousIndex = pointIndex++)
            {
                float2 current = polygon[pointIndex];
                float2 previous = polygon[previousIndex];
                if ((current.y > rowWorldZ) == (previous.y > rowWorldZ)) continue;
                crossings.Add((previous.x - current.x) * (rowWorldZ - current.y) / (previous.y - current.y) + current.x);
            }
            crossings.Sort();

            for (int crossingIndex = 0; crossingIndex + 1 < crossings.Count; crossingIndex += 2)
            {
                int firstColumn = math.max(0, (int)math.ceil((crossings[crossingIndex] - tileMinCornerWorld.x) / texelSizeMetres - 0.5f));
                int lastColumn = math.min(resolution - 1, (int)math.ceil((crossings[crossingIndex + 1] - tileMinCornerWorld.x) / texelSizeMetres - 0.5f) - 1);
                for (int column = firstColumn; column <= lastColumn; column++)
                {
                    int texelIndex = row * resolution + column;
                    if (flagsOut != null)
                    {
                        flagsOut[texelIndex] = true;
                        wroteAny = true;
                    }
                    else if (skipWhere == null || !skipWhere[texelIndex])
                    {
                        maskOut[texelIndex] = colour;
                        wroteAny = true;
                    }
                }
            }
        }
        return wroteAny;
    }

    // A plateau that moved changes paint on the tiles it left and the tiles it reached; the edge tufts read the composite, so this runs before the mesh rebuild.
    public static void RecompositeIfPlateauTopPaintMayHaveChanged(TerrainTile tile)
    {
        bool paintedBefore = tile.tileData != null && tile.tileData.compositeHasPlateauTopPaint;
        if (paintedBefore || AnyLoadedPlateauPaintsItsTop()) TerrainCompositor.Composite(tile);
    }
}
#endif
