#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using DotsAnimationToolkit.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

// Ordered sprite list with reorder/remove buttons; accepts Sprites and Textures dragged from the Project window.
public sealed class TerrainLookSpriteStrip : VisualElement
{
    const string DropReadyClass = "terrain-look-strip--drop-ready";
    const string RemoveIconName = "Toolbar Minus";

    readonly string emptyText;
    readonly Func<List<Sprite>> read;
    readonly Action<List<Sprite>> write;

    public TerrainLookSpriteStrip(string emptyText, Func<List<Sprite>> read, Action<List<Sprite>> write)
    {
        this.emptyText = emptyText;
        this.read = read;
        this.write = write;
        AddToClassList("terrain-look-strip");

        RegisterCallback<DragUpdatedEvent>(OnDragUpdated);
        RegisterCallback<DragPerformEvent>(OnDragPerform);
        RegisterCallback<DragLeaveEvent>((DragLeaveEvent leaveEvent) => RemoveFromClassList(DropReadyClass));

        Refresh();
    }

    public void Refresh()
    {
        Clear();
        List<Sprite> sprites = read();
        if (sprites == null || sprites.Count == 0)
        {
            Label emptyLabel = new Label(emptyText);
            emptyLabel.AddToClassList("terrain-look-strip__empty");
            Add(emptyLabel);
            return;
        }

        for (int spriteIndex = 0; spriteIndex < sprites.Count; spriteIndex++)
            Add(BuildItem(sprites, spriteIndex));
    }

    VisualElement BuildItem(List<Sprite> sprites, int spriteIndex)
    {
        Sprite sprite = sprites[spriteIndex];
        VisualElement item = new VisualElement();
        item.AddToClassList("terrain-look-strip__item");

        VisualElement thumb = new VisualElement();
        thumb.AddToClassList("terrain-look-strip__thumb");
        thumb.style.backgroundImage = new StyleBackground(sprite);
        thumb.tooltip = sprite != null ? sprite.name : "Missing sprite";
        item.Add(thumb);

        VisualElement buttons = new VisualElement();
        buttons.AddToClassList("terrain-look-strip__buttons");
        Button earlierButton = TerrainUi.MakeIconSquare(ToolkitIcons.StepBack, "Move earlier", () => MoveSprite(spriteIndex, spriteIndex - 1));
        earlierButton.SetEnabled(spriteIndex > 0);
        Button laterButton = TerrainUi.MakeIconSquare(ToolkitIcons.StepForward, "Move later", () => MoveSprite(spriteIndex, spriteIndex + 1));
        laterButton.SetEnabled(spriteIndex < sprites.Count - 1);
        buttons.Add(earlierButton);
        buttons.Add(laterButton);
        buttons.Add(TerrainUi.MakeIconSquare(RemoveIconName, "Remove", () => RemoveSprite(spriteIndex)));
        item.Add(buttons);
        return item;
    }

    void MoveSprite(int fromIndex, int toIndex)
    {
        List<Sprite> current = new List<Sprite>(read());
        if (fromIndex < 0 || fromIndex >= current.Count || toIndex < 0 || toIndex >= current.Count) return;
        write(TerrainLookPlantLogic.MoveItem(current, fromIndex, toIndex));
        Refresh();
    }

    void RemoveSprite(int index)
    {
        List<Sprite> current = new List<Sprite>(read());
        if (index < 0 || index >= current.Count) return;
        write(TerrainLookPlantLogic.RemoveItemAt(current, index));
        Refresh();
    }

    static bool DragCarriesSpriteOrTexture()
    {
        foreach (Object dragged in DragAndDrop.objectReferences)
            if (dragged is Sprite || dragged is Texture2D) return true;
        return false;
    }

    void OnDragUpdated(DragUpdatedEvent updateEvent)
    {
        if (!DragCarriesSpriteOrTexture()) return;
        DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
        AddToClassList(DropReadyClass);
        updateEvent.StopPropagation();
    }

    void OnDragPerform(DragPerformEvent performEvent)
    {
        RemoveFromClassList(DropReadyClass);
        if (!DragCarriesSpriteOrTexture()) return;
        DragAndDrop.AcceptDrag();

        List<Sprite> result = new List<Sprite>(read());
        bool changed = false;
        foreach (Object dragged in DragAndDrop.objectReferences)
        {
            if (dragged is Sprite droppedSprite)
                changed |= AppendIfNew(ref result, droppedSprite);
            else if (dragged is Texture2D droppedTexture)
            {
                List<Sprite> subSprites = new List<Sprite>();
                foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(droppedTexture)))
                    if (asset is Sprite subSprite) subSprites.Add(subSprite);
                subSprites.Sort((Sprite left, Sprite right) => string.CompareOrdinal(left.name, right.name));
                foreach (Sprite subSprite in subSprites)
                    changed |= AppendIfNew(ref result, subSprite);
            }
        }

        performEvent.StopPropagation();
        if (!changed) return;
        write(result);
        Refresh();
    }

    static bool AppendIfNew(ref List<Sprite> list, Sprite sprite)
    {
        if (sprite == null || list.Contains(sprite)) return false;
        list = TerrainLookPlantLogic.InsertItem(list, list.Count, sprite);
        return true;
    }
}
#endif
