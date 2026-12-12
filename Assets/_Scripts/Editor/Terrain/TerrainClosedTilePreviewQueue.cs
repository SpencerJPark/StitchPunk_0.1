#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;
using SceneGuid = Unity.Entities.Hash128;

// Which closed tiles the edit-mode preview asks for, and in what order: nearest tile centre first, a capped number in
// flight, and a tile that times out goes to the back of the queue but is never dropped. Pure C#, no Editor calls, so
// the ordering rules are testable without a World.
public sealed class TerrainClosedTilePreviewQueue
{
    const string TILE_NAME_PREFIX = "Tile_";

    sealed class WantedTile
    {
        public SceneGuid sceneGuid;
        public Vector2Int coordinate;
        public bool loaded;
        public bool inFlight;
        public double requestTime;
        public bool everRequested;
        public double firstRequestTime;
        // Tiles that have timed out more often sort behind every tile that has timed out less.
        public int timeoutCount;
    }

    readonly Dictionary<SceneGuid, WantedTile> wantedTilesBySceneGuid = new Dictionary<SceneGuid, WantedTile>();
    readonly HashSet<SceneGuid> sceneGuidsSeenInLastSetWanted = new HashSet<SceneGuid>();
    readonly List<SceneGuid> sceneGuidsToForget = new List<SceneGuid>();
    readonly List<WantedTile> requestCandidates = new List<WantedTile>();
    readonly List<SceneGuid> tilesToRequest = new List<SceneGuid>();
    readonly List<SceneGuid> timedOutTiles = new List<SceneGuid>();
    readonly double timeoutSeconds;

    public int MaxInFlight { get; set; }

    public TerrainClosedTilePreviewQueue(int maxInFlight, double timeoutSeconds)
    {
        MaxInFlight = Mathf.Max(1, maxInFlight);
        this.timeoutSeconds = timeoutSeconds;
    }

    public int WantedCount => wantedTilesBySceneGuid.Count;

    public int InFlightCount
    {
        get
        {
            int inFlightCount = 0;
            foreach (WantedTile wantedTile in wantedTilesBySceneGuid.Values)
                if (wantedTile.inFlight) inFlightCount++;
            return inFlightCount;
        }
    }

    public bool AnyWantedNotLoaded
    {
        get
        {
            foreach (WantedTile wantedTile in wantedTilesBySceneGuid.Values)
                if (!wantedTile.loaded) return true;
            return false;
        }
    }

    public bool AnyWantedNotLoadedWithFewerTimeoutsThan(int timeoutLimit)
    {
        foreach (WantedTile wantedTile in wantedTilesBySceneGuid.Values)
            if (!wantedTile.loaded && wantedTile.timeoutCount < timeoutLimit) return true;
        return false;
    }

    // Tiles no longer listed (opened for edit, or removed) are forgotten; tiles still listed keep their state.
    public void SetWanted(IEnumerable<(SceneGuid sceneGuid, Vector2Int coordinate)> wantedTiles)
    {
        sceneGuidsSeenInLastSetWanted.Clear();
        foreach ((SceneGuid sceneGuid, Vector2Int coordinate) wantedTile in wantedTiles)
        {
            sceneGuidsSeenInLastSetWanted.Add(wantedTile.sceneGuid);
            if (wantedTilesBySceneGuid.TryGetValue(wantedTile.sceneGuid, out WantedTile existingTile))
            {
                existingTile.coordinate = wantedTile.coordinate;
                continue;
            }
            wantedTilesBySceneGuid.Add(wantedTile.sceneGuid, new WantedTile { sceneGuid = wantedTile.sceneGuid, coordinate = wantedTile.coordinate });
        }

        sceneGuidsToForget.Clear();
        foreach (SceneGuid knownSceneGuid in wantedTilesBySceneGuid.Keys)
            if (!sceneGuidsSeenInLastSetWanted.Contains(knownSceneGuid)) sceneGuidsToForget.Add(knownSceneGuid);
        foreach (SceneGuid forgottenSceneGuid in sceneGuidsToForget) wantedTilesBySceneGuid.Remove(forgottenSceneGuid);
    }

    public void Clear()
    {
        wantedTilesBySceneGuid.Clear();
    }

    public IReadOnlyList<SceneGuid> TakeTilesToRequest(Vector2 cameraXZ, double now)
    {
        tilesToRequest.Clear();
        int freeSlots = MaxInFlight - InFlightCount;
        if (freeSlots <= 0) return tilesToRequest;

        requestCandidates.Clear();
        foreach (WantedTile wantedTile in wantedTilesBySceneGuid.Values)
            if (!wantedTile.loaded && !wantedTile.inFlight) requestCandidates.Add(wantedTile);
        requestCandidates.Sort((WantedTile first, WantedTile second) =>
        {
            if (first.timeoutCount != second.timeoutCount) return first.timeoutCount.CompareTo(second.timeoutCount);
            return SquaredDistanceToTileCentre(first.coordinate, cameraXZ).CompareTo(SquaredDistanceToTileCentre(second.coordinate, cameraXZ));
        });

        int requestCount = Mathf.Min(freeSlots, requestCandidates.Count);
        for (int candidateIndex = 0; candidateIndex < requestCount; candidateIndex++)
        {
            WantedTile requestedTile = requestCandidates[candidateIndex];
            requestedTile.inFlight = true;
            requestedTile.requestTime = now;
            if (!requestedTile.everRequested)
            {
                requestedTile.everRequested = true;
                requestedTile.firstRequestTime = now;
            }
            tilesToRequest.Add(requestedTile.sceneGuid);
        }
        return tilesToRequest;
    }

    public void MarkLoaded(SceneGuid sceneGuid)
    {
        if (!wantedTilesBySceneGuid.TryGetValue(sceneGuid, out WantedTile wantedTile)) return;
        wantedTile.loaded = true;
        wantedTile.inFlight = false;
    }

    public bool IsLoaded(SceneGuid sceneGuid)
    {
        return wantedTilesBySceneGuid.TryGetValue(sceneGuid, out WantedTile wantedTile) && wantedTile.loaded;
    }

    public bool IsInFlight(SceneGuid sceneGuid)
    {
        return wantedTilesBySceneGuid.TryGetValue(sceneGuid, out WantedTile wantedTile) && wantedTile.inFlight;
    }

    public bool TryGetFirstRequestTime(SceneGuid sceneGuid, out double firstRequestTime)
    {
        firstRequestTime = 0;
        if (!wantedTilesBySceneGuid.TryGetValue(sceneGuid, out WantedTile wantedTile) || !wantedTile.everRequested) return false;
        firstRequestTime = wantedTile.firstRequestTime;
        return true;
    }

    public int TimeoutCountOf(SceneGuid sceneGuid)
    {
        return wantedTilesBySceneGuid.TryGetValue(sceneGuid, out WantedTile wantedTile) ? wantedTile.timeoutCount : 0;
    }

    // A timed-out tile frees its slot and goes behind every tile that has not timed out as often; it stays wanted.
    public IReadOnlyList<SceneGuid> TakeTimedOut(double now)
    {
        timedOutTiles.Clear();
        foreach (WantedTile wantedTile in wantedTilesBySceneGuid.Values)
        {
            if (!wantedTile.inFlight || now - wantedTile.requestTime <= timeoutSeconds) continue;
            wantedTile.inFlight = false;
            wantedTile.timeoutCount++;
            timedOutTiles.Add(wantedTile.sceneGuid);
        }
        return timedOutTiles;
    }

    public static float SquaredDistanceToTileCentre(Vector2Int coordinate, Vector2 cameraXZ)
    {
        return (TerrainTile.CenterOfTile(coordinate) - cameraXZ).sqrMagnitude;
    }

    public static bool TryParseTileCoordinateFromName(string tileName, out Vector2Int coordinate)
    {
        coordinate = default;
        if (string.IsNullOrEmpty(tileName) || !tileName.StartsWith(TILE_NAME_PREFIX)) return false;
        string[] coordinateParts = tileName.Substring(TILE_NAME_PREFIX.Length).Split('_');
        if (coordinateParts.Length != 2) return false;
        if (!int.TryParse(coordinateParts[0], System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out int tileX)) return false;
        if (!int.TryParse(coordinateParts[1], System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out int tileZ)) return false;
        coordinate = new Vector2Int(tileX, tileZ);
        return true;
    }
}
#endif
