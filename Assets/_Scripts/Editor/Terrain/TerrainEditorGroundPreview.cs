#if UNITY_EDITOR
using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using Unity.Scenes;
using Unity.Transforms;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using SceneGuid = Unity.Entities.Hash128;

// SeamlessEditor SE1: the Scene view never goes white. Each tile and strategic chunk's real ground (the meshes from its
// _Data.asset, with the materials and matrices Entities Graphics draws them with) is recorded once it loads, held across
// domain reloads and Play round trips by TerrainEditorGroundKeepAlive, and drawn here until that scene is loaded again.
[InitializeOnLoad]
public static class TerrainEditorGroundPreview
{
    const string ENABLED_PREF = "TerrainEditor.KeepGroundAcrossReloads";
    const string MENU_PATH = "Stitch Punk/Terrain/Dev/Keep Ground Across Reloads";
    const string TILE_SUBSCENE_PREFIX = "Tile_";
    const string STRATEGIC_SUBSCENE_PREFIX = "Strategic_";
    const string GROUND_DATA_ASSET_SUFFIX = "_Data.asset";

    static TerrainEditorGroundKeepAlive keepAlive;
    static readonly HashSet<uint4> scenesRecordedThisDomain = new HashSet<uint4>();
    static readonly HashSet<uint4> scenesOpenForEditing = new HashSet<uint4>();
    static readonly List<int> sectionIndices = new List<int>();

    static TerrainEditorGroundPreview()
    {
        RenderPipelineManager.beginCameraRendering += DrawGroundNotLoadedByEntities;
        // An idle Scene view only renders when something asks, so the held ground would wait for the first mouse move.
        EditorApplication.delayCall += SceneView.RepaintAll;
    }

    static bool IsEnabled => EditorPrefs.GetBool(ENABLED_PREF, true);

    [MenuItem(MENU_PATH)]
    static void ToggleEnabled()
    {
        bool nowEnabled = !IsEnabled;
        EditorPrefs.SetBool(ENABLED_PREF, nowEnabled);
        if (!nowEnabled) ForgetAllGround();
    }

    [MenuItem(MENU_PATH, true)]
    static bool ToggleEnabledValidate()
    {
        Menu.SetChecked(MENU_PATH, IsEnabled);
        return true;
    }

    static TerrainEditorGroundKeepAlive FindKeepAlive(bool createIfMissing)
    {
        if (keepAlive != null) return keepAlive;
        TerrainEditorGroundKeepAlive[] survivors = Resources.FindObjectsOfTypeAll<TerrainEditorGroundKeepAlive>();
        if (survivors.Length > 0)
        {
            keepAlive = survivors[0];
            return keepAlive;
        }
        if (!createIfMissing) return null;
        keepAlive = ScriptableObject.CreateInstance<TerrainEditorGroundKeepAlive>();
        keepAlive.name = "TerrainEditorGroundKeepAlive";
        keepAlive.hideFlags = HideFlags.HideAndDontSave;
        return keepAlive;
    }

    static void ForgetAllGround()
    {
        TerrainEditorGroundKeepAlive holder = FindKeepAlive(false);
        if (holder != null) Object.DestroyImmediate(holder);
        keepAlive = null;
        scenesRecordedThisDomain.Clear();
    }

    // Called from TerrainClosedTilePreview's poll with every SubScene of the open scenes.
    public static void SyncWithOpenScenes(World world, List<SubScene> subScenesOfOpenScenes)
    {
        if (!IsEnabled) return;
        TerrainEditorGroundKeepAlive holder = FindKeepAlive(true);
        // A world scene that was closed lets its ground go, so switching worlds does not hold two worlds of meshes.
        holder.scenes.RemoveAll((TerrainEditorGroundKeepAlive.SceneGround ground) => !IsSceneLoadedInEditor(ground.ownerScenePath));

        scenesOpenForEditing.Clear();
        foreach (SubScene subScene in subScenesOfOpenScenes)
        {
            if (!IsGroundSubScene(subScene) || !subScene.SceneGUID.IsValid) continue;
            uint4 sceneGuidValue = subScene.SceneGUID.Value;
            if (subScene.EditingScene.isLoaded)
            {
                scenesOpenForEditing.Add(sceneGuidValue);
                continue;
            }
            Entity sceneEntity = SceneSystem.GetSceneEntity(world.Unmanaged, subScene.SceneGUID);
            bool loadedByEntities = sceneEntity != Entity.Null && SceneSystem.IsSceneLoaded(world.Unmanaged, sceneEntity);
            // Re-recorded on every fresh load, so a rebuilt tile's new meshes replace the old record.
            if (!loadedByEntities)
            {
                scenesRecordedThisDomain.Remove(sceneGuidValue);
                continue;
            }
            if (scenesRecordedThisDomain.Contains(sceneGuidValue)) continue;
            RecordGround(world, subScene, sceneEntity, holder);
            scenesRecordedThisDomain.Add(sceneGuidValue);
        }
    }

    // Tiles the preview draws count as drawn for the residency texture, so the strategic stand-in does not fill them too.
    public static void AddTilesThePreviewDraws(List<(SceneGuid sceneGuid, Vector2Int coordinate)> wantedTiles, HashSet<Vector2Int> drawnTileCoordinates)
    {
        TerrainEditorGroundKeepAlive holder = IsEnabled ? FindKeepAlive(false) : null;
        if (holder == null || holder.scenes.Count == 0) return;
        foreach ((SceneGuid sceneGuid, Vector2Int coordinate) wantedTile in wantedTiles)
        {
            if (drawnTileCoordinates.Contains(wantedTile.coordinate)) continue;
            TerrainEditorGroundKeepAlive.SceneGround ground = FindGround(holder, wantedTile.sceneGuid.Value);
            if (ground != null && ground.parts.Count > 0 && IsSceneLoadedInEditor(ground.ownerScenePath)) drawnTileCoordinates.Add(wantedTile.coordinate);
        }
    }

    static TerrainEditorGroundKeepAlive.SceneGround FindGround(TerrainEditorGroundKeepAlive holder, uint4 sceneGuidValue)
    {
        foreach (TerrainEditorGroundKeepAlive.SceneGround ground in holder.scenes)
            if (math.all(ground.sceneGuidValue == sceneGuidValue)) return ground;
        return null;
    }

    static bool IsGroundSubScene(SubScene subScene)
    {
        return subScene.name.StartsWith(TILE_SUBSCENE_PREFIX) || subScene.name.StartsWith(STRATEGIC_SUBSCENE_PREFIX);
    }

    static bool IsSceneLoadedInEditor(string scenePath)
    {
        return !string.IsNullOrEmpty(scenePath) && SceneManager.GetSceneByPath(scenePath).isLoaded;
    }

    static void RecordGround(World world, SubScene subScene, Entity sceneEntity, TerrainEditorGroundKeepAlive holder)
    {
        EntityManager entityManager = world.EntityManager;
        if (!entityManager.HasBuffer<ResolvedSectionEntity>(sceneEntity)) return;

        sectionIndices.Clear();
        DynamicBuffer<ResolvedSectionEntity> resolvedSections = entityManager.GetBuffer<ResolvedSectionEntity>(sceneEntity, true);
        for (int sectionIndex = 0; sectionIndex < resolvedSections.Length; sectionIndex++)
        {
            Entity sectionEntity = resolvedSections[sectionIndex].SectionEntity;
            if (entityManager.HasComponent<SceneSectionData>(sectionEntity))
                sectionIndices.Add(entityManager.GetComponentData<SceneSectionData>(sectionEntity).SubSectionIndex);
        }

        TerrainEditorGroundKeepAlive.SceneGround ground = new TerrainEditorGroundKeepAlive.SceneGround
        {
            sceneGuidValue = subScene.SceneGUID.Value,
            ownerScenePath = subScene.gameObject.scene.path,
        };
        using (EntityQuery renderedEntities = new EntityQueryBuilder(Allocator.Temp)
                   .WithAll<MaterialMeshInfo, RenderMeshArray, LocalToWorld, SceneSection>()
                   .Build(entityManager))
        {
            foreach (int sectionIndex in sectionIndices)
            {
                renderedEntities.SetSharedComponentFilter(new SceneSection { SceneGUID = subScene.SceneGUID, Section = sectionIndex });
                NativeArray<Entity> sectionEntities = renderedEntities.ToEntityArray(Allocator.Temp);
                foreach (Entity renderedEntity in sectionEntities)
                {
                    RenderMeshArray renderMeshArray = entityManager.GetSharedComponentManaged<RenderMeshArray>(renderedEntity);
                    MaterialMeshInfo materialMeshInfo = entityManager.GetComponentData<MaterialMeshInfo>(renderedEntity);
                    Matrix4x4 localToWorld = entityManager.GetComponentData<LocalToWorld>(renderedEntity).Value;
                    AppendGroundParts(renderMeshArray, materialMeshInfo, localToWorld, ground.parts);
                }
                sectionEntities.Dispose();
            }
        }

        TerrainEditorGroundKeepAlive.SceneGround previous = FindGround(holder, ground.sceneGuidValue);
        if (previous != null) holder.scenes.Remove(previous);
        holder.scenes.Add(ground);
    }

    static void AppendGroundParts(RenderMeshArray renderMeshArray, MaterialMeshInfo materialMeshInfo, Matrix4x4 localToWorld, List<TerrainEditorGroundKeepAlive.GroundPart> parts)
    {
        if (!materialMeshInfo.HasMaterialMeshIndexRange)
        {
            AppendIfGround(renderMeshArray.GetMesh(materialMeshInfo), renderMeshArray.GetMaterial(materialMeshInfo), materialMeshInfo.SubMesh, localToWorld, parts);
            return;
        }
        RangeInt materialMeshRange = materialMeshInfo.MaterialMeshIndexRange;
        for (int rangeIndex = materialMeshRange.start; rangeIndex < materialMeshRange.end; rangeIndex++)
        {
            MaterialMeshIndex materialMeshIndex = renderMeshArray.MaterialMeshIndices[rangeIndex];
            AppendIfGround(
                renderMeshArray.MeshReferences[materialMeshIndex.MeshIndex].Value,
                renderMeshArray.MaterialReferences[materialMeshIndex.MaterialIndex].Value,
                materialMeshIndex.SubMeshIndex, localToWorld, parts);
        }
    }

    // Ground, cliff walls, water and stand-in chunks are sub-assets of a tile's or chunk's _Data.asset. Props and trees come
    // from prefabs and stay out (SE-D2): they arrive with the Entities tile a few seconds later.
    static void AppendIfGround(Mesh mesh, Material material, int subMeshIndex, Matrix4x4 localToWorld, List<TerrainEditorGroundKeepAlive.GroundPart> parts)
    {
        if (mesh == null || material == null) return;
        if (!AssetDatabase.GetAssetPath(mesh).EndsWith(GROUND_DATA_ASSET_SUFFIX)) return;
        parts.Add(new TerrainEditorGroundKeepAlive.GroundPart
        {
            mesh = mesh,
            material = material,
            subMeshIndex = subMeshIndex,
            localToWorld = localToWorld,
        });
    }

    static void DrawGroundNotLoadedByEntities(ScriptableRenderContext renderContext, Camera renderingCamera)
    {
        if (renderingCamera.cameraType != CameraType.SceneView && renderingCamera.cameraType != CameraType.Game) return;
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (renderingCamera.cameraType == CameraType.SceneView) TerrainLoadTimer.RecordFirstSceneViewFrame();
        if (!IsEnabled) return;
        TerrainEditorGroundKeepAlive holder = FindKeepAlive(false);
        if (holder == null || holder.scenes.Count == 0) return;

        // No world (mid reload, or before the edit world exists): nothing is loaded by Entities, so draw everything recorded.
        World world = World.DefaultGameObjectInjectionWorld;
        bool worldCanLoadScenes = world != null && world.IsCreated && world.GetExistingSystem<SceneSystem>() != SystemHandle.Null;
        bool drewAnyGround = false;
        foreach (TerrainEditorGroundKeepAlive.SceneGround ground in holder.scenes)
        {
            if (scenesOpenForEditing.Contains(ground.sceneGuidValue) || !IsSceneLoadedInEditor(ground.ownerScenePath)) continue;
            if (worldCanLoadScenes)
            {
                Entity sceneEntity = SceneSystem.GetSceneEntity(world.Unmanaged, new SceneGuid(ground.sceneGuidValue));
                if (sceneEntity != Entity.Null && SceneSystem.IsSceneLoaded(world.Unmanaged, sceneEntity)) continue;
            }
            foreach (TerrainEditorGroundKeepAlive.GroundPart part in ground.parts)
            {
                if (part.mesh == null || part.material == null) continue;
                RenderParams renderParams = new RenderParams(part.material)
                {
                    camera = renderingCamera,
                    shadowCastingMode = ShadowCastingMode.On,
                    receiveShadows = true,
                };
                Graphics.RenderMesh(renderParams, part.mesh, part.subMeshIndex, part.localToWorld);
                drewAnyGround = true;
            }
        }
        if (drewAnyGround) TerrainLoadTimer.RecordGroundPreviewDrawn();
    }
}
#endif
