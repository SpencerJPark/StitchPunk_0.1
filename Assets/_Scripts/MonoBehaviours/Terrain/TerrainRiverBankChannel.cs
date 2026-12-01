using UnityEngine;

// Sits on a TerrainPlateau that is a river's rock-banked channel. The editor re-traces the plateau's outline from the river
// whenever the river changes, unless its TerrainGeneratedMarker is locked.
[RequireComponent(typeof(TerrainPlateau))]
public class TerrainRiverBankChannel : MonoBehaviour
{
    public TerrainRiver river;

    [Range(0f, 1f), Tooltip("Where along the river this channel starts and ends. Roads stop at both banks, so a crossing does not break it.")]
    public float startFractionOfRiver = 0f;

    [Range(0f, 1f)]
    public float endFractionOfRiver = 1f;

    [Min(0.1f)]
    public float channelDepthMetres = 1f;

    [Tooltip("Negative: the channel is narrower than the water ribbon, so the water runs under both banks. A wider channel leaves the water standing proud of a dry floor.")]
    public float bankMarginMetres = -0.8f;
}
