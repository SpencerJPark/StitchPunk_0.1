using UnityEngine;
using UnityEngine.Rendering;

// BW-D4: one sheet of sea that follows the camera, so it costs the same at any world size and never shows an edge.
// Placeholder look: a flat colour. The Painted/Water far-field variant is an owner item.
[AddComponentMenu("Stitch Punk/Terrain/Terrain Sea Surface")]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class TerrainSeaSurface : MonoBehaviour
{
    [Tooltip("Empty = flat placeholder colour. The Painted/Water far-field variant is an owner item.")]
    [SerializeField] private Material seaMaterial;
    [SerializeField] private Color placeholderSeaColour = new Color(0.20f, 0.42f, 0.50f);
    [Tooltip("The sheet moves in steps of this size so its UVs and any wave pattern do not swim.")]
    [SerializeField, Min(1f)] private float gridSnapMetres = 100f;
    [SerializeField, Min(0f)] private float reachBeyondFarClipMetres = 600f;

    private const float RebuildThresholdMetres = 1f;
    private const float UvMetresPerTile = 100f;

    private MeshFilter meshFilter;
    private MeshRenderer meshRenderer;
    private Mesh sheetMesh;
    private Material placeholderMaterial;
    private float builtHalfSizeMetres = -1f;

    public float SeaLevelMetres { get; private set; }
    public bool HasWorldBounds { get; private set; }

    internal static Material CreatePlaceholderUnlitMaterial(string name, Color colour)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null)
            shader = Shader.Find("Unlit/Color");
        Material material = new Material(shader) { name = name };
        material.SetColor("_BaseColor", colour);
        material.color = colour;
        return material;
    }

    private void Awake()
    {
        meshFilter = GetComponent<MeshFilter>();
        meshRenderer = GetComponent<MeshRenderer>();
        meshRenderer.enabled = false;
        meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
        meshRenderer.lightProbeUsage = LightProbeUsage.Off;
        meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
    }

    private void LateUpdate()
    {
        if (!HasWorldBounds)
        {
            if (!TerrainWorldBoundsLookup.TryGetWorldBounds(out TerrainWorldBounds worldBounds))
            {
                meshRenderer.enabled = false;
                return;
            }
            SeaLevelMetres = worldBounds.seaLevelMetres;
            HasWorldBounds = true;
            meshRenderer.enabled = true;
            if (seaMaterial != null)
                meshRenderer.sharedMaterial = seaMaterial;
            else
            {
                if (placeholderMaterial == null)
                    placeholderMaterial = CreatePlaceholderUnlitMaterial("TerrainSeaPlaceholder", placeholderSeaColour);
                meshRenderer.sharedMaterial = placeholderMaterial;
            }
        }

        Camera mainCamera = Camera.main;
        if (mainCamera == null)
            return;

        float halfSizeMetres = mainCamera.farClipPlane + reachBeyondFarClipMetres;
        if (Mathf.Abs(halfSizeMetres - builtHalfSizeMetres) > RebuildThresholdMetres)
            BuildSheet(halfSizeMetres);

        Vector3 cameraPosition = mainCamera.transform.position;
        transform.SetPositionAndRotation(
            new Vector3(
                Mathf.Round(cameraPosition.x / gridSnapMetres) * gridSnapMetres,
                SeaLevelMetres,
                Mathf.Round(cameraPosition.z / gridSnapMetres) * gridSnapMetres),
            Quaternion.identity);
        transform.localScale = Vector3.one;
    }

    private void BuildSheet(float halfSizeMetres)
    {
        if (sheetMesh == null)
        {
            sheetMesh = new Mesh { name = "TerrainSeaSheet" };
            meshFilter.sharedMesh = sheetMesh;
        }
        sheetMesh.Clear();
        Vector3[] vertices =
        {
            new Vector3(-halfSizeMetres, 0f, -halfSizeMetres),
            new Vector3(-halfSizeMetres, 0f, halfSizeMetres),
            new Vector3(halfSizeMetres, 0f, halfSizeMetres),
            new Vector3(halfSizeMetres, 0f, -halfSizeMetres),
        };
        Vector2[] uvs = new Vector2[vertices.Length];
        Vector3[] normals = new Vector3[vertices.Length];
        for (int vertexIndex = 0; vertexIndex < vertices.Length; vertexIndex++)
        {
            uvs[vertexIndex] = new Vector2(vertices[vertexIndex].x, vertices[vertexIndex].z) / UvMetresPerTile;
            normals[vertexIndex] = Vector3.up;
        }
        sheetMesh.vertices = vertices;
        sheetMesh.uv = uvs;
        sheetMesh.normals = normals;
        sheetMesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        sheetMesh.bounds = new Bounds(Vector3.zero, new Vector3(halfSizeMetres * 2f, 1f, halfSizeMetres * 2f));
        builtHalfSizeMetres = halfSizeMetres;
    }

    private void OnDestroy()
    {
        DestroyRuntimeObject(sheetMesh);
        DestroyRuntimeObject(placeholderMaterial);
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
