using UnityEngine;
using UnityEngine.Rendering;

// BW-D5: behind the ridge, silhouette rows close the view so no clear colour shows. Placeholder look: two flat-coloured jagged rows.
// Painted silhouette cards are an owner item. Keep this component's GameObject at the world origin: the rows are built in world space.
[AddComponentMenu("Stitch Punk/Terrain/Terrain Horizon Backdrop")]
public class TerrainHorizonBackdrop : MonoBehaviour
{
    [Tooltip("Empty = placeholder colours. Painted cards are an owner item.")]
    [SerializeField] private Material backdropMaterial;
    [SerializeField] private Color nearRowColour = new Color(0.40f, 0.46f, 0.54f);
    [SerializeField] private Color farRowColour = new Color(0.60f, 0.67f, 0.75f);
    [Tooltip("The rows run past the land's corners so their ends sit far out over the sea.")]
    [SerializeField, Min(0f)] private float extraSpanEachSideMetres = 1500f;
    [SerializeField, Min(10f)] private float farRowExtraDistanceMetres = 250f;
    [SerializeField, Min(0f)] private float nearRowPeakRiseMetres = 90f;
    [SerializeField, Min(0f)] private float farRowPeakRiseMetres = 170f;
    [SerializeField, Min(5f)] private float peakSpacingMetres = 60f;

    private const int RowCount = 2;
    private const float BottomBelowSeaMetres = 30f;
    private const float OddColumnRiseScale = 0.75f;

    private readonly GameObject[] rowObjects = new GameObject[RowCount];
    private readonly Mesh[] rowMeshes = new Mesh[RowCount];
    private readonly Material[] rowMaterials = new Material[RowCount];
    private TerrainWorldBounds builtBounds;
    private bool hasBuilt;

    public bool HasBackdrop { get; private set; }

    private void LateUpdate()
    {
        if (!TerrainWorldBoundsLookup.TryGetWorldBounds(out TerrainWorldBounds worldBounds))
            return;
        if (hasBuilt && AreSameBounds(builtBounds, worldBounds))
            return;
        builtBounds = worldBounds;
        hasBuilt = true;
        Rebuild(worldBounds);
    }

    private static bool AreSameBounds(TerrainWorldBounds first, TerrainWorldBounds second)
    {
        return first.landMinMetres.Equals(second.landMinMetres)
            && first.landMaxMetres.Equals(second.landMaxMetres)
            && first.seaLevelMetres == second.seaLevelMetres
            && first.seaEdges == second.seaEdges
            && first.horizonEdge == second.horizonEdge
            && first.horizonRidgeHeightMetres == second.horizonRidgeHeightMetres
            && first.horizonBackdropDistanceMetres == second.horizonBackdropDistanceMetres;
    }

    private void Rebuild(TerrainWorldBounds worldBounds)
    {
        HasBackdrop = worldBounds.horizonEdge != 0;
        for (int rowIndex = 0; rowIndex < RowCount; rowIndex++)
        {
            if (!HasBackdrop)
            {
                if (rowObjects[rowIndex] != null)
                    rowObjects[rowIndex].SetActive(false);
                continue;
            }
            EnsureRow(rowIndex);
            rowObjects[rowIndex].SetActive(true);
            bool isFarRow = rowIndex == 1;
            float distanceMetres = worldBounds.horizonBackdropDistanceMetres + (isFarRow ? farRowExtraDistanceMetres : 0f);
            float peakRiseMetres = isFarRow ? farRowPeakRiseMetres : nearRowPeakRiseMetres;
            BuildRowMesh(rowMeshes[rowIndex], worldBounds, distanceMetres, peakRiseMetres);
        }
    }

    private void EnsureRow(int rowIndex)
    {
        if (rowObjects[rowIndex] != null)
            return;
        bool isFarRow = rowIndex == 1;
        GameObject rowObject = new GameObject(isFarRow ? "HorizonBackdropFarRow" : "HorizonBackdropNearRow");
        rowObject.hideFlags = HideFlags.DontSave;
        rowObject.transform.SetParent(transform, false);
        rowObject.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

        Mesh rowMesh = new Mesh { name = rowObject.name };
        rowObject.AddComponent<MeshFilter>().sharedMesh = rowMesh;
        MeshRenderer rowRenderer = rowObject.AddComponent<MeshRenderer>();
        rowRenderer.shadowCastingMode = ShadowCastingMode.Off;
        rowRenderer.receiveShadows = false;
        rowRenderer.lightProbeUsage = LightProbeUsage.Off;
        rowRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        if (backdropMaterial != null)
            rowRenderer.sharedMaterial = backdropMaterial;
        else
        {
            Material rowMaterial = TerrainSeaSurface.CreatePlaceholderUnlitMaterial(
                isFarRow ? "HorizonBackdropFarPlaceholder" : "HorizonBackdropNearPlaceholder",
                isFarRow ? farRowColour : nearRowColour);
            rowMaterial.SetFloat("_Cull", 0f);
            rowMaterials[rowIndex] = rowMaterial;
            rowRenderer.sharedMaterial = rowMaterial;
        }
        rowObjects[rowIndex] = rowObject;
        rowMeshes[rowIndex] = rowMesh;
    }

    private void BuildRowMesh(Mesh rowMesh, TerrainWorldBounds worldBounds, float distanceMetres, float peakRiseMetres)
    {
        byte edge = worldBounds.horizonEdge;
        bool isAlongX = edge == TerrainWorldEdges.North || edge == TerrainWorldEdges.South;
        float alongMin = (isAlongX ? worldBounds.landMinMetres.x : worldBounds.landMinMetres.y) - extraSpanEachSideMetres;
        float alongMax = (isAlongX ? worldBounds.landMaxMetres.x : worldBounds.landMaxMetres.y) + extraSpanEachSideMetres;
        float lineCoordinate;
        float outwardSign;
        switch (edge)
        {
            case TerrainWorldEdges.North:
                lineCoordinate = worldBounds.landMaxMetres.y + distanceMetres;
                outwardSign = 1f;
                break;
            case TerrainWorldEdges.South:
                lineCoordinate = worldBounds.landMinMetres.y - distanceMetres;
                outwardSign = -1f;
                break;
            case TerrainWorldEdges.East:
                lineCoordinate = worldBounds.landMaxMetres.x + distanceMetres;
                outwardSign = 1f;
                break;
            default:
                lineCoordinate = worldBounds.landMinMetres.x - distanceMetres;
                outwardSign = -1f;
                break;
        }

        int columnCount = Mathf.CeilToInt((alongMax - alongMin) / peakSpacingMetres) + 1;
        Vector3[] vertices = new Vector3[columnCount * 2];
        Vector3[] normals = new Vector3[columnCount * 2];
        Vector3 inwardNormal = isAlongX ? new Vector3(0f, 0f, -outwardSign) : new Vector3(-outwardSign, 0f, 0f);
        float bottomMetres = worldBounds.seaLevelMetres - BottomBelowSeaMetres;
        float baseTopMetres = worldBounds.seaLevelMetres + worldBounds.horizonRidgeHeightMetres;
        float minY = bottomMetres;
        float maxY = baseTopMetres;

        for (int columnIndex = 0; columnIndex < columnCount; columnIndex++)
        {
            float along = alongMin + columnIndex * peakSpacingMetres;
            float profile = Mathf.Clamp(0.6f + 0.25f * Mathf.Sin(along * 0.011f) + 0.15f * Mathf.Sin(along * 0.037f + 1.7f), 0.35f, 1f);
            float rise = peakRiseMetres * profile * (columnIndex % 2 == 1 ? OddColumnRiseScale : 1f);
            float topMetres = baseTopMetres + rise;
            maxY = Mathf.Max(maxY, topMetres);
            vertices[columnIndex * 2] = isAlongX
                ? new Vector3(along, bottomMetres, lineCoordinate)
                : new Vector3(lineCoordinate, bottomMetres, along);
            vertices[columnIndex * 2 + 1] = isAlongX
                ? new Vector3(along, topMetres, lineCoordinate)
                : new Vector3(lineCoordinate, topMetres, along);
            normals[columnIndex * 2] = inwardNormal;
            normals[columnIndex * 2 + 1] = inwardNormal;
        }

        int[] triangles = new int[(columnCount - 1) * 6];
        for (int columnIndex = 0; columnIndex < columnCount - 1; columnIndex++)
        {
            int bottomLeft = columnIndex * 2;
            int topLeft = bottomLeft + 1;
            int bottomRight = bottomLeft + 2;
            int topRight = bottomLeft + 3;
            int writeIndex = columnIndex * 6;
            triangles[writeIndex] = bottomLeft;
            triangles[writeIndex + 1] = topLeft;
            triangles[writeIndex + 2] = topRight;
            triangles[writeIndex + 3] = bottomLeft;
            triangles[writeIndex + 4] = topRight;
            triangles[writeIndex + 5] = bottomRight;
        }

        rowMesh.Clear();
        rowMesh.indexFormat = vertices.Length > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
        rowMesh.vertices = vertices;
        rowMesh.normals = normals;
        rowMesh.triangles = triangles;
        Vector3 boundsMin = isAlongX
            ? new Vector3(alongMin, minY, lineCoordinate)
            : new Vector3(lineCoordinate, minY, alongMin);
        Vector3 boundsMax = isAlongX
            ? new Vector3(alongMax + peakSpacingMetres, maxY, lineCoordinate)
            : new Vector3(lineCoordinate, maxY, alongMax + peakSpacingMetres);
        Bounds meshBounds = new Bounds();
        meshBounds.SetMinMax(boundsMin, boundsMax);
        rowMesh.bounds = meshBounds;
    }

    private void OnDestroy()
    {
        for (int rowIndex = 0; rowIndex < RowCount; rowIndex++)
        {
            DestroyRuntimeObject(rowMeshes[rowIndex]);
            DestroyRuntimeObject(rowMaterials[rowIndex]);
            DestroyRuntimeObject(rowObjects[rowIndex]);
        }
    }

    private static void DestroyRuntimeObject(Object runtimeObject)
    {
        if (runtimeObject == null)
            return;
        if (Application.isPlaying)
            Destroy(runtimeObject);
        else
            DestroyImmediate(runtimeObject);
    }
}
