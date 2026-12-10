using DotsAnimationToolkit;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

// Re-derives every design-driven part's slice from the rolled shapes (PersistedDesign) + palette
// (CharacterPalette) through the PartLibrary blob grid, and fans the results to the child quads on
// spawn. Runs after MinionRestoreApplySystem (so a restored minion's saved shapes/palette win over
// the fresh roll) and before SpawnInitCleanupSystem (which disables NewlySpawned). Writes child
// entities via ComponentLookup on the main thread — mirrors Ragdoll2DSpawnInitSystem. Never .Run().
[BurstCompile]
[UpdateInGroup(typeof(SpawnInitSystemGroup))]
[UpdateAfter(typeof(MinionRestoreApplySystem))]
[UpdateBefore(typeof(SpawnInitCleanupSystem))]
public partial struct DesignApplySystem : ISystem
{
    private ComponentLookup<TargetRestPose>          _restPoseLookup;
    private ComponentLookup<BodyPartTint>            _baseTintLookup;
    private ComponentLookup<BodyPartSecondaryTint>   _secondaryTintLookup;
    private ComponentLookup<BodyPartTertiaryTint>    _tertiaryTintLookup;
    private ComponentLookup<MergedGroupDesignSlot>   _groupDesignSlotLookup;
    private BufferLookup<MergedGroupRegionDesignSlot> _regionDesignSlotLookup;
    private ComponentLookup<RegionColourBProperty>   _regionColourBLookup;
    private ComponentLookup<RegionColourCProperty>   _regionColourCLookup;
    private ComponentLookup<RegionColourDProperty>   _regionColourDLookup;
    private ComponentLookup<PersistedDesign>         _persistedDesignLookup;
    private ComponentLookup<CharacterPalette>        _paletteLookup;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<GameSceneTag>();
        state.RequireForUpdate<PartLibrary>();
        state.RequireForUpdate<ColorPaletteLibrary>();
        _restPoseLookup      = state.GetComponentLookup<TargetRestPose>(false);
        _baseTintLookup      = state.GetComponentLookup<BodyPartTint>(false);
        _secondaryTintLookup = state.GetComponentLookup<BodyPartSecondaryTint>(false);
        _tertiaryTintLookup  = state.GetComponentLookup<BodyPartTertiaryTint>(false);
        _groupDesignSlotLookup = state.GetComponentLookup<MergedGroupDesignSlot>(true);
        _regionDesignSlotLookup = state.GetBufferLookup<MergedGroupRegionDesignSlot>(true);
        _regionColourBLookup = state.GetComponentLookup<RegionColourBProperty>(false);
        _regionColourCLookup = state.GetComponentLookup<RegionColourCProperty>(false);
        _regionColourDLookup = state.GetComponentLookup<RegionColourDProperty>(false);
        _persistedDesignLookup = state.GetComponentLookup<PersistedDesign>(true);
        _paletteLookup         = state.GetComponentLookup<CharacterPalette>(true);
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        PartLibrary library = SystemAPI.GetSingleton<PartLibrary>();
        ColorPaletteLibrary colorLibrary = SystemAPI.GetSingleton<ColorPaletteLibrary>();
        if (!library.library.IsCreated || !colorLibrary.blob.IsCreated)
            return;

        _restPoseLookup.Update(ref state);
        _baseTintLookup.Update(ref state);
        _secondaryTintLookup.Update(ref state);
        _tertiaryTintLookup.Update(ref state);
        _persistedDesignLookup.Update(ref state);
        _paletteLookup.Update(ref state);

        // Main-thread ComponentLookup writes below conflict with toolkit presentation jobs reading
        // these same components still in flight from a prior frame — complete the input dependency
        // before writing.
        state.CompleteDependency();

        foreach ((DynamicBuffer<BodyPart> parts, RefRO<UnitDesignRef> unitDesignRef) in
            SystemAPI.Query<DynamicBuffer<BodyPart>, RefRO<UnitDesignRef>>()
                .WithAll<NewlySpawned>())
        {
            Entity designEntity = unitDesignRef.ValueRO.designEntity;
            if (!_persistedDesignLookup.HasComponent(designEntity) || !_paletteLookup.HasComponent(designEntity))
                continue;

            DesignApplyUtil.ApplyDesign(
                parts,
                _persistedDesignLookup[designEntity].slots,
                _paletteLookup[designEntity],
                ref library.library.Value,
                ref colorLibrary.blob.Value,
                ref _restPoseLookup,
                ref _baseTintLookup,
                ref _secondaryTintLookup,
                ref _tertiaryTintLookup);
        }

        _groupDesignSlotLookup.Update(ref state);
        _regionDesignSlotLookup.Update(ref state);
        _regionColourBLookup.Update(ref state);
        _regionColourCLookup.Update(ref state);
        _regionColourDLookup.Update(ref state);
        foreach ((DynamicBuffer<MergedGroupRef> mergedGroups, RefRO<UnitDesignRef> unitDesignRef) in
            SystemAPI.Query<DynamicBuffer<MergedGroupRef>, RefRO<UnitDesignRef>>()
                .WithAll<NewlySpawned>())
        {
            Entity designEntity = unitDesignRef.ValueRO.designEntity;
            if (!_persistedDesignLookup.HasComponent(designEntity) || !_paletteLookup.HasComponent(designEntity))
                continue;

            ApplyDesignColourToMergedGroups(
                mergedGroups,
                _persistedDesignLookup[designEntity].slots,
                _paletteLookup[designEntity],
                ref library.library.Value,
                ref colorLibrary.blob.Value,
                ref _groupDesignSlotLookup,
                ref _baseTintLookup,
                ref _secondaryTintLookup,
                ref _tertiaryTintLookup);
            ApplyDesignColourToMergedGroupRegions(
                mergedGroups,
                _persistedDesignLookup[designEntity].slots,
                _paletteLookup[designEntity],
                ref library.library.Value,
                ref colorLibrary.blob.Value,
                ref _regionDesignSlotLookup,
                ref _baseTintLookup,
                ref _regionColourBLookup,
                ref _regionColourCLookup,
                ref _regionColourDLookup);
        }
    }

    // A group drawn as one mesh with colour regions (jacket, trousers, skin): one colour per region.
    // Region 0 is the material's main colour; a region with no design slot takes the Shirts palette.
    public static void ApplyDesignColourToMergedGroupRegions(
        in DynamicBuffer<MergedGroupRef> mergedGroups,
        in FixedList512Bytes<DesignSlot> slots,
        in CharacterPalette palette,
        ref PartLibraryBlob library,
        ref ColorPaletteLibraryBlob colorLibrary,
        ref BufferLookup<MergedGroupRegionDesignSlot> regionDesignSlotLookup,
        ref ComponentLookup<BodyPartTint> baseTintLookup,
        ref ComponentLookup<RegionColourBProperty> regionColourBLookup,
        ref ComponentLookup<RegionColourCProperty> regionColourCLookup,
        ref ComponentLookup<RegionColourDProperty> regionColourDLookup)
    {
        PartPaletteSlot clothingSlot = new PartPaletteSlot
        {
            palette = ColorPaletteType.Shirts,
            minColorIndex = 0,
            maxColorIndex = short.MaxValue,
            useAlternateColor = false,
        };
        bool hasClothingColor = DesignApplyUtil.ResolveColor(ref colorLibrary, palette, clothingSlot, out float4 clothingColor);

        for (int groupIndex = 0; groupIndex < mergedGroups.Length; groupIndex++)
        {
            Entity groupEntity = mergedGroups[groupIndex].group;
            if (!regionDesignSlotLookup.HasBuffer(groupEntity))
                continue;

            DynamicBuffer<MergedGroupRegionDesignSlot> regionSlots = regionDesignSlotLookup[groupEntity];
            for (int regionIndex = 0; regionIndex < regionSlots.Length; regionIndex++)
            {
                MergedGroupRegionDesignSlot regionSlot = regionSlots[regionIndex];
                float4 regionColor = clothingColor;
                bool hasRegionColor = hasClothingColor;

                int defIndex = (int)regionSlot.unitPart;
                if (regionSlot.unitPart != UnitPartId.None && defIndex >= 0 && defIndex < library.parts.Length)
                {
                    ref PartDef def = ref library.parts[defIndex];
                    FixedString32Bytes tag = DesignApplyUtil.GetTag(palette.groups, def.group);
                    int offset = DesignApplyUtil.GetShapeIndex(slots, (int)regionSlot.target);
                    DesignApplyUtil.SliceAtOffset(ref def, tag, offset, out int matchedDesignIndex);
                    if (matchedDesignIndex >= 0 && matchedDesignIndex < def.designs.Length
                        && DesignApplyUtil.ResolveColor(ref colorLibrary, palette, def.designs[matchedDesignIndex].primaryColor, out float4 primaryColor))
                    {
                        regionColor = primaryColor;
                        hasRegionColor = true;
                    }
                }

                if (!hasRegionColor)
                    continue;

                if (regionIndex == 0 && baseTintLookup.HasComponent(groupEntity))
                    baseTintLookup[groupEntity] = new BodyPartTint { Value = regionColor };
                else if (regionIndex == 1 && regionColourBLookup.HasComponent(groupEntity))
                    regionColourBLookup[groupEntity] = new RegionColourBProperty { Value = regionColor };
                else if (regionIndex == 2 && regionColourCLookup.HasComponent(groupEntity))
                    regionColourCLookup[groupEntity] = new RegionColourCProperty { Value = regionColor };
                else if (regionIndex == 3 && regionColourDLookup.HasComponent(groupEntity))
                    regionColourDLookup[groupEntity] = new RegionColourDProperty { Value = regionColor };
            }
        }
    }

    // Same colour resolution ApplyDesign gives a piece with the group's baked MergedGroupDesignSlot;
    // a group without one takes the Shirts palette.
    public static void ApplyDesignColourToMergedGroups(
        in DynamicBuffer<MergedGroupRef> mergedGroups,
        in FixedList512Bytes<DesignSlot> slots,
        in CharacterPalette palette,
        ref PartLibraryBlob library,
        ref ColorPaletteLibraryBlob colorLibrary,
        ref ComponentLookup<MergedGroupDesignSlot> groupDesignSlotLookup,
        ref ComponentLookup<BodyPartTint> baseTintLookup,
        ref ComponentLookup<BodyPartSecondaryTint> secondaryTintLookup,
        ref ComponentLookup<BodyPartTertiaryTint> tertiaryTintLookup)
    {
        PartPaletteSlot clothingSlot = new PartPaletteSlot
        {
            palette = ColorPaletteType.Shirts,
            minColorIndex = 0,
            maxColorIndex = short.MaxValue,
            useAlternateColor = false,
        };
        bool hasClothingColor = DesignApplyUtil.ResolveColor(ref colorLibrary, palette, clothingSlot, out float4 clothingColor);

        for (int groupIndex = 0; groupIndex < mergedGroups.Length; groupIndex++)
        {
            Entity groupEntity = mergedGroups[groupIndex].group;
            if (!baseTintLookup.HasComponent(groupEntity))
                continue;

            int defIndex = -1;
            MergedGroupDesignSlot designSlot = default;
            if (groupDesignSlotLookup.HasComponent(groupEntity))
            {
                designSlot = groupDesignSlotLookup[groupEntity];
                defIndex = (int)designSlot.unitPart;
            }

            if (defIndex < 0 || defIndex >= library.parts.Length)
            {
                if (hasClothingColor)
                    baseTintLookup[groupEntity] = new BodyPartTint { Value = clothingColor };
                continue;
            }

            ref PartDef def = ref library.parts[defIndex];
            FixedString32Bytes tag = DesignApplyUtil.GetTag(palette.groups, def.group);
            int offset = DesignApplyUtil.GetShapeIndex(slots, (int)designSlot.target);
            DesignApplyUtil.SliceAtOffset(ref def, tag, offset, out int matchedDesignIndex);
            if (matchedDesignIndex < 0 || matchedDesignIndex >= def.designs.Length)
                continue;

            ref PartDesignDef design = ref def.designs[matchedDesignIndex];
            if (DesignApplyUtil.ResolveColor(ref colorLibrary, palette, design.primaryColor, out float4 primaryColor))
                baseTintLookup[groupEntity] = new BodyPartTint { Value = primaryColor };
            if (secondaryTintLookup.HasComponent(groupEntity)
                && DesignApplyUtil.ResolveColor(ref colorLibrary, palette, design.secondaryColor, out float4 secondaryColor))
                secondaryTintLookup[groupEntity] = new BodyPartSecondaryTint { Value = secondaryColor };
            if (tertiaryTintLookup.HasComponent(groupEntity)
                && DesignApplyUtil.ResolveColor(ref colorLibrary, palette, design.tertiaryColor, out float4 tertiaryColor))
                tertiaryTintLookup[groupEntity] = new BodyPartTertiaryTint { Value = tertiaryColor };
        }
    }

    // Shirts for every group: the fallback when no design slot was baked,
    // kept public for callers that only hold the palette.
    public static void ApplyFallbackClothingColourToMergedGroups(
        in DynamicBuffer<MergedGroupRef> mergedGroups,
        in CharacterPalette palette,
        ref ColorPaletteLibraryBlob colorLibrary,
        ref ComponentLookup<BodyPartTint> baseTintLookup)
    {
        PartPaletteSlot clothingSlot = new PartPaletteSlot
        {
            palette = ColorPaletteType.Shirts,
            minColorIndex = 0,
            maxColorIndex = short.MaxValue,
            useAlternateColor = false,
        };
        if (!DesignApplyUtil.ResolveColor(ref colorLibrary, palette, clothingSlot, out float4 clothingColor))
            return;

        for (int groupIndex = 0; groupIndex < mergedGroups.Length; groupIndex++)
        {
            Entity groupEntity = mergedGroups[groupIndex].group;
            if (baseTintLookup.HasComponent(groupEntity))
                baseTintLookup[groupEntity] = new BodyPartTint { Value = clothingColor };
        }
    }
}
