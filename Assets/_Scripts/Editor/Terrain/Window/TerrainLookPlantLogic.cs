#if UNITY_EDITOR
using System;
using System.Collections.Generic;

public static class TerrainLookPlantLogic
{
    private const string NotUsedText = "not used";
    private const string DefaultPlantName = "Plant";

    public static string DescribeLayersGrowingPlant(IReadOnlyList<string> layerNames, IReadOnlyList<GrassCoverSettings> coverPerLayer, GrassCoverSettings plant)
    {
        if (plant == null || layerNames == null || coverPerLayer == null)
        {
            return NotUsedText;
        }

        List<string> growingLayerNames = new List<string>();
        int layerCount = Math.Min(layerNames.Count, coverPerLayer.Count);
        for (int layerIndex = 0; layerIndex < layerCount; layerIndex++)
        {
            if (coverPerLayer[layerIndex] == plant)
            {
                growingLayerNames.Add(layerNames[layerIndex]);
            }
        }

        return growingLayerNames.Count == 0 ? NotUsedText : string.Join(", ", growingLayerNames);
    }

    public static string MakeUniquePlantName(string requestedName, IReadOnlyCollection<string> existingNames)
    {
        string baseName = string.IsNullOrWhiteSpace(requestedName) ? DefaultPlantName : requestedName.Trim();
        if (!ContainsIgnoringCase(existingNames, baseName))
        {
            return baseName;
        }

        int suffix = 2;
        string candidate = baseName + " " + suffix;
        while (ContainsIgnoringCase(existingNames, candidate))
        {
            suffix++;
            candidate = baseName + " " + suffix;
        }

        return candidate;
    }

    public static bool CanAddPlant(int currentPlantCount)
    {
        return currentPlantCount < GroundPlantSet.MaxPlantCount;
    }

    public static string AddPlantDisabledReason(int currentPlantCount)
    {
        if (CanAddPlant(currentPlantCount))
        {
            return null;
        }

        return "The plant set holds " + GroundPlantSet.MaxPlantCount + " plants at most; remove one first.";
    }

    public static List<ItemType> MoveItem<ItemType>(IReadOnlyList<ItemType> items, int fromIndex, int toIndex)
    {
        List<ItemType> result = new List<ItemType>(items);
        if (result.Count == 0)
        {
            return result;
        }

        int clampedFrom = Math.Max(0, Math.Min(fromIndex, result.Count - 1));
        int clampedTo = Math.Max(0, Math.Min(toIndex, result.Count - 1));
        ItemType moved = result[clampedFrom];
        result.RemoveAt(clampedFrom);
        result.Insert(clampedTo, moved);
        return result;
    }

    public static List<ItemType> RemoveItemAt<ItemType>(IReadOnlyList<ItemType> items, int index)
    {
        List<ItemType> result = new List<ItemType>(items);
        if (index >= 0 && index < result.Count)
        {
            result.RemoveAt(index);
        }

        return result;
    }

    public static List<ItemType> InsertItem<ItemType>(IReadOnlyList<ItemType> items, int index, ItemType item)
    {
        List<ItemType> result = new List<ItemType>(items);
        int clampedIndex = Math.Max(0, Math.Min(index, result.Count));
        result.Insert(clampedIndex, item);
        return result;
    }

    public static List<GrassCoverSettings> FindCoversMissingFromSet(IReadOnlyList<GrassCoverSettings> coverPerLayer, IReadOnlyList<GrassCoverSettings> setCovers)
    {
        List<GrassCoverSettings> missing = new List<GrassCoverSettings>();
        foreach (GrassCoverSettings cover in coverPerLayer)
        {
            if (cover == null || missing.Contains(cover))
            {
                continue;
            }

            bool inSet = false;
            for (int setIndex = 0; setIndex < setCovers.Count; setIndex++)
            {
                if (setCovers[setIndex] == cover)
                {
                    inSet = true;
                    break;
                }
            }

            if (!inSet)
            {
                missing.Add(cover);
            }
        }

        return missing;
    }

    public static string[] BuildFriendlyPlantNames(string[] assetNames, string[] assetPaths)
    {
        const string plantPrefix = "GrassCover_";
        string[] friendlyNames = new string[assetNames.Length];
        Dictionary<string, int> nameCounts = new Dictionary<string, int>();

        for (int index = 0; index < assetNames.Length; index++)
        {
            string assetName = assetNames[index] ?? "";
            string friendlyName = assetName.StartsWith(plantPrefix, StringComparison.Ordinal) ? assetName.Substring(plantPrefix.Length) : assetName;
            friendlyNames[index] = friendlyName;
            nameCounts.TryGetValue(friendlyName, out int count);
            nameCounts[friendlyName] = count + 1;
        }

        for (int index = 0; index < friendlyNames.Length; index++)
        {
            if (nameCounts[friendlyNames[index]] < 2)
            {
                continue;
            }

            string assetPath = assetPaths != null && index < assetPaths.Length ? assetPaths[index] : null;
            if (string.IsNullOrEmpty(assetPath))
            {
                continue;
            }

            string[] segments = assetPath.Replace('\\', '/').Split('/');
            if (segments.Length < 2)
            {
                continue;
            }

            friendlyNames[index] = friendlyNames[index] + " (" + segments[segments.Length - 2] + ")";
        }

        return friendlyNames;
    }

    public static string FriendlyWeatherName(string assetName)
    {
        const string weatherPrefix = "Weather_";
        if (assetName == null)
        {
            return "";
        }

        return assetName.StartsWith(weatherPrefix, StringComparison.Ordinal) ? assetName.Substring(weatherPrefix.Length) : assetName;
    }

    private static bool ContainsIgnoringCase(IReadOnlyCollection<string> names, string candidate)
    {
        if (names == null)
        {
            return false;
        }

        foreach (string existingName in names)
        {
            if (string.Equals(existingName, candidate, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
#endif
