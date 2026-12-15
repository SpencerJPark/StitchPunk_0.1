using UnityEngine;

// Ground ring showing which minions hear an on-foot quick command; drawn only while the radial is open on foot.
[RequireComponent(typeof(LineRenderer))]
public class OnFootCommandRing : MonoBehaviour
{
    [SerializeField] private Material ringMaterial;
    // Only the alpha is used: the ring takes the active squad's colour (OS-D28).
    [SerializeField] private Color ringColor = new Color(0.45f, 0.9f, 1f, 0.6f);

    private const int SegmentCount = 64;

    private LineRenderer lineRenderer;
    // The ring material is URP Unlit, which ignores line vertex colours, so the squad colour goes in as _BaseColor.
    private static readonly int BaseColourPropertyId = Shader.PropertyToID("_BaseColor");
    private MaterialPropertyBlock ringColourPropertyBlock;
    private Color lastAppliedRingColour = Color.clear;

    private void Awake()
    {
        lineRenderer = GetComponent<LineRenderer>();
        if (lineRenderer == null) lineRenderer = gameObject.AddComponent<LineRenderer>();
        lineRenderer.loop = true;
        lineRenderer.useWorldSpace = true;
        lineRenderer.positionCount = SegmentCount;
        lineRenderer.widthMultiplier = ConstGameData.Hud.COMMAND_RING_WIDTH_METRES;
        lineRenderer.startColor = ringColor;
        lineRenderer.endColor = ringColor;
        if (ringMaterial != null) lineRenderer.sharedMaterial = ringMaterial;
        lineRenderer.enabled = false;
    }

    private void LateUpdate()
    {
        bool shouldShow = QuickCommandRadialUI.IsOpenOnFoot && SquadCommandManager.Instance != null;
        if (lineRenderer.enabled != shouldShow) lineRenderer.enabled = shouldShow;
        if (!shouldShow) return;

        Color activeSquadColour = QuickCommandRadialUI.ActiveSquadColour();
        activeSquadColour.a = ringColor.a;
        if (activeSquadColour != lastAppliedRingColour)
        {
            if (ringColourPropertyBlock == null) ringColourPropertyBlock = new MaterialPropertyBlock();
            lineRenderer.GetPropertyBlock(ringColourPropertyBlock);
            ringColourPropertyBlock.SetColor(BaseColourPropertyId, activeSquadColour);
            lineRenderer.SetPropertyBlock(ringColourPropertyBlock);
            lineRenderer.startColor = activeSquadColour;
            lineRenderer.endColor = activeSquadColour;
            lastAppliedRingColour = activeSquadColour;
        }

        Vector3 centre = SquadCommandManager.Instance.CommanderPosition;
        float radius = SquadCommandManager.Instance.OnFootCommandRadius;
        for (int segmentIndex = 0; segmentIndex < SegmentCount; segmentIndex++)
        {
            float angle = segmentIndex * Mathf.PI * 2f / SegmentCount;
            lineRenderer.SetPosition(segmentIndex, new Vector3(
                centre.x + Mathf.Cos(angle) * radius, centre.y + ConstGameData.Hud.COMMAND_RING_GROUND_LIFT_METRES, centre.z + Mathf.Sin(angle) * radius));
        }
    }
}
