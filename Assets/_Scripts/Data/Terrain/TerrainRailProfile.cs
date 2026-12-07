using UnityEngine;

[CreateAssetMenu(menuName = "Stitch Punk/Terrain/Rail Profile", fileName = "TerrainRailProfile")]
public class TerrainRailProfile : ScriptableObject
{
    [Tooltip("Full width of the flattened rail bed in metres")]
    public float bedWidthMetres = 5f;

    [Tooltip("Extra metres of bed paint on each side of the bed")]
    public float shoulderMetres = 2f;

    [Tooltip("Metres beyond the bed over which the terrain blends back to natural height")]
    public float carveShoulderMetres = 10f;

    [Tooltip("Along-line window in metres used to smooth the bed height")]
    public float heightSmoothingMetres = 80f;

    [Tooltip("Carve strength across the shoulder: 1 at the bed edge, 0 at the outer shoulder")]
    public AnimationCurve carveBlendCurve = AnimationCurve.EaseInOut(0f, 1f, 1f, 0f);

    [Tooltip("Steepest allowed bed grade in percent")]
    public float maxGradePercent = 2.5f;

    [Tooltip("Tightest allowed curve radius in metres")]
    public float minCurveRadiusMetres = 80f;

    public TerrainSplatLayer bedLayer = TerrainSplatLayer.Stone;

    public TerrainRoadRibbonStyle ribbonStyle;

    [Tooltip("Flat steel material for the two rail strips. Null falls back to the ribbon style material.")]
    public Material railStripMaterial;

    [Tooltip("Flat timber material for the sleepers. Null falls back to the ribbon style material.")]
    public Material sleeperMaterial;

    public float sleeperSpacingMetres = 0.8f;

    [Tooltip("Distance between the two rail strip centres in metres")]
    public float gaugeMetres = 1.6f;

    public float railStripWidthMetres = 0.12f;

    public float sleeperLengthMetres = 2.4f;

    public float sleeperWidthMetres = 0.25f;

    [Tooltip("When on, the bed still paints its layer into the road mask the way a road does. When off the bed is rail coverage only.")]
    public bool paintsBallastGround = true;

    [Tooltip("Where the bed sits higher than the ground by more than this, a viaduct replaces the embankment")]
    public float viaductWhenDropExceedsMetres = 4f;

    public float viaductPierSpacingMetres = 12f;

    public GameObject viaductPierPrefab;

    public float HalfBedWidthMetres => bedWidthMetres * 0.5f;
}
