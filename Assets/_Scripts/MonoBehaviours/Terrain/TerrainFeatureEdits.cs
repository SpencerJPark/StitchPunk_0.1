using System;
using System.Collections.Generic;
using UnityEngine;

// Hand edits to a generated feature, in feature-local space so moving the feature transform moves them rigidly.
[DisallowMultipleComponent]
public class TerrainFeatureEdits : MonoBehaviour
{
    [Serializable]
    public struct MovedPoint
    {
        public uint placementId;
        public Vector2 localXZ;
    }

    [Serializable]
    public struct AddedPoint
    {
        public Vector2 localXZ;
        public int placeableIndex;
    }

    public List<MovedPoint> moved = new List<MovedPoint>();

    public List<uint> deleted = new List<uint>();

    public List<AddedPoint> added = new List<AddedPoint>();

    public void SetMoved(uint placementId, Vector2 localXZ)
    {
        MovedPoint entry = new MovedPoint { placementId = placementId, localXZ = localXZ };
        for (int index = 0; index < moved.Count; index++)
        {
            if (moved[index].placementId == placementId)
            {
                moved[index] = entry;
                return;
            }
        }
        moved.Add(entry);
    }

    public void MarkDeleted(uint placementId)
    {
        moved.RemoveAll(entry => entry.placementId == placementId);
        if (!deleted.Contains(placementId))
        {
            deleted.Add(placementId);
        }
    }

    public void AddPoint(Vector2 localXZ, int placeableIndex)
    {
        added.Add(new AddedPoint { localXZ = localXZ, placeableIndex = placeableIndex });
    }

    public void ClearAll()
    {
        moved.Clear();
        deleted.Clear();
        added.Clear();
    }
}
