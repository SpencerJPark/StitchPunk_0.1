#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

public sealed class TerrainArtSlotField : VisualElement
{
    private const string RootClassName = "terrain-slot-field";
    private const string DropClassName = "terrain-slot-field--drop";
    private const string EmptyClassName = "terrain-slot-field--empty";
    private const int PickerPollMilliseconds = 100;
    private const int StripAspectRatio = 4;

    private readonly TerrainArtSlotDefinition slot;
    private readonly Func<Texture2D> read;
    private readonly Action<Texture2D> write;
    private readonly VisualElement thumbnail;
    private readonly Label plusGlyph;
    private readonly Label metaLabel;
    private readonly Label fileLabel;
    private readonly Button clearButton;
    private readonly VisualElement problemList;
    private readonly List<TerrainArtProblem> problems = new List<TerrainArtProblem>();
    private IVisualElementScheduledItem pickerPoll;
    private int pickerControlId;

    public IReadOnlyList<TerrainArtProblem> Problems { get { return problems; } }

    public event Action Changed;

    public TerrainArtSlotField(TerrainArtSlotDefinition slot, string label, Func<Texture2D> read, Action<Texture2D> write)
    {
        this.slot = slot;
        this.read = read;
        this.write = write;
        AddToClassList(RootClassName);

        VisualElement mainRow = new VisualElement();
        mainRow.AddToClassList("terrain-slot-field__main");
        Add(mainRow);

        thumbnail = new VisualElement();
        thumbnail.AddToClassList("terrain-slot-field__thumb");
        thumbnail.tooltip = "Click to pick an image, or drop one here";
        thumbnail.RegisterCallback<ClickEvent>((ClickEvent clickEvent) => OpenPicker());
        plusGlyph = new Label("+");
        plusGlyph.AddToClassList("terrain-slot-field__plus");
        plusGlyph.pickingMode = PickingMode.Ignore;
        thumbnail.Add(plusGlyph);
        mainRow.Add(thumbnail);

        VisualElement column = new VisualElement();
        column.AddToClassList("terrain-slot-field__column");
        mainRow.Add(column);

        Label nameLabel = new Label(label);
        nameLabel.AddToClassList("terrain-slot-field__label");
        nameLabel.tooltip = label;
        column.Add(nameLabel);

        metaLabel = new Label();
        metaLabel.AddToClassList("terrain-slot-field__meta");
        column.Add(metaLabel);

        fileLabel = new Label();
        fileLabel.AddToClassList("terrain-slot-field__file");
        column.Add(fileLabel);

        VisualElement buttonRow = new VisualElement();
        buttonRow.AddToClassList("terrain-slot-field__buttons");
        column.Add(buttonRow);
        buttonRow.Add(TerrainUi.MakeIconSquare("SaveAs", "Save a template PNG for this slot", SaveTemplate));
        clearButton = TerrainUi.MakeIconSquare(ToolkitIconsTrashName, "Clear this slot", ClearTexture);
        buttonRow.Add(clearButton);

        problemList = new VisualElement();
        problemList.AddToClassList("terrain-slot-field__problems");
        Add(problemList);

        RegisterCallback<DragUpdatedEvent>(OnDragUpdated);
        RegisterCallback<DragLeaveEvent>((DragLeaveEvent leaveEvent) => RemoveFromClassList(DropClassName));
        RegisterCallback<DragPerformEvent>(OnDragPerform);

        Refresh();
    }

    private const string ToolkitIconsTrashName = "TreeEditor.Trash";

    public void Refresh()
    {
        Texture2D texture = read();
        string assetPath = texture != null ? AssetDatabase.GetAssetPath(texture) : string.Empty;

        EnableInClassList(EmptyClassName, texture == null);
        plusGlyph.style.display = texture == null ? DisplayStyle.Flex : DisplayStyle.None;
        clearButton.SetEnabled(texture != null);

        // backgroundImage is the one inline style: the thumbnail is data, not look.
        Texture2D preview = texture != null ? (AssetPreview.GetAssetPreview(texture) ?? texture) : null;
        thumbnail.style.backgroundImage = preview != null ? new StyleBackground(preview) : new StyleBackground(StyleKeyword.None);

        string sizeText = DescribeSizeRule();
        metaLabel.text = sizeText;
        metaLabel.tooltip = sizeText;
        fileLabel.text = string.IsNullOrEmpty(assetPath) ? "no file" : Path.GetFileName(assetPath);
        fileLabel.tooltip = string.IsNullOrEmpty(assetPath) ? string.Empty : assetPath;

        problems.Clear();
        if (texture != null)
        {
            problems.AddRange(TerrainArtValidator.ValidateFile(slot, assetPath));
        }
        RebuildProblemLines();
    }

    private string DescribeSizeRule()
    {
        bool isStrip = slot.sizeRule == TerrainArtSizeRule.WidthIsHeightSquared || slot.width >= slot.height * StripAspectRatio;
        string dimensions = slot.width + " x " + slot.height;
        if (slot.sizeRule == TerrainArtSizeRule.AtMost)
        {
            return "up to " + dimensions;
        }
        return isStrip ? dimensions + " strip" : dimensions;
    }

    private void RebuildProblemLines()
    {
        problemList.Clear();
        for (int problemIndex = 0; problemIndex < problems.Count; problemIndex++)
        {
            string text = problems[problemIndex].message + " " + problems[problemIndex].fix;
            Label line = new Label(text);
            line.AddToClassList("terrain-slot-field__problem");
            line.tooltip = text;
            problemList.Add(line);
        }
    }

    private void Assign(Texture2D texture)
    {
        write(texture);
        Refresh();
        Changed?.Invoke();
    }

    private void ClearTexture()
    {
        Assign(null);
    }

    private void SaveTemplate()
    {
        string writtenPath = TerrainArtTemplateWriter.WriteTemplate(slot.id);
        if (string.IsNullOrEmpty(writtenPath))
        {
            return;
        }
        UnityEngine.Object written = AssetDatabase.LoadMainAssetAtPath(writtenPath);
        if (written != null)
        {
            EditorGUIUtility.PingObject(written);
        }
    }

    private static Texture2D FirstDraggedTexture()
    {
        UnityEngine.Object[] references = DragAndDrop.objectReferences;
        for (int referenceIndex = 0; referenceIndex < references.Length; referenceIndex++)
        {
            Texture2D texture = references[referenceIndex] as Texture2D;
            if (texture != null)
            {
                return texture;
            }
        }
        return null;
    }

    private void OnDragUpdated(DragUpdatedEvent dragEvent)
    {
        bool isValid = FirstDraggedTexture() != null;
        EnableInClassList(DropClassName, isValid);
        if (isValid)
        {
            DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
        }
    }

    private void OnDragPerform(DragPerformEvent dragEvent)
    {
        RemoveFromClassList(DropClassName);
        Texture2D texture = FirstDraggedTexture();
        if (texture == null)
        {
            return;
        }
        DragAndDrop.AcceptDrag();
        Assign(texture);
    }

    private void OpenPicker()
    {
        pickerControlId = GUIUtility.GetControlID(FocusType.Passive);
        EditorGUIUtility.ShowObjectPicker<Texture2D>(read(), false, string.Empty, pickerControlId);
        pickerPoll?.Pause();
        pickerPoll = schedule.Execute(PollPicker).Every(PickerPollMilliseconds);
    }

    private void PollPicker()
    {
        if (EditorGUIUtility.GetObjectPickerControlID() != pickerControlId)
        {
            pickerPoll?.Pause();
            return;
        }
        Texture2D picked = EditorGUIUtility.GetObjectPickerObject() as Texture2D;
        if (picked != null && picked != read())
        {
            Assign(picked);
        }
    }
}
#endif
