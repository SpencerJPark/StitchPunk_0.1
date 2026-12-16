using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using DotsAnimationToolkit.Editor;
using UnityEditor;
using UnityEngine;

// The animals as one shape set, so every animal on screen is one draw whatever it is and whatever frame it shows.
// New art: replace Wildlife.png (packed masks, black = ink; one 4:3 cell a frame, facing right) and run Rebuild.
public static class WildlifeArtBuilder
{
    private const string ArtFolder = "Assets/Art/Wildlife";
    private const string SourceSheetPath = ArtFolder + "/Wildlife.png";
    private const string CutoutPath = ArtFolder + "/Wildlife_Cutout.asset";
    private const string ShapeSetPath = ArtFolder + "/WildlifeSet.asset";
    private const string PrefabFolder = "Assets/Prefabs/Wildlife";

    private const int SheetColumns = 9;
    private const int SheetRows = 10;
    private const int SourcePixelsPerOutputPixel = 4;
    private const int OutlinePointBudget = 24;
    private const float OutlinePaddingPixels = 2f;

    private static readonly string[] GroundFrames = { AnimalCardAuthoring.StandFrame, AnimalCardAuthoring.StepAFrame, AnimalCardAuthoring.StepBFrame };
    private static readonly string[] BirdFrames =
    {
        AnimalCardAuthoring.StandFrame, AnimalCardAuthoring.StepAFrame, AnimalCardAuthoring.StepBFrame,
        AnimalCardAuthoring.WingsUpFrame, AnimalCardAuthoring.WingsDownFrame,
    };

    // In sheet order. The height is that of the whole cell, so it sets the animal's size.
    private static readonly AnimalArt[] Animals =
    {
        new AnimalArt("Bird", 0.7f, BirdFrames, new Color32(72, 79, 95, 255), new Color32(45, 50, 63, 255), new Color32(208, 118, 70, 255)),
        new AnimalArt("Rabbit", 0.75f, GroundFrames, new Color32(158, 130, 100, 255), new Color32(122, 96, 74, 255), new Color32(228, 212, 184, 255)),
        new AnimalArt("Squirrel", 0.62f, GroundFrames, new Color32(174, 92, 48, 255), new Color32(130, 64, 34, 255), new Color32(234, 212, 176, 255)),
        new AnimalArt("Deer", 2.1f, GroundFrames, new Color32(164, 112, 64, 255), new Color32(118, 78, 48, 255), new Color32(234, 214, 178, 255)),
        new AnimalArt("Wolf", 1.425f, GroundFrames, new Color32(117, 121, 129, 255), new Color32(76, 79, 89, 255), new Color32(202, 202, 198, 255)),
        new AnimalArt("Bear", 2.325f, GroundFrames, new Color32(100, 66, 46, 255), new Color32(68, 45, 32, 255), new Color32(172, 132, 92, 255)),
    };

    // The cells after those. New frames go here, at the end, so the cells before them never move.
    private static readonly string[] LaterSliceNames =
    {
        "Deer " + AnimalCardAuthoring.GrazeFrame, "Rabbit " + AnimalCardAuthoring.GrazeFrame,
    };

    // Then every animal's frames again for each of these, with the head-down frame after the steps.
    private static readonly string[] OtherViews = { AnimalCardAuthoring.FrontView, AnimalCardAuthoring.AwayView, AnimalCardAuthoring.BackView };

    [MenuItem("Stitch Punk/Content Authoring/Wildlife/Rebuild Art")]
    private static void RebuildFromMenu()
    {
        Rebuild(false);
    }

    [MenuItem("Stitch Punk/Content Authoring/Wildlife/Rebuild Art And Retrace Outlines")]
    private static void RebuildAndRetraceFromMenu()
    {
        if (EditorUtility.DisplayDialog("Retrace animal outlines",
            "This traces every animal's outline from the sheet again. Outlines you changed by hand are lost.", "Retrace", "Cancel"))
        {
            Rebuild(true);
        }
    }

    public static bool Rebuild(bool retraceOutlines)
    {
        List<string> sliceNames = new List<string>();
        foreach (AnimalArt animal in Animals)
        {
            foreach (string frameName in animal.frameNames) sliceNames.Add(animal.name + " " + frameName);
        }

        sliceNames.AddRange(LaterSliceNames);
        foreach (string viewName in OtherViews)
        {
            foreach (AnimalArt animal in Animals)
            {
                foreach (string frameName in animal.frameNames) sliceNames.Add(animal.name + " " + viewName + frameName);
                bool hasGrazeDrawing = System.Array.IndexOf(LaterSliceNames, animal.name + " " + AnimalCardAuthoring.GrazeFrame) >= 0;
                if (hasGrazeDrawing) sliceNames.Add(animal.name + " " + viewName + AnimalCardAuthoring.GrazeFrame);
            }
        }

        FlipbookAsset flipbook = PackedArtSheetBaker.BakeDistanceFieldSheet(SourceSheetPath, SheetColumns, SheetRows, sliceNames.ToArray(), SourcePixelsPerOutputPixel);
        if (flipbook == null) return false;

        CutoutAsset cutout = LoadOrTraceCutout(flipbook, sliceNames, retraceOutlines);
        if (cutout == null) return false;

        ShapeSetAsset shapeSet = AssetDatabase.LoadAssetAtPath<ShapeSetAsset>(ShapeSetPath);
        if (shapeSet == null) shapeSet = ShapeSetEditing.CreateShapeSetAsset(ShapeSetPath);

        foreach (CutoutCut cut in cutout.cuts)
        {
            if (!ShapeSetEditing.TryAddOrUpdateCutShape(shapeSet, cutout, cut.Address, cut.sliceName, out int shapeIndex, out string refusal))
            {
                Debug.LogError("[WildlifeArt] " + cut.sliceName + ": " + refusal);
                return false;
            }
        }

        if (!PackedArtSheetBaker.BakeLitShapeSet(shapeSet)) return false;

        foreach (AnimalArt animal in Animals)
        {
            PutArtOnPrefab(animal, shapeSet, cutout);
        }

        return true;
    }

    private static CutoutAsset LoadOrTraceCutout(FlipbookAsset flipbook, List<string> sliceNames, bool retraceOutlines)
    {
        CutoutAsset cutout = AssetDatabase.LoadAssetAtPath<CutoutAsset>(CutoutPath);
        if (cutout == null)
        {
            cutout = ScriptableObject.CreateInstance<CutoutAsset>();
            AssetDatabase.CreateAsset(cutout, CutoutPath);
        }

        cutout.flipbook = flipbook;
        cutout.arrayMode = CutoutArrayMode.Cuts;
        Vector2Int frameSize = cutout.FrameSize;
        cutout.pixelsPerUnit = frameSize.y;
        List<bool[]> sliceMasks = CutoutAlphaTracer.ReadLayerMasks(cutout.ResolveArray(), CutoutSliceIslandSettings.Default.alphaThreshold);

        for (int sliceIndex = 0; sliceIndex < sliceNames.Count; sliceIndex++)
        {
            string sliceName = sliceNames[sliceIndex];
            CutoutCut cut = cutout.cuts.Find(existingCut => existingCut.sliceName == sliceName);
            if (cut != null && !retraceOutlines) continue;

            List<Vector2> outline = CutoutSliceIslandBuilder.TraceOutline(sliceMasks[sliceIndex], frameSize,
                new RectInt(0, 0, frameSize.x, frameSize.y), CutoutCutKind.Outline, OutlinePointBudget, OutlinePaddingPixels);
            if (!CutoutCutEditing.HasValidPointOrder(outline))
            {
                Debug.LogError("[WildlifeArt] " + sliceName + " did not trace to a valid outline.");
                return null;
            }

            if (cut == null)
            {
                // Added to the list, never replaced: the shape set finds its shapes by the cut's name.
                cut = CutoutCutEditing.MakePolygonCut(cutout.cuts, sliceName, outline, frameSize);
                cut.name = "Body";
                cutout.cuts.Add(cut);
            }

            cut.outlinePixels = outline;
            cut.vertexBudget = OutlinePointBudget;
            // The same spot in every frame, so swapping frames never slides the body.
            cut.pivotPixels = new Vector2(frameSize.x * 0.5f, 0f);
        }

        EditorUtility.SetDirty(cutout);
        AssetDatabase.SaveAssetIfDirty(cutout);
        return cutout;
    }

    // Only the card changes. A prefab's own colours are kept once it has the art.
    private static void PutArtOnPrefab(AnimalArt animal, ShapeSetAsset shapeSet, CutoutAsset cutout)
    {
        string prefabPath = PrefabFolder + "/" + animal.name + ".prefab";
        GameObject prefabRoot = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            AnimalCardAuthoring[] cards = prefabRoot.GetComponentsInChildren<AnimalCardAuthoring>(true);
            for (int cardIndex = 1; cardIndex < cards.Length; cardIndex++)
            {
                Object.DestroyImmediate(cards[cardIndex].gameObject);
            }

            AnimalCardAuthoring card = cards[0];
            card.animalName = animal.name;
            card.heightMetres = animal.heightMetres;
            card.standingHeightMetres = MeasureStandingHeight(animal, cutout);

            MeshRenderer placeholderRenderer = card.GetComponent<MeshRenderer>();
            if (placeholderRenderer != null) Object.DestroyImmediate(placeholderRenderer);
            MeshFilter placeholderFilter = card.GetComponent<MeshFilter>();
            if (placeholderFilter != null) Object.DestroyImmediate(placeholderFilter);

            ShapeSetRendererAuthoring shapeRenderer = card.GetComponent<ShapeSetRendererAuthoring>();
            if (shapeRenderer == null) shapeRenderer = card.gameObject.AddComponent<ShapeSetRendererAuthoring>();
            // Not a check for the component: RequireComponent adds an empty one.
            if (shapeRenderer.shapeSet == null)
            {
                shapeRenderer.ownColours = true;
                shapeRenderer.baseColour = animal.baseColour;
                shapeRenderer.secondColour = animal.secondColour;
                shapeRenderer.thirdColour = animal.thirdColour;
            }

            shapeRenderer.shapeSet = shapeSet;
            shapeRenderer.shapeName = animal.name + " " + AnimalCardAuthoring.StandFrame;
            PrefabUtility.SaveAsPrefabAsset(prefabRoot, prefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(prefabRoot);
        }
    }

    private static float MeasureStandingHeight(AnimalArt animal, CutoutAsset cutout)
    {
        string standSliceName = animal.name + " " + AnimalCardAuthoring.StandFrame;
        CutoutCut standCut = cutout.cuts.Find(cut => cut.sliceName == standSliceName);
        float highestPixel = 0f;
        foreach (Vector2 outlinePoint in standCut.outlinePixels)
        {
            highestPixel = Mathf.Max(highestPixel, outlinePoint.y);
        }

        return highestPixel / cutout.FrameSize.y * animal.heightMetres;
    }

    private sealed class AnimalArt
    {
        public readonly string name;
        public readonly float heightMetres;
        public readonly string[] frameNames;
        public readonly Color baseColour;
        public readonly Color secondColour;
        public readonly Color thirdColour;

        public AnimalArt(string name, float heightMetres, string[] frameNames, Color baseColour, Color secondColour, Color thirdColour)
        {
            this.name = name;
            this.heightMetres = heightMetres;
            this.frameNames = frameNames;
            this.baseColour = baseColour;
            this.secondColour = secondColour;
            this.thirdColour = thirdColour;
        }
    }
}
