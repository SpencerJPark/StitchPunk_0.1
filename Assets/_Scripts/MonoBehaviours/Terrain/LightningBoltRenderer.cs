using UnityEngine;

public class LightningBoltRenderer : MonoBehaviour
{
    const int MainPointCount = 16;
    const int MaxForkCount = 3;
    const int MaxForkPointCount = 8;
    const int MaxPolylineCount = 1 + MaxForkCount;
    const int MaxPointCount = MainPointCount + MaxForkCount * MaxForkPointCount;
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

        BuildMainChannel(groundPoint, cloudHeightMetres);
        int forkCount = Random.Range(2, MaxForkCount + 1);
        int polylineCount = 1;
        for (int forkIndex = 0; forkIndex < forkCount; forkIndex++)
        {
            BuildFork(polylineCount, groundPoint, cloudHeightMetres);
            polylineCount++;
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

    void BuildMainChannel(Vector3 groundPoint, float cloudHeightMetres)
    {
        Vector2 lean = Random.insideUnitCircle * (0.25f * cloudHeightMetres);
        Vector3 top = groundPoint + Vector3.up * cloudHeightMetres + new Vector3(lean.x, 0f, lean.y);
        Vector3 downward = groundPoint - top;
        Vector3 sideAxis = Vector3.Cross(Vector3.up, downward);
        sideAxis.y = 0f;
        sideAxis = sideAxis.sqrMagnitude > 0.0001f ? sideAxis.normalized : Vector3.right;

        polylineFirstPoint[0] = 0;
        polylinePointCount[0] = MainPointCount;
        polylineStartWidthFactor[0] = 1f;
        polylineEndWidthFactor[0] = 0.7f;

        float jitterMagnitude = 0.06f * cloudHeightMetres;
        float zigSign = Random.value < 0.5f ? -1f : 1f;
        polylinePoints[0] = top;
        for (int pointIndex = 1; pointIndex < MainPointCount - 1; pointIndex++)
        {
            Vector3 straightPoint = Vector3.Lerp(top, groundPoint, pointIndex / (float)(MainPointCount - 1));
            zigSign = Random.value < 0.75f ? -zigSign : zigSign;
            Vector2 randomHorizontal = Random.insideUnitCircle * 0.4f;
            Vector3 sideways = sideAxis * (zigSign * Random.Range(0.5f, 1f)) + new Vector3(randomHorizontal.x, 0f, randomHorizontal.y);
            polylinePoints[pointIndex] = straightPoint + sideways * jitterMagnitude;
        }
        polylinePoints[MainPointCount - 1] = groundPoint;
    }

    void BuildFork(int polylineIndex, Vector3 groundPoint, float cloudHeightMetres)
    {
        int startIndex = Random.Range(2, 11);
        Vector3 startPoint = polylinePoints[startIndex];
        Vector3 mainTangent = (polylinePoints[startIndex + 1] - polylinePoints[startIndex - 1]).normalized;
        float outwardAngle = Random.Range(0f, Mathf.PI * 2f);
        Vector3 outward = new Vector3(Mathf.Cos(outwardAngle), 0f, Mathf.Sin(outwardAngle)) * Random.Range(0.8f, 1.4f);
        Vector3 direction = (mainTangent + outward).normalized;

        int forkPointCount = Random.Range(5, MaxForkPointCount + 1);
        float forkLength = Random.Range(0.25f, 0.45f) * cloudHeightMetres;
        float stepLength = forkLength / (forkPointCount - 1);
        Vector3 sideAxis = Vector3.Cross(Vector3.up, direction);
        sideAxis.y = 0f;
        sideAxis = sideAxis.sqrMagnitude > 0.0001f ? sideAxis.normalized : Vector3.right;
        float jitterMagnitude = 0.035f * cloudHeightMetres;

        int firstPoint = polylineFirstPoint[polylineIndex - 1] + polylinePointCount[polylineIndex - 1];
        polylineFirstPoint[polylineIndex] = firstPoint;
        polylinePointCount[polylineIndex] = forkPointCount;
        polylineStartWidthFactor[polylineIndex] = 0.6f;
        polylineEndWidthFactor[polylineIndex] = 0.15f;

        float zigSign = Random.value < 0.5f ? -1f : 1f;
        polylinePoints[firstPoint] = startPoint;
        for (int pointIndex = 1; pointIndex < forkPointCount; pointIndex++)
        {
            zigSign = Random.value < 0.75f ? -zigSign : zigSign;
            Vector3 point = startPoint + direction * (stepLength * pointIndex)
                + sideAxis * (zigSign * Random.Range(0.5f, 1f) * jitterMagnitude);
            point.y = Mathf.Max(point.y, groundPoint.y);
            polylinePoints[firstPoint + pointIndex] = point;
        }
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
