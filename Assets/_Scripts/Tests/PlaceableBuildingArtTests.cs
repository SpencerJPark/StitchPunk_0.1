using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

// OS-D21: every placeable building draws in one draw call. That holds only while they all use one shape set, carry the
// same per-instance data, and have no mesh of their own.
public sealed class PlaceableBuildingArtTests
{
    private const string BuildingLibraryPath = "Assets/ScriptableObjects/Buildings/_BuildingLibrary.asset";

    // Buildings still on a placeholder mesh. Take a name out as soon as its shape is in the set.
    private static readonly List<string> WaitingForArt = new List<string> { "Battery" };

    [Test]
    public void EveryPlaceableBuilding_DrawsFromOneShapeSet()
    {
        BuildingLibrarySO library = AssetDatabase.LoadAssetAtPath<BuildingLibrarySO>(BuildingLibraryPath);
        ShapeSetAsset sharedSet = null;
        List<string> problems = new List<string>();
        for (int definitionIndex = 0; definitionIndex < library.definitions.Length; definitionIndex++)
        {
            BuildingDefinitionSO definition = library.definitions[definitionIndex];
            if (WaitingForArt.Contains(definition.name)) continue;
            ShapeSetRendererAuthoring[] shapeRenderers = definition.prefab.GetComponentsInChildren<ShapeSetRendererAuthoring>(true);
            if (shapeRenderers.Length != 1 || definition.prefab.GetComponentInChildren<MeshRenderer>(true) != null)
            {
                problems.Add(definition.name + ": needs exactly one Shape Set Renderer and no Mesh Renderer.");
                continue;
            }

            ShapeSetRendererAuthoring shapeRenderer = shapeRenderers[0];
            if (sharedSet == null) sharedSet = shapeRenderer.shapeSet;
            if (shapeRenderer.shapeSet != sharedSet) problems.Add(definition.name + ": uses another shape set.");
            if (!shapeRenderer.ownColours || shapeRenderer.partBones.Count > 0 || shapeRenderer.partFramesFromCode)
            {
                problems.Add(definition.name + ": carries different per-instance data, so it is a second draw.");
            }

            if (!ShapeSetValidation.TryResolveShape(shapeRenderer.shapeSet, shapeRenderer.shapeName, out int _, out string problem))
            {
                problems.Add(definition.name + ": " + problem);
            }
        }

        Assert.IsEmpty(problems, string.Join("\n", problems));
    }
}
