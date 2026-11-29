// MC-D4 / MC-D4b: few control points in, many rocky facets out; roundness softens dirt banks; shore stays rocky (A14).
[System.Serializable]
public struct TerrainOutlineDetailSettings
{
    public float runLengthMinMetres;
    public float runLengthMaxMetres;
    public float jitterMetres;
    public float notchChancePerRun;
    public float jutChancePerRun;
    public float notchDepthMinMetres;
    public float notchDepthMaxMetres;
    public float notchWidthMinMetres;
    public float notchWidthMaxMetres;
    public float breakawaySlabChancePerEdge;
    public float roundness01;
    public float notchSideSkewMaxDegrees;

    public static TerrainOutlineDetailSettings Rock
    {
        get
        {
            return new TerrainOutlineDetailSettings
            {
                runLengthMinMetres = 1f,
                runLengthMaxMetres = 8f,
                jitterMetres = 0.5f,
                notchChancePerRun = 0.22f,
                jutChancePerRun = 0.12f,
                notchDepthMinMetres = 0.4f,
                notchDepthMaxMetres = 1.4f,
                notchWidthMinMetres = 1.5f,
                notchWidthMaxMetres = 5f,
                breakawaySlabChancePerEdge = 0.12f,
                roundness01 = 0f,
                notchSideSkewMaxDegrees = 22f,
            };
        }
    }

    // MC-D14: every plateau, game and recreation, takes this one outline generator; styles differ only by skin.
    // Small-scale bites and chips come from TerrainOutlineDetail's crumble pass, so rolled notches stay sparse.
    public static TerrainOutlineDetailSettings Shared
    {
        get
        {
            TerrainOutlineDetailSettings settings = Rock;
            settings.runLengthMinMetres = 2f;
            settings.jitterMetres = 0.4f;
            settings.notchChancePerRun = 0.12f;
            settings.jutChancePerRun = 0.06f;
            settings.breakawaySlabChancePerEdge = 0.06f;
            settings.notchSideSkewMaxDegrees = 40f;
            return settings;
        }
    }

    public static TerrainOutlineDetailSettings DirtBank
    {
        get
        {
            TerrainOutlineDetailSettings settings = Rock;
            settings.runLengthMinMetres = 2f;
            settings.runLengthMaxMetres = 10f;
            settings.jitterMetres = 0.8f;
            settings.notchChancePerRun = 0.1f;
            settings.jutChancePerRun = 0.1f;
            settings.breakawaySlabChancePerEdge = 0f;
            settings.roundness01 = 0.7f;
            settings.notchSideSkewMaxDegrees = 30f;
            return settings;
        }
    }

    public static TerrainOutlineDetailSettings Shore
    {
        get
        {
            TerrainOutlineDetailSettings settings = Rock;
            settings.runLengthMinMetres = 1f;
            settings.runLengthMaxMetres = 6f;
            settings.jitterMetres = 0.6f;
            settings.notchChancePerRun = 0.3f;
            settings.jutChancePerRun = 0.25f;
            settings.notchDepthMinMetres = 0.4f;
            settings.notchDepthMaxMetres = 1.8f;
            settings.notchWidthMinMetres = 0.8f;
            settings.notchWidthMaxMetres = 3.5f;
            settings.breakawaySlabChancePerEdge = 0.1f;
            settings.roundness01 = 0.2f;
            settings.notchSideSkewMaxDegrees = 55f;
            return settings;
        }
    }
}

// Texture only: the wall shader paints this skin over the one shared rock formation (MC-D14).
public enum TerrainWallSkin
{
    Rock = 0,
    EarthBank = 1,
}

[UnityEngine.CreateAssetMenu(menuName = "Stitch Punk/Terrain/Cliff Style")]
public class TerrainCliffStyle : UnityEngine.ScriptableObject
{
    public float tallHeightMinMetres = 5f;
    public float tallHeightMaxMetres = 9f;
    public float lowLedgeHeightMinMetres = 0.5f;
    public float lowLedgeHeightMaxMetres = 0.7f;
    public TerrainWallSkin wallSkin = TerrainWallSkin.Rock;
}
