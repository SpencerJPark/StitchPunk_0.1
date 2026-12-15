using UnityEngine;

public class LightningBoltRenderer : MonoBehaviour
{
    const int MaxPolylineCount = LightningStrikeMath.MaxPolylineCount;
    const int MaxPointCount = LightningStrikeMath.MaxPointCount;
    const float MainChannelCloudWidthFactor = 0.7f;
    const float MainChannelGroundWidthFactor = 1f;
    const float ForkRootWidthFactor = 0.6f;
    const float ForkTipWidthFactor = 0.25f;
    const int MaxVertexCount = MaxPointCount * 2 * 2;
    const int MaxIndexCount = (MaxPointCount - MaxPolylineCount) * 6 * 2;

    public Color coreColour = new Color(0.97f, 0.98f, 1f, 1f);
    public Color outlineColour = new Color(0.07f, 0.06f, 0.08f, 1f);
    [Tooltip("Outline strip width as a multiple of the core width.")]
    public float outlineWidthMultiplier = 2.4f;

    Mesh mesh;
    Material material;
    MeshRenderer meshRenderer;
    float holdSecondsLeft;

    Vector3[] positions;
    Color32[] colours;
    int[] indices;
    Vector3[] polylinePoints;
    int[] polylineFirstPoint;
    int[] polylinePointCount;
    float[] polylineStartWidthFactor;
    float[] polylineEndWidthFactor;
    int vertexCount;
    int indexCount;

    public bool IsShowing => meshRenderer != null && meshRenderer.enabled;

    void Awake()
    {
        Shader boltShader = Shader.Find("StitchPunk/LightningBolt");
        if (boltShader == null)
        {
            Debug.LogWarning("LightningBoltRenderer: shader StitchPunk/LightningBolt not found; bolt disabled.");
            enabled = false;
            return;
        }

        positions = new Vector3[MaxVertexCount];
        colours = new Color32[MaxVertexCount];
        indices = new int[MaxIndexCount];
        polylinePoints = new Vector3[MaxPointCount];
        polylineFirstPoint = new int[MaxPolylineCount];
        polylinePointCount = new int[MaxPolylineCount];
        polylineStartWidthFactor = new float[MaxPolylineCount];
        polylineEndWidthFactor = new float[MaxPolylineCount];

        mesh = new Mesh();
        mesh.MarkDynamic();
        mesh.name = "LightningBolt";
        mesh.hideFlags = HideFlags.DontSave;

        material = new Material(boltShader);
        material.hideFlags = HideFlags.DontSave;

        MeshFilter meshFilter = gameObject.AddComponent<MeshFilter>();
        meshFilter.sharedMesh = mesh;
        meshRenderer = gameObject.AddComponent<MeshRenderer>();
        meshRenderer.sharedMaterial = material;
        meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
        meshRenderer.enabled = false;
    }

    void OnDestroy()
    {
        if (mesh != null)
        {
            Destroy(mesh);
        }
        if (material != null)
        {
            Destroy(material);
        }
    }

    void Update()
    {
        if (!IsShowing)
        {
            return;
        }

        holdSecondsLeft -= Time.unscaledDeltaTime;
        if (holdSecondsLeft <= 0f)
        {
            meshRenderer.enabled = false;
        }
    }

    public void Strike(Vector3 groundPoint, float cloudHeightMetres, float coreWidthMetres, float holdSeconds)
    {
        if (meshRenderer == null)
        {
            return;
        }

        // The parent may have been moved; vertices are world-space so the transform must be identity.
        transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        transform.localScale = Vector3.one;

        Unity.Mathematics.Random boltRandom = new Unity.Mathematics.Random((uint)Random.Range(1, int.MaxValue));
        Camera boltCamera = Camera.main;
        Vector3 screenSidewaysAxis = boltCamera != null ? boltCamera.transform.right : Vector3.right;
        int polylineCount = LightningStrikeMath.BuildBoltPolylines(groundPoint, cloudHeightMetres, screenSidewaysAxis, ref boltRandom,
            polylinePoints, polylineFirstPoint, polylinePointCount);
        polylineStartWidthFactor[0] = MainChannelCloudWidthFactor;
        polylineEndWidthFactor[0] = MainChannelGroundWidthFactor;
        for (int polylineIndex = 1; polylineIndex < polylineCount; polylineIndex++)
        {
            polylineStartWidthFactor[polylineIndex] = ForkRootWidthFactor;
            polylineEndWidthFactor[polylineIndex] = ForkTipWidthFactor;
        }

        Camera mainCamera = Camera.main;
        bool hasCamera = mainCamera != null;
        Vector3 cameraPosition = hasCamera ? mainCamera.transform.position : Vector3.zero;

        vertexCount = 0;
        indexCount = 0;
        // Vertex colours reach the shader unconverted, so a Linear project needs the linear value (Shaders.md, tone colours).
        bool projectIsLinear = QualitySettings.activeColorSpace == ColorSpace.Linear;
        Color32 outlineColour32 = projectIsLinear ? outlineColour.linear : outlineColour;
        Color32 coreColour32 = projectIsLinear ? coreColour.linear : coreColour;
        // All outlines go into the index buffer before any core so cores draw on top with ZWrite off.
        for (int polylineIndex = 0; polylineIndex < polylineCount; polylineIndex++)
        {
            EmitStrip(polylineIndex, coreWidthMetres * outlineWidthMultiplier, outlineColour32, hasCamera, cameraPosition);
        }
        for (int polylineIndex = 0; polylineIndex < polylineCount; polylineIndex++)
        {
            EmitStrip(polylineIndex, coreWidthMetres, coreColour32, hasCamera, cameraPosition);
        }

        mesh.Clear();
        mesh.SetVertices(positions, 0, vertexCount);
        mesh.SetColors(colours, 0, vertexCount);
        mesh.SetIndices(indices, 0, indexCount, MeshTopology.Triangles, 0);
        mesh.RecalculateBounds();

        holdSecondsLeft = holdSeconds;
        meshRenderer.enabled = true;
    }

    void EmitStrip(int polylineIndex, float baseWidthMetres, Color32 colour, bool hasCamera, Vector3 cameraPosition)
    {
        int firstPoint = polylineFirstPoint[polylineIndex];
        int pointCount = polylinePointCount[polylineIndex];
        int firstVertex = vertexCount;

        for (int pointIndex = 0; pointIndex < pointCount; pointIndex++)
        {
            Vector3 point = polylinePoints[firstPoint + pointIndex];
            Vector3 previous = polylinePoints[firstPoint + Mathf.Max(pointIndex - 1, 0)];
            Vector3 next = polylinePoints[firstPoint + Mathf.Min(pointIndex + 1, pointCount - 1)];
            Vector3 tangent = (next - previous).normalized;
            Vector3 toCamera = hasCamera ? (cameraPosition - point).normalized : Vector3.back;
            Vector3 side = Vector3.Cross(tangent, toCamera);
            side = side.sqrMagnitude > 0.000001f ? side.normalized : Vector3.right;

            float along = pointIndex / (float)(pointCount - 1);
            float widthFactor = Mathf.Lerp(polylineStartWidthFactor[polylineIndex], polylineEndWidthFactor[polylineIndex], along);
            Vector3 offset = side * (baseWidthMetres * widthFactor * 0.5f);

            positions[vertexCount] = point - offset;
            colours[vertexCount] = colour;
            vertexCount++;
            positions[vertexCount] = point + offset;
            colours[vertexCount] = colour;
            vertexCount++;
        }

        for (int segmentIndex = 0; segmentIndex < pointCount - 1; segmentIndex++)
        {
            int lowerLeft = firstVertex + segmentIndex * 2;
            indices[indexCount++] = lowerLeft;
            indices[indexCount++] = lowerLeft + 1;
            indices[indexCount++] = lowerLeft + 2;
            indices[indexCount++] = lowerLeft + 1;
            indices[indexCount++] = lowerLeft + 3;
            indices[indexCount++] = lowerLeft + 2;
        }
    }
}
