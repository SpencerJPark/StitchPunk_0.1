using DotsAnimationToolkit;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;

// Runtime re-skin consumer. Reads the root ChangeDesignRequest flag (enabled-only) and the payload on the
// design entity: applies the palette shifts
// (shape tags + alternate-colour mode) to CharacterPalette and the explicit shape overrides to
// PersistedDesign so the new look persists, then re-derives EVERY design-driven slice + colour
// through the blobs and fans it to the child quads (a palette shift touches many parts at once —
// e.g. zombification flips every palette entry to its alternative variant), and disables the
// request (one-shot). Lives in DesignSystemGroup (after Health, before Animation) so a
// conversion-fired re-skin lands before the image-index push. Writes children on the main thread.
[BurstCompile]
[UpdateInGroup(typeof(DesignSystemGroup))]
public partial struct DesignChangeSystem : ISystem
{
    private ComponentLookup<TargetRestPose>          _restPoseLookup;
    private ComponentLookup<BodyPartTint>            _baseTintLookup;
    private ComponentLookup<BodyPartSecondaryTint>   _secondaryTintLookup;
    private ComponentLookup<BodyPartTertiaryTint>    _tertiaryTintLookup;
    private ComponentLookup<PersistedDesign>         _persistedDesignLookup;
    private ComponentLookup<CharacterPalette>        _paletteLookup;
    private ComponentLookup<ChangeDesignRequestPayload> _payloadLookup;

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
        _persistedDesignLookup = state.GetComponentLookup<PersistedDesign>(false);
        _paletteLookup         = state.GetComponentLookup<CharacterPalette>(false);
        _payloadLookup         = state.GetComponentLookup<ChangeDesignRequestPayload>(true);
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
        _payloadLookup.Update(ref state);

        // Main-thread ComponentLookup writes below conflict with toolkit presentation jobs reading
        // these same components still in flight from a prior frame — complete the input dependency
        // before writing.
        state.CompleteDependency();

        foreach ((RefRO<UnitDesignRef> unitDesignRef, DynamicBuffer<BodyPart> parts, Entity entity) in
            SystemAPI.Query<RefRO<UnitDesignRef>, DynamicBuffer<BodyPart>>()
                .WithAll<ChangeDesignRequest>()
                .WithEntityAccess())
        {
            Entity designEntity = unitDesignRef.ValueRO.designEntity;
            if (!_persistedDesignLookup.HasComponent(designEntity)
                || !_paletteLookup.HasComponent(designEntity)
                || !_payloadLookup.HasComponent(designEntity))
            {
                SystemAPI.SetComponentEnabled<ChangeDesignRequest>(entity, false);
                continue;
            }

            ChangeDesignRequestPayload changeRequest = _payloadLookup[designEntity];
            PersistedDesign persistedDesign = _persistedDesignLookup[designEntity];
            CharacterPalette palette = _paletteLookup[designEntity];

            FixedList512Bytes<PaletteEntry> paletteChanges = changeRequest.paletteChanges;
            for (int changeIndex = 0; changeIndex < paletteChanges.Length; changeIndex++)
                DesignApplyUtil.SetTag(ref palette.groups, paletteChanges[changeIndex].group, paletteChanges[changeIndex].tag);

            FixedList128Bytes<ShapeOverride> shapeOverrides = changeRequest.shapeOverrides;
            for (int overrideIndex = 0; overrideIndex < shapeOverrides.Length; overrideIndex++)
                DesignApplyUtil.UpsertShape(ref persistedDesign.slots, shapeOverrides[overrideIndex].target, shapeOverrides[overrideIndex].shapeIndex);

            if (changeRequest.alternateColorMode == AlternateColorMode.Enable)
                palette.useAlternateColors = 1;
            else if (changeRequest.alternateColorMode == AlternateColorMode.Disable)
                palette.useAlternateColors = 0;

            _persistedDesignLookup[designEntity] = persistedDesign;
            _paletteLookup[designEntity] = palette;

            DesignApplyUtil.ApplyDesign(
                parts,
                persistedDesign.slots,
                palette,
                ref library.library.Value,
                ref colorLibrary.blob.Value,
                ref _restPoseLookup,
                ref _baseTintLookup,
                ref _secondaryTintLookup,
                ref _tertiaryTintLookup);

            if (SystemAPI.HasBuffer<MergedGroupRef>(entity))
            {
                ComponentLookup<MergedGroupDesignSlot> groupDesignSlotLookup = SystemAPI.GetComponentLookup<MergedGroupDesignSlot>(true);
                DesignApplySystem.ApplyDesignColourToMergedGroups(
                    SystemAPI.GetBuffer<MergedGroupRef>(entity),
                    persistedDesign.slots,
                    palette,
                    ref library.library.Value,
                    ref colorLibrary.blob.Value,
                    ref groupDesignSlotLookup,
                    ref _baseTintLookup,
                    ref _secondaryTintLookup,
                    ref _tertiaryTintLookup);

                BufferLookup<MergedGroupRegionDesignSlot> regionDesignSlotLookup = SystemAPI.GetBufferLookup<MergedGroupRegionDesignSlot>(true);
                ComponentLookup<RegionTintsAProperty> regionTintsALookup = SystemAPI.GetComponentLookup<RegionTintsAProperty>(false);
                ComponentLookup<RegionTintsBProperty> regionTintsBLookup = SystemAPI.GetComponentLookup<RegionTintsBProperty>(false);
                ComponentLookup<RegionTintsCProperty> regionTintsCLookup = SystemAPI.GetComponentLookup<RegionTintsCProperty>(false);
                ComponentLookup<RegionTintsDProperty> regionTintsDLookup = SystemAPI.GetComponentLookup<RegionTintsDProperty>(false);
                DesignApplySystem.ApplyDesignColourToMergedGroupRegions(
                    SystemAPI.GetBuffer<MergedGroupRef>(entity),
                    persistedDesign.slots,
                    palette,
                    ref library.library.Value,
                    ref colorLibrary.blob.Value,
                    ref regionDesignSlotLookup,
                    ref regionTintsALookup,
                    ref regionTintsBLookup,
                    ref regionTintsCLookup,
                    ref regionTintsDLookup);
            }

            SystemAPI.SetComponentEnabled<ChangeDesignRequest>(entity, false);
        }
    }
}
