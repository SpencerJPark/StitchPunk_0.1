#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Rock banks for a river: negative-height plateaus traced along it (TerrainRiverBankOutline), kept on the river as it is edited.
[InitializeOnLoad]
public static class TerrainRiverBankChannelBuilder
{
    public const string RockBankSourceFeatureId = "RiverRockBanks";

    static TerrainRiverBankChannelBuilder()
    {
        TerrainWaterEvents.RiverChanged -= RetraceChannelsOfRiver;
        TerrainWaterEvents.RiverChanged += RetraceChannelsOfRiver;
    }

    // One unbroken channel, a child of the river: a road never interrupts it (roads stop at both banks).
    public static TerrainRiverBankChannel CreateChannel(TerrainRiver river, float startFraction, float endFraction,
        float channelDepthMetres, float bankMarginMetres, TerrainCliffStyle cliffStyle)
    {
        if (river == null || river.Container == null || river.Container.CalculateLength() <= 0f) return null;

        GameObject channelObject = new GameObject(river.name + "_RockBanks");
        channelObject.transform.SetParent(river.transform, false);
        TerrainPlateau plateau = channelObject.AddComponent<TerrainPlateau>();
        plateau.cliffStyle = cliffStyle;
        plateau.detailSeed = 7919u;
        // The bed under the water is the Dirt river bed everywhere, banks included.
        plateau.paintsTop = true;
        plateau.topLayer = TerrainSplatLayer.Dirt;
        TerrainRiverBankChannel channel = channelObject.AddComponent<TerrainRiverBankChannel>();
        channel.river = river;
        channel.startFractionOfRiver = Mathf.Clamp01(startFraction);
        channel.endFractionOfRiver = Mathf.Clamp01(endFraction);
        channel.channelDepthMetres = channelDepthMetres;
        channel.bankMarginMetres = bankMarginMetres;
        TerrainGeneratedMarker marker = channelObject.AddComponent<TerrainGeneratedMarker>();
        marker.sourceFeatureId = RockBankSourceFeatureId;
        if (!Retrace(channel))
        {
            Object.DestroyImmediate(channelObject);
            return null;
        }
        return channel;
    }

    public static bool Retrace(TerrainRiverBankChannel channel)
    {
        List<Vector2> outlineWorld = TerrainRiverBankOutline.Build(channel.river, channel.bankMarginMetres, channel.startFractionOfRiver, channel.endFractionOfRiver);
        if (outlineWorld == null || outlineWorld.Count < 3) return false;

        Vector2 centroid = Vector2.zero;
        for (int pointIndex = 0; pointIndex < outlineWorld.Count; pointIndex++) centroid += outlineWorld[pointIndex];
        centroid /= outlineWorld.Count;

        TerrainPlateau plateau = channel.GetComponent<TerrainPlateau>();
        plateau.transform.SetPositionAndRotation(new Vector3(centroid.x, 0f, centroid.y), Quaternion.identity);
        plateau.controlPointsLocal = new List<Vector2>(outlineWorld.Count);
        for (int pointIndex = 0; pointIndex < outlineWorld.Count; pointIndex++) plateau.controlPointsLocal.Add(outlineWorld[pointIndex] - centroid);
        plateau.heightMetres = -channel.channelDepthMetres;
        EditorUtility.SetDirty(plateau);
        return true;
    }

    // For a channel the brush reshaped (and so locked): give it back to its river.
    public static void UnlockAndRetrace(TerrainRiverBankChannel channel)
    {
        if (channel == null || channel.river == null) return;
        TerrainPlateau plateau = channel.GetComponent<TerrainPlateau>();
        TerrainGeneratedMarker marker = channel.GetComponent<TerrainGeneratedMarker>();
        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Re-trace channel from river");
        Undo.RecordObject(plateau.transform, "Re-trace channel from river");
        Undo.RecordObject(plateau, "Re-trace channel from river");
        if (marker != null) Undo.RecordObject(marker, "Re-trace channel from river");
        using (TerrainGeneratedLockWatcher.SuppressLocking())
        {
            if (marker != null) marker.locked = false;
            if (Retrace(channel)) plateau.RaiseChangedForOldAndNewTiles();
        }
        if (marker != null) EditorUtility.SetDirty(marker);
        Undo.CollapseUndoOperations(Undo.GetCurrentGroup());
    }

    static void RetraceChannelsOfRiver(TerrainRiver river)
    {
        if (river == null) return;
        // A handle drag raises this every mouse move; the tool raises once more on mouse up, and that one re-traces.
        if (TerrainRoadTool.IsDraggingRoad) return;
        using (TerrainGeneratedLockWatcher.SuppressLocking())
        {
            foreach (TerrainRiverBankChannel channel in river.GetComponentsInChildren<TerrainRiverBankChannel>())
            {
                TerrainGeneratedMarker marker = channel.GetComponent<TerrainGeneratedMarker>();
                if (marker != null && marker.locked) continue;
                if (channel.river != river) continue;
                if (Retrace(channel)) channel.GetComponent<TerrainPlateau>().RaiseChangedForOldAndNewTiles();
            }
        }
    }
}
#endif
