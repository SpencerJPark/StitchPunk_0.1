#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using DotsAnimationToolkit.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

// Biome tab detail: the noise recipe (shape, bands, outcomes) and a button that builds a test world from it.
// Only noiseStacks[0] is shown; further stacks stay in the data for "open to next noise".
public sealed class TerrainLookBiomeDetail : VisualElement
{
    private const int PreviewResolution = 128;
    private const float PreviewAreaMetres = 200f;
    private const int MaximumBandCount = TerrainBiomeBandStrip.ColourCount;
    private const float MinimumRaisedHeightMetres = 0.5f;

    private const string PreviewClassName = "terrain-look-biome-preview";
    private const string BandRowClassName = "terrain-look-biome-band-row";
    private const string SwatchClassName = "terrain-look-biome-swatch";
    private const string SwatchIndexClassPrefix = "terrain-look-biome-swatch--";
    private const string OutcomeClassName = "terrain-look-biome-band-row__outcome";
    private const string HeightClassName = "terrain-look-biome-band-row__height";
    private const string ShareClassName = "terrain-look-biome-band-row__share";
    private const string StaleClassName = "terrain-look-biome-test__stale";
    private const string TestButtonsClassName = "terrain-look-biome-test__buttons";

    private static readonly TerrainSplatLayer[] SelectableLayers =
    {
        TerrainSplatLayer.Dirt, TerrainSplatLayer.Grass, TerrainSplatLayer.Forest, TerrainSplatLayer.Stone, TerrainSplatLayer.Special1
    };

    private static readonly string[] LayerDisplayNames = { "Dirt", "Grass", "Forest", "Stone", "Special 1" };

    private readonly TerrainBiome biome;
    private readonly Action onBiomeChanged;
    private readonly List<Action> sliderRefreshActions = new List<Action>();
    private readonly List<Label> shareLabels = new List<Label>();
    private readonly List<VisualElement> swatches = new List<VisualElement>();

    private TerrainBiomeBandStrip strip;
    private Texture2D previewTexture;
    private Image previewImage;
    private Label staleLabel;
    private Label testStatusLine;
    private bool boundaryDragIsOpen;
    private int boundaryDragUndoGroup;

    public TerrainLookBiomeDetail(TerrainBiome biome, Action onBiomeChanged)
    {
        this.biome = biome;
        this.onBiomeChanged = onBiomeChanged;
        RegisterCallback<DetachFromPanelEvent>(OnDetachedFromPanel);
        RegisterCallback<AttachToPanelEvent>(OnAttachedToPanel);
        Rebuild();
    }

    public void Refresh()
    {
        foreach (Action refreshAction in sliderRefreshActions) refreshAction();
        RefreshStaleLine();
    }

    private TerrainBiomeNoiseStack Stack
    {
        get
        {
            if (biome == null || biome.noiseStacks == null || biome.noiseStacks.Count == 0) return null;
            TerrainBiomeNoiseStack stack = biome.noiseStacks[0];
            return stack != null && stack.bands != null && stack.bands.Count > 0 ? stack : null;
        }
    }

    private void OnDetachedFromPanel(DetachFromPanelEvent detachEvent)
    {
        DestroyPreviewTexture();
    }

    private void OnAttachedToPanel(AttachToPanelEvent attachEvent)
    {
        if (previewTexture == null && Stack != null) Rebuild();
    }

    private void DestroyPreviewTexture()
    {
        if (previewTexture != null) UnityEngine.Object.DestroyImmediate(previewTexture);
        previewTexture = null;
        if (previewImage != null) previewImage.image = null;
    }

    private void Rebuild()
    {
        Clear();
        sliderRefreshActions.Clear();
        shareLabels.Clear();
        swatches.Clear();
        DestroyPreviewTexture();
        strip = null;
        previewImage = null;

        TerrainBiomeNoiseStack stack = Stack;
        if (stack == null)
        {
            Add(TerrainUi.MakeEmpty("This biome uses its ground mix", "Noise bands replace the mix with a recipe you can see and shape.", "Use noise bands", UseDefaultNoiseBands));
            return;
        }

        strip = new TerrainBiomeBandStrip();
        strip.BoundaryMoved += OnBoundaryMoved;
        strip.BoundaryDragFinished += OnBoundaryDragFinished;
        strip.ColoursResolved += OnColoursResolved;

        Add(BuildNoiseCard(stack));
        Add(BuildBandsCard(stack));
        Add(BuildTestCard());

        strip.SetBoundaries(TerrainBiomeBands.BoundariesOf(stack));
        RegeneratePreview();
    }

    private void UseDefaultNoiseBands()
    {
        if (biome == null) return;
        Undo.RecordObject(biome, "Use noise bands");
        if (biome.noiseStacks == null) biome.noiseStacks = new List<TerrainBiomeNoiseStack>();
        if (biome.noiseStacks.Count > 0) biome.noiseStacks[0] = TerrainBiomeNoiseStack.CreateDefault();
        else biome.noiseStacks.Add(TerrainBiomeNoiseStack.CreateDefault());
        CommitEdit();
        Rebuild();
    }

    private void CommitEdit()
    {
        EditorUtility.SetDirty(biome);
        onBiomeChanged?.Invoke();
        RefreshStaleLine();
    }

    // ---------- Noise card ----------

    private VisualElement BuildNoiseCard(TerrainBiomeNoiseStack stack)
    {
        VisualElement card = TerrainUi.MakeCard("Noise", out VisualElement body);

        previewTexture = new Texture2D(PreviewResolution, PreviewResolution, TextureFormat.RGBA32, false);
        previewTexture.filterMode = FilterMode.Point;
        previewTexture.hideFlags = HideFlags.HideAndDontSave;
        previewImage = new Image();
        previewImage.image = previewTexture;
        previewImage.AddToClassList(PreviewClassName);
        previewImage.tooltip = "Top-down preview of the bands over 200 m, using the last test seed.";
        body.Add(previewImage);

        body.Add(MakeShapeSlider("Patch size (m)", 5f, 300f, "How wide one patch of a band is, in metres.",
            (TerrainBiomeNoiseShape shape) => shape.patchSizeMetres,
            (ref TerrainBiomeNoiseShape shape, float value) => shape.patchSizeMetres = value));
        body.Add(MakeShapeSlider("Stretch across", 0.25f, 4f, "Stretches patches along the X axis; above 1 makes them wider.",
            (TerrainBiomeNoiseShape shape) => shape.stretchX,
            (ref TerrainBiomeNoiseShape shape, float value) => shape.stretchX = value));
        body.Add(MakeShapeSlider("Stretch along", 0.25f, 4f, "Stretches patches along the Z axis; above 1 makes them longer.",
            (TerrainBiomeNoiseShape shape) => shape.stretchZ,
            (ref TerrainBiomeNoiseShape shape, float value) => shape.stretchZ = value));
        body.Add(MakeShapeSlider("Detail layers", 1f, 5f, "How many layers of finer detail are stacked on the patches.",
            (TerrainBiomeNoiseShape shape) => shape.octaves,
            (ref TerrainBiomeNoiseShape shape, float value) => shape.octaves = Mathf.RoundToInt(value)));
        body.Add(MakeShapeSlider("Roughness", 0.1f, 0.9f, "How strongly each finer layer shows; higher is rougher edges.",
            (TerrainBiomeNoiseShape shape) => shape.gain,
            (ref TerrainBiomeNoiseShape shape, float value) => shape.gain = value));
        body.Add(MakeShapeSlider("Seed offset", 0f, 99f, "Shifts the pattern without changing its look; try a few.",
            (TerrainBiomeNoiseShape shape) => shape.seedOffset,
            (ref TerrainBiomeNoiseShape shape, float value) => shape.seedOffset = Mathf.RoundToInt(value)));
        return card;
    }

    private delegate float ShapeRead(TerrainBiomeNoiseShape shape);
    private delegate void ShapeWrite(ref TerrainBiomeNoiseShape shape, float value);

    private VisualElement MakeShapeSlider(string label, float minimum, float maximum, string tooltip, ShapeRead read, ShapeWrite write)
    {
        VisualElement row = TerrainUi.MakeSliderRow(
            label,
            minimum,
            maximum,
            () => Stack != null ? read(Stack.shape) : minimum,
            (float newValue) =>
            {
                TerrainBiomeNoiseStack stack = Stack;
                if (stack == null) return;
                Undo.RecordObject(biome, "Change noise " + label);
                TerrainBiomeNoiseShape shape = stack.shape;
                write(ref shape, newValue);
                stack.shape = shape;
                CommitEdit();
                RegeneratePreview();
            },
            tooltip,
            out Action refresh);
        sliderRefreshActions.Add(refresh);
        return row;
    }

    private void RegeneratePreview()
    {
        TerrainBiomeNoiseStack stack = Stack;
        if (stack == null || previewTexture == null || strip == null) return;

        int previewSeed = TerrainBiomeTestWorld.LastSeed;
        Color32[] pixels = new Color32[PreviewResolution * PreviewResolution];
        for (int pixelZ = 0; pixelZ < PreviewResolution; pixelZ++)
        {
            float worldZ = (pixelZ + 0.5f) / PreviewResolution * PreviewAreaMetres - PreviewAreaMetres * 0.5f;
            for (int pixelX = 0; pixelX < PreviewResolution; pixelX++)
            {
                float worldX = (pixelX + 0.5f) / PreviewResolution * PreviewAreaMetres - PreviewAreaMetres * 0.5f;
                float noise01 = TerrainBiomeBands.Noise01(stack.shape, previewSeed, worldX, worldZ);
                int bandIndex = TerrainBiomeBands.BandIndexAt(stack, noise01);
                Color colour;
                if (!strip.TryGetBandColour(bandIndex, out colour))
                {
                    float grey = Mathf.Clamp01(noise01);
                    colour = new Color(grey, grey, grey, 1f);
                }
                pixels[pixelZ * PreviewResolution + pixelX] = colour;
            }
        }
        previewTexture.SetPixels32(pixels);
        previewTexture.Apply(false);
        previewImage.MarkDirtyRepaint();
    }

    private void OnColoursResolved()
    {
        RegeneratePreview();
    }

    // ---------- Bands card ----------

    private VisualElement BuildBandsCard(TerrainBiomeNoiseStack stack)
    {
        VisualElement card = TerrainUi.MakeCard("Bands", out VisualElement body);
        body.Add(strip);
        body.Add(TerrainUi.MakeHint("Drag the handles to change how much of the ground each band gets."));

        for (int bandIndex = 0; bandIndex < stack.bands.Count; bandIndex++)
            body.Add(BuildBandRow(stack, bandIndex));

        Button addButton = TerrainUi.MakeGhost("Add band", ToolkitIcons.Plus, "Split the widest band in half.", AddBand);
        addButton.SetEnabled(stack.bands.Count < MaximumBandCount);
        body.Add(addButton);
        return card;
    }

    private VisualElement BuildBandRow(TerrainBiomeNoiseStack stack, int bandIndex)
    {
        TerrainBiomeBand band = stack.bands[bandIndex];
        VisualElement row = new VisualElement();
        row.AddToClassList(BandRowClassName);

        VisualElement swatch = new VisualElement();
        swatch.AddToClassList(SwatchClassName);
        swatch.AddToClassList(SwatchIndexClassPrefix + (bandIndex % TerrainBiomeBandStrip.ColourCount));
        swatches.Add(swatch);
        row.Add(swatch);

        List<string> choices = BuildOutcomeChoices();
        DropdownField outcomeField = new DropdownField(choices, OutcomeChoiceIndex(band));
        outcomeField.AddToClassList(OutcomeClassName);
        outcomeField.tooltip = "What this band makes on the ground.";
        row.Add(outcomeField);

        FloatField heightField = new FloatField();
        heightField.AddToClassList(HeightClassName);
        heightField.tooltip = "Height in metres";
        heightField.SetValueWithoutNotify(band.raisedHeightMetres);
        heightField.style.display = band.outcome == TerrainBiomeBandOutcome.RaisedGround ? DisplayStyle.Flex : DisplayStyle.None;
        heightField.RegisterValueChangedCallback((ChangeEvent<float> changeEvent) =>
        {
            float clamped = Mathf.Max(MinimumRaisedHeightMetres, changeEvent.newValue);
            heightField.SetValueWithoutNotify(clamped);
            Undo.RecordObject(biome, "Change band height");
            band.raisedHeightMetres = clamped;
            CommitEdit();
        });
        row.Add(heightField);

        outcomeField.RegisterValueChangedCallback((ChangeEvent<string> changeEvent) =>
        {
            int chosenIndex = choices.IndexOf(changeEvent.newValue);
            if (chosenIndex < 0) return;
            Undo.RecordObject(biome, "Change band outcome");
            if (chosenIndex >= SelectableLayers.Length)
            {
                band.outcome = TerrainBiomeBandOutcome.RaisedGround;
            }
            else
            {
                band.outcome = TerrainBiomeBandOutcome.GroundLayer;
                band.groundLayer = SelectableLayers[chosenIndex];
            }
            heightField.style.display = band.outcome == TerrainBiomeBandOutcome.RaisedGround ? DisplayStyle.Flex : DisplayStyle.None;
            CommitEdit();
        });

        Label shareLabel = new Label();
        shareLabel.AddToClassList(ShareClassName);
        shareLabel.tooltip = "How much of the ground this band covers.";
        shareLabels.Add(shareLabel);
        row.Add(shareLabel);
        UpdateShareLabel(stack, bandIndex);

        int capturedBandIndex = bandIndex;
        Button removeButton = TerrainUi.MakeIconSquare(ToolkitIcons.Trash, "Remove this band; its neighbour takes its space.", () => RemoveBand(capturedBandIndex));
        removeButton.SetEnabled(stack.bands.Count > 1);
        row.Add(removeButton);
        return row;
    }

    private List<string> BuildOutcomeChoices()
    {
        List<string> choices = new List<string>();
        for (int layerIndex = 0; layerIndex < SelectableLayers.Length; layerIndex++)
        {
            string choice = LayerDisplayNames[layerIndex];
            string plantName = ReadPlantName(SelectableLayers[layerIndex]);
            if (plantName != null) choice += " (" + plantName + ")";
            choices.Add(choice);
        }
        choices.Add("Raised ground");
        return choices;
    }

    private string ReadPlantName(TerrainSplatLayer layer)
    {
        if (biome.palette == null) return null;
        TerrainPaletteLayer paletteLayer = biome.palette.GetLayer((int)layer);
        return paletteLayer.grassCover != null ? paletteLayer.grassCover.name : null;
    }

    private static int OutcomeChoiceIndex(TerrainBiomeBand band)
    {
        if (band.outcome == TerrainBiomeBandOutcome.RaisedGround) return SelectableLayers.Length;
        int layerIndex = Array.IndexOf(SelectableLayers, band.groundLayer);
        return layerIndex < 0 ? 0 : layerIndex;
    }

    private void UpdateShareLabel(TerrainBiomeNoiseStack stack, int bandIndex)
    {
        if (bandIndex >= shareLabels.Count) return;
        float lower = bandIndex > 0 ? stack.bands[bandIndex - 1].upperBound01 : 0f;
        float share = (stack.bands[bandIndex].upperBound01 - lower) * 100f;
        shareLabels[bandIndex].text = Mathf.RoundToInt(share) + "%";
    }

    private void UpdateAllShareLabels(TerrainBiomeNoiseStack stack)
    {
        for (int bandIndex = 0; bandIndex < stack.bands.Count; bandIndex++) UpdateShareLabel(stack, bandIndex);
    }

    private void OnBoundaryMoved(int boundaryIndex, float newUpperBound)
    {
        TerrainBiomeNoiseStack stack = Stack;
        if (stack == null || boundaryIndex < 0 || boundaryIndex >= stack.bands.Count - 1) return;

        if (!boundaryDragIsOpen)
        {
            boundaryDragIsOpen = true;
            Undo.IncrementCurrentGroup();
            boundaryDragUndoGroup = Undo.GetCurrentGroup();
        }
        Undo.RecordObject(biome, "Move band boundary");
        float lowestAllowed = (boundaryIndex > 0 ? stack.bands[boundaryIndex - 1].upperBound01 : 0f) + TerrainBiomeBandStrip.MinimumBandWidth01;
        float highestAllowed = stack.bands[boundaryIndex + 1].upperBound01 - TerrainBiomeBandStrip.MinimumBandWidth01;
        stack.bands[boundaryIndex].upperBound01 = Mathf.Clamp(newUpperBound, lowestAllowed, Mathf.Max(lowestAllowed, highestAllowed));
        EditorUtility.SetDirty(biome);
        UpdateAllShareLabels(stack);
        RegeneratePreview();
    }

    private void OnBoundaryDragFinished()
    {
        if (!boundaryDragIsOpen) return;
        boundaryDragIsOpen = false;
        Undo.CollapseUndoOperations(boundaryDragUndoGroup);
        CommitEdit();
    }

    private void RemoveBand(int bandIndex)
    {
        TerrainBiomeNoiseStack stack = Stack;
        if (stack == null || stack.bands.Count <= 1 || bandIndex < 0 || bandIndex >= stack.bands.Count) return;
        Undo.RecordObject(biome, "Remove band");
        stack.bands.RemoveAt(bandIndex);
        stack.bands[stack.bands.Count - 1].upperBound01 = 1f;
        CommitEdit();
        Rebuild();
    }

    private void AddBand()
    {
        TerrainBiomeNoiseStack stack = Stack;
        if (stack == null || stack.bands.Count >= MaximumBandCount) return;

        int widestIndex = 0;
        float widestWidth = -1f;
        for (int bandIndex = 0; bandIndex < stack.bands.Count; bandIndex++)
        {
            float lower = bandIndex > 0 ? stack.bands[bandIndex - 1].upperBound01 : 0f;
            float width = stack.bands[bandIndex].upperBound01 - lower;
            if (width > widestWidth)
            {
                widestWidth = width;
                widestIndex = bandIndex;
            }
        }

        TerrainBiomeBand widest = stack.bands[widestIndex];
        float widestLower = widestIndex > 0 ? stack.bands[widestIndex - 1].upperBound01 : 0f;
        int nextLayerIndex = (Mathf.Max(0, Array.IndexOf(SelectableLayers, widest.groundLayer)) + 1) % SelectableLayers.Length;

        TerrainBiomeBand inserted = new TerrainBiomeBand
        {
            upperBound01 = widestLower + widestWidth * 0.5f,
            outcome = widest.outcome,
            groundLayer = SelectableLayers[nextLayerIndex],
            raisedHeightMetres = widest.raisedHeightMetres,
            openToNextNoise = widest.openToNextNoise
        };
        Undo.RecordObject(biome, "Add band");
        stack.bands.Insert(widestIndex, inserted);
        CommitEdit();
        Rebuild();
    }

    // ---------- Test card ----------

    private VisualElement BuildTestCard()
    {
        VisualElement card = TerrainUi.MakeCard("Test", out VisualElement body);

        staleLabel = new Label();
        staleLabel.AddToClassList(StaleClassName);
        body.Add(staleLabel);

        testStatusLine = TerrainUiLists.MakeStatusLine(string.Empty);
        body.Add(testStatusLine);

        VisualElement buttonRow = new VisualElement();
        buttonRow.AddToClassList(TestButtonsClassName);
        buttonRow.Add(TerrainUi.MakePrimary("Test this biome", ToolkitIcons.Play, "Build a small test world from this biome with the last seed.", () => RunTest(false)));
        buttonRow.Add(TerrainUi.MakeSecondary("Reroll", null, "Build the test world again with a new seed.", () => RunTest(true)));
        body.Add(buttonRow);

        body.Add(TerrainUi.MakeHint("The first test takes about 40 s, a reroll about 20 s."));
        RefreshStaleLine();
        return card;
    }

    private void RunTest(bool rerollSeed)
    {
        string refusal;
        if (!TerrainBiomeTestWorld.CanBuildNow(out refusal))
        {
            testStatusLine.text = refusal;
            testStatusLine.tooltip = refusal;
            return;
        }

        int seed = rerollSeed ? TerrainBiomeTestWorld.RerollSeed() : TerrainBiomeTestWorld.LastSeed;
        string result = TerrainBiomeTestWorld.Build(biome, seed);
        string message = string.IsNullOrEmpty(result) ? "Built." : result;
        testStatusLine.text = message;
        testStatusLine.tooltip = message;
        RefreshStaleLine();
        RegeneratePreview();
    }

    private void RefreshStaleLine()
    {
        if (staleLabel == null) return;
        if (!TerrainBiomeTestWorld.HasBuiltTest(biome)) staleLabel.text = "No test world built yet.";
        else if (TerrainBiomeTestWorld.IsOutOfDate(biome)) staleLabel.text = "The test world is out of date.";
        else staleLabel.text = string.Empty;
    }
}
#endif
