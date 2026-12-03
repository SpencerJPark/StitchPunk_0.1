using UnityEngine;

// Its own file on purpose: an asset of a ScriptableObject class that shares another class's file saves with no script and loads as null.
[CreateAssetMenu(menuName = "Stitch Punk/Weather/Weather Library")]
public class WeatherLibrarySO : ScriptableObject
{
    public WeatherPresetSO[] presets;
}
