using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

// OS-D21: every placeable building and ground prop draws in one draw call. That holds only while they all use one shape
// set, carry the same per-instance data, and have no mesh of their own.
public sealed class PlaceableBuildingArtTests
{
    private const string BuildingLibraryPath = "Assets/ScriptableObjects/Buildings/_BuildingLibrary.asset";
    private const string PropFolder = "Assets/Prefabs/ResourceNodes/";

    // Tree is not here: trees draw with their own foliage cards.
    private static readonly string[] PropNames =
    {
        "Rock", "SalvagePile", "ScrapPile", "WreckedCart", "Grave", "GraveHeadstone", "BanditLootCrate", "BanditStrongbox", "Log",
    };

    [Test]
    public void EveryPlaceableBuildingAndGroundProp_DrawsFromOneShapeSet()
    {
        List<GameObject> prefabs = new List<GameObject>();
        BuildingLibrarySO library = AssetDatabase.LoadAssetAtPath<BuildingLibrarySO>(BuildingLibraryPath);
        foreach (BuildingDefinitionSO definition in library.definitions)
        {
            if (definition.placement == BuildingPlacementRule.Wire) continue; // the wiring tool: nothing stands there
            prefabs.Add(definition.prefab);
        }

        prefabs.Add(library.ruinPrefab);

        foreach (string propName in PropNames)
        {
            prefabs.Add(AssetDatabase.LoadAssetAtPath<GameObject>(PropFolder + propName + ".prefab"));
        }

        ShapeSetAsset sharedSet = null;
        List<string> problems = new List<string>();
        foreach (GameObject prefab in prefabs)
        {
            ShapeSetRendererAuthoring[] shapeRenderers = prefab.GetComponentsInChildren<ShapeSetRendererAuthoring>(true);
            if (shapeRenderers.Length == 0 || prefab.GetComponentInChildren<MeshRenderer>(true) != null)
            {
                problems.Add(prefab.name + ": needs a Shape Set Renderer and no Mesh Renderer.");
                continue;
            }

            foreach (ShapeSetRendererAuthoring shapeRenderer in shapeRenderers)
            {
                if (sharedSet == null) sharedSet = shapeRenderer.shapeSet;
                if (shapeRenderer.shapeSet != sharedSet) problems.Add(prefab.name + ": uses another shape set.");
                if (!shapeRenderer.ownColours || shapeRenderer.partBones.Count > 0 || shapeRenderer.partFramesFromCode)
                {
                    problems.Add(prefab.name + ": carries different per-instance data, so it is a second draw.");
                }

                if (!ShapeSetValidation.TryResolveShape(shapeRenderer.shapeSet, shapeRenderer.shapeName, out int _, out string problem))
                {
                    problems.Add(prefab.name + ": " + problem);
                }
            }
        }

        Assert.IsEmpty(problems, string.Join("\n", problems));
    }
}
