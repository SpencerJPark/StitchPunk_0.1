using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using DotsAnimationToolkit.Editor;
using UnityEditor;
using UnityEngine;

// Camp buildings and ground props as cards fused into one shape set, so all of them are one draw (OS-D21, Array Shapes AS7-AS8).
// New art: replace WorldCards.png (packed masks, black = ink) and run Rebuild; hand-posed assemblies are kept.
// What each object is made of lives in WorldCardArtLayouts.
public static class WorldCardArtBuilder
{
    private const string ArtFolder = "Assets/Art/WorldCards";
    private const string SourceSheetPath = ArtFolder + "/WorldCards.png";
    private const string CutoutPath = ArtFolder + "/WorldCards_Cutout.asset";
    private const string ShapeSetPath = ArtFolder + "/WorldCardSet.asset";
    private const string LitShaderPath = "Packages/com.dotsanimationtoolkit/Shaders/ToolkitShapeSetLit.shadergraph";

    private const int SheetColumns = 4;
    private const int SheetRows = 4;
    private const int SourcePixelsPerOutputPixel = 2;

    [MenuItem("Stitch Punk/Content Authoring/World Cards/Rebuild Art")]
    private static void RebuildFromMenu()
    {
        Rebuild(false);
    }

    [MenuItem("Stitch Punk/Content Authoring/World Cards/Rebuild Art And Reset Poses")]
    private static void RebuildAndResetFromMenu()
    {
        if (EditorUtility.DisplayDialog("Reset world card poses",
            "This puts every cut and card of the buildings and props back to the placeholder layout. Poses you changed are lost.", "Reset", "Cancel"))
        {
            Rebuild(true);
        }
    }

    public static bool Rebuild(bool resetCutsAndPoses)
    {
        FlipbookAsset flipbook = BakeDistanceFieldSheet();
        if (flipbook == null) return false;

        CutoutAsset cutout = LoadOrBuildCutout(flipbook, resetCutsAndPoses);
        ShapeSetAsset shapeSet = AssetDatabase.LoadAssetAtPath<ShapeSetAsset>(ShapeSetPath);
        if (shapeSet == null) shapeSet = ShapeSetEditing.CreateShapeSetAsset(ShapeSetPath);

        foreach (WorldCardShape shape in WorldCardArtLayouts.DescribeShapes())
        {
            SheetAssemblyAsset assembly = LoadOrBuildAssembly(shape, cutout, flipbook, resetCutsAndPoses);
            if (!ShapeSetEditing.TryAddOrUpdateAssemblyShape(shapeSet, assembly, 0, shape.shapeName, out int shapeIndex, out string refusal))
            {
                Debug.LogError("[WorldCardArt] " + shape.shapeName + ": " + refusal);
                return false;
            }
        }

        if (!ShapeSetBakeBuilder.TryBake(shapeSet, out string bakeProblem))
        {
            Debug.LogError("[WorldCardArt] " + bakeProblem);
            return false;
        }

        Shader litShader = AssetDatabase.LoadAssetAtPath<Shader>(LitShaderPath);
        if (shapeSet.material.shader != litShader)
        {
            shapeSet.material.shader = litShader;
            ShapeSetMaterialBuilder.WriteBakedProperties(shapeSet);
            AssetDatabase.SaveAssetIfDirty(shapeSet.material);
        }

        foreach (WorldCardPrefab prefab in WorldCardArtLayouts.DescribePrefabs())
        {
            PutArtOnPrefab(prefab, shapeSet);
        }

        return true;
    }

    private static FlipbookAsset BakeDistanceFieldSheet()
    {
        TextureImporter importer = AssetImporter.GetAtPath(SourceSheetPath) as TextureImporter;
        if (importer == null)
        {
            Debug.LogError("[WorldCardArt] No sheet at " + SourceSheetPath + ".");
            return null;
        }

        TextureImporterSettings settings = new TextureImporterSettings();
        importer.ReadTextureSettings(settings);
        if (settings.textureShape != TextureImporterShape.Texture2DArray || settings.flipbookColumns != SheetColumns
            || settings.flipbookRows != SheetRows || settings.sRGBTexture || settings.npotScale != TextureImporterNPOTScale.None)
        {
            settings.textureShape = TextureImporterShape.Texture2DArray;
            settings.flipbookColumns = SheetColumns;
            settings.flipbookRows = SheetRows;
            settings.sRGBTexture = false;
            settings.mipmapEnabled = true;
            settings.npotScale = TextureImporterNPOTScale.None;
            importer.SetTextureSettings(settings);
            importer.maxTextureSize = 4096;
            importer.SaveAndReimport();
        }

        string bakedPath = FlipbookDistanceFieldBuilder.Bake(SourceSheetPath, SourcePixelsPerOutputPixel, true, out string bakeError);
        if (bakedPath == null)
        {
            Debug.LogError("[WorldCardArt] " + bakeError);
            return null;
        }

        FlipbookAsset flipbook = FlipbookDistanceFieldBuilder.ConfigureFlipbookForBakedGrid(bakedPath, null);
        for (int sliceIndex = 0; sliceIndex < WorldCardArtLayouts.SliceNames.Length; sliceIndex++)
        {
            flipbook.frames[sliceIndex].name = WorldCardArtLayouts.SliceNames[sliceIndex];
        }

        EditorUtility.SetDirty(flipbook);
        AssetDatabase.SaveAssetIfDirty(flipbook);
        return flipbook;
    }

    private static CutoutAsset LoadOrBuildCutout(FlipbookAsset flipbook, bool reset)
    {
        CutoutAsset cutout = AssetDatabase.LoadAssetAtPath<CutoutAsset>(CutoutPath);
        if (cutout == null)
        {
            cutout = ScriptableObject.CreateInstance<CutoutAsset>();
            AssetDatabase.CreateAsset(cutout, CutoutPath);
        }

        cutout.flipbook = flipbook;
        cutout.arrayMode = CutoutArrayMode.Cuts;
        cutout.pixelsPerUnit = cutout.FrameSize.x / WorldCardArtLayouts.SliceMetres;
        if (reset) cutout.cuts.Clear();

        // Cuts already there are kept, so a new object's cuts arrive without undoing a hand-drawn one.
        foreach (WorldCardCut describedCut in WorldCardArtLayouts.DescribeCuts())
        {
            if (!cutout.cuts.Exists(existingCut => existingCut.sliceName == describedCut.sliceName && existingCut.name == describedCut.cutName))
            {
                AddCut(cutout, describedCut);
            }
        }

        EditorUtility.SetDirty(cutout);
        AssetDatabase.SaveAssetIfDirty(cutout);
        return cutout;
    }

    private static void AddCut(CutoutAsset cutout, WorldCardCut describedCut)
    {
        float pixelsPerMetre = cutout.pixelsPerUnit;
        List<Vector2> outlinePixels = new List<Vector2>(describedCut.outlineMetres.Length);
        foreach (Vector2 cornerMetres in describedCut.outlineMetres)
        {
            outlinePixels.Add(cornerMetres * pixelsPerMetre);
        }

        CutoutCut cut = CutoutCutEditing.MakePolygonCut(cutout.cuts, describedCut.sliceName, outlinePixels, cutout.FrameSize);
        cut.name = describedCut.cutName;
        cut.pivotPixels = describedCut.pivotMetres * pixelsPerMetre;
        cutout.cuts.Add(cut);
    }

    private static SheetAssemblyAsset LoadOrBuildAssembly(WorldCardShape shape, CutoutAsset cutout, FlipbookAsset flipbook, bool reset)
    {
        string assemblyPath = ArtFolder + "/" + shape.shapeName + "_Assembly.asset";
        SheetAssemblyAsset assembly = AssetDatabase.LoadAssetAtPath<SheetAssemblyAsset>(assemblyPath);
        if (assembly != null && !reset) return assembly;

        if (assembly == null)
        {
            assembly = ScriptableObject.CreateInstance<SheetAssemblyAsset>();
            AssetDatabase.CreateAsset(assembly, assemblyPath);
        }

        assembly.parts.Clear();
        assembly.views.Clear();
        assembly.facings = new SheetAssemblyFacing[] { new SheetAssemblyFacing { viewIndex = -1 } };
        for (int cardIndex = 0; cardIndex < shape.cards.Count; cardIndex++)
        {
            assembly.AddPart(flipbook, shape.cards[cardIndex].partName, cutout);
            assembly.parts[cardIndex].cutAddress = shape.cards[cardIndex].cutAddress;
        }

        SheetAssemblyView view = assembly.CreateViewForFacing(0, null, false);
        for (int cardIndex = 0; cardIndex < shape.cards.Count; cardIndex++)
        {
            WorldCardPlacement card = shape.cards[cardIndex];
            SheetAssemblyPose pose = view.poses[cardIndex];
            pose.centre = new Vector2(card.position.x, card.position.y);
            pose.depth = 0f;
            pose.forward = -card.position.z;
            Vector3 eulerDegrees = card.rotation.eulerAngles;
            pose.pitchDegrees = eulerDegrees.x;
            pose.yawDegrees = eulerDegrees.y;
            pose.rotationDegrees = eulerDegrees.z;
            pose.size = card.stretch * WorldCardArtLayouts.SliceMetres;
        }

        EditorUtility.SetDirty(assembly);
        AssetDatabase.SaveAssetIfDirty(assembly);
        return assembly;
    }

    // Only the picture changes: scripts, colliders and the root stay.
    private static void PutArtOnPrefab(WorldCardPrefab prefab, ShapeSetAsset shapeSet)
    {
        GameObject prefabRoot = PrefabUtility.LoadPrefabContents(prefab.prefabPath);
        try
        {
            foreach (MeshRenderer oldRenderer in prefabRoot.GetComponentsInChildren<MeshRenderer>(true))
            {
                GameObject oldArt = oldRenderer.gameObject;
                Object.DestroyImmediate(oldRenderer);
                MeshFilter oldFilter = oldArt.GetComponent<MeshFilter>();
                if (oldFilter != null) Object.DestroyImmediate(oldFilter);

                bool isEmpty = oldArt != prefabRoot && oldArt.transform.childCount == 0 && oldArt.GetComponents<Component>().Length == 1;
                if (isEmpty) Object.DestroyImmediate(oldArt);
            }

            Transform artTransform = prefabRoot.transform.Find(prefab.artObjectName);
            if (artTransform == null)
            {
                artTransform = new GameObject(prefab.artObjectName).transform;
                artTransform.SetParent(prefabRoot.transform, false);
            }

            ShapeSetRendererAuthoring shapeRenderer = artTransform.GetComponent<ShapeSetRendererAuthoring>();
            if (shapeRenderer == null)
            {
                // An object kept for its script was sized to fit a stretched cube; the cards are already in metres.
                artTransform.localPosition = Vector3.zero;
                artTransform.localRotation = Quaternion.identity;
                artTransform.localScale = Vector3.one;
                shapeRenderer = artTransform.gameObject.AddComponent<ShapeSetRendererAuthoring>();
                shapeRenderer.ownColours = true;
                shapeRenderer.baseColour = prefab.baseColour;
                shapeRenderer.secondColour = prefab.secondColour;
                shapeRenderer.thirdColour = prefab.thirdColour;
            }

            shapeRenderer.shapeSet = shapeSet;
            shapeRenderer.shapeName = prefab.shapeName;
            PrefabUtility.SaveAsPrefabAsset(prefabRoot, prefab.prefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(prefabRoot);
        }
    }
}
