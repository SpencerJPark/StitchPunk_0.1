using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using Unity.Entities;
using UnityEngine;

public class BuildGhostPresenter : MonoBehaviour
{
    [SerializeField] private BuildingLibrarySO buildingLibrary;
    [SerializeField] private Color validColor = new Color(0.3f, 1f, 0.4f, 0.5f);
    [SerializeField] private Color invalidColor = new Color(1f, 0.3f, 0.3f, 0.5f);

    private static readonly int BaseColorPropertyId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorPropertyId = Shader.PropertyToID("_Color");
    private static readonly int SecondColorPropertyId = Shader.PropertyToID("_SecondaryColor");
    private static readonly int ThirdColorPropertyId = Shader.PropertyToID("_TertiaryColor");
    private static readonly int ShapeIndexPropertyId = Shader.PropertyToID("_ShapeIndex");
    private static readonly int ShapeBlendTargetPropertyId = Shader.PropertyToID("_ShapeIndexB");

    private readonly Dictionary<int, GameObject> ghostInstancesByDefinitionIndex = new Dictionary<int, GameObject>();
    private readonly List<Renderer> rendererScratch = new List<Renderer>();
    private EntityQuery playerQuery;
    private World queryWorld;
    private MaterialPropertyBlock propertyBlock;
    private GameObject shownGhost;
    private bool lastWasValid;
    private bool tintApplied;

    private void LateUpdate()
    {
        World world = World.DefaultGameObjectInjectionWorld;
        if (buildingLibrary == null || world == null || !world.IsCreated)
        {
            HideShownGhost();
            return;
        }

        if (queryWorld != world)
        {
            queryWorld = world;
            playerQuery = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<Player>());
        }

        if (playerQuery.IsEmptyIgnoreFilter)
        {
            HideShownGhost();
            return;
        }

        EntityManager entityManager = world.EntityManager;
        Entity playerEntity = playerQuery.GetSingletonEntity();
        if (!entityManager.HasComponent<PlayerBuildMode>(playerEntity)
            || !entityManager.IsComponentEnabled<PlayerBuildMode>(playerEntity)
            || !entityManager.HasComponent<BuildPreview>(playerEntity))
        {
            HideShownGhost();
            return;
        }

        BuildPreview preview = entityManager.GetComponentData<BuildPreview>(playerEntity);
        GameObject ghost = preview.hasPreview ? GetOrCreateGhost(preview.definitionIndex) : null;
        if (ghost == null)
        {
            HideShownGhost();
            return;
        }

        if (shownGhost != ghost)
        {
            HideShownGhost();
            shownGhost = ghost;
            tintApplied = false;
            ghost.SetActive(true);
        }

        ghost.transform.SetPositionAndRotation(
            new Vector3(preview.ghostPosition.x, preview.ghostPosition.y, preview.ghostPosition.z),
            new Quaternion(preview.ghostRotation.value.x, preview.ghostRotation.value.y, preview.ghostRotation.value.z, preview.ghostRotation.value.w));

        if (tintApplied && lastWasValid == preview.isValid)
            return;

        if (propertyBlock == null)
            propertyBlock = new MaterialPropertyBlock();

        Color tint = preview.isValid ? validColor : invalidColor;
        ghost.GetComponentsInChildren(true, rendererScratch);
        for (int index = 0; index < rendererScratch.Count; index++)
        {
            ApplyTint(rendererScratch[index], tint);
        }

        lastWasValid = preview.isValid;
        tintApplied = true;
    }

    private void ApplyTint(Renderer ghostRenderer, Color tint)
    {
        // Read back first: a shape set ghost keeps its shape in the same block.
        ghostRenderer.GetPropertyBlock(propertyBlock);
        if (ghostRenderer.sharedMaterial != null && ghostRenderer.sharedMaterial.HasProperty(ShapeIndexPropertyId))
        {
            // The set's shader clips on alpha, so a see-through tint would erase the ghost.
            tint.a = 1f;
            propertyBlock.SetColor(SecondColorPropertyId, Color.Lerp(tint, Color.white, 0.35f));
            propertyBlock.SetColor(ThirdColorPropertyId, Color.Lerp(tint, Color.black, 0.35f));
        }

        propertyBlock.SetColor(BaseColorPropertyId, tint);
        propertyBlock.SetColor(ColorPropertyId, tint);
        ghostRenderer.SetPropertyBlock(propertyBlock);
    }

    private GameObject GetOrCreateGhost(int definitionIndex)
    {
        BuildingDefinitionSO[] definitions = buildingLibrary.definitions;
        if (definitions == null || definitionIndex < 0 || definitionIndex >= definitions.Length)
            return null;

        GameObject ghost;
        if (ghostInstancesByDefinitionIndex.TryGetValue(definitionIndex, out ghost))
            return ghost;

        BuildingDefinitionSO definition = definitions[definitionIndex];
        if (definition == null)
            return null;

        ghost = BuildGhostFromShapeSet(definition.prefab);
        if (ghost == null)
        {
            if (definition.ghost == null)
                return null;

            ghost = Instantiate(definition.ghost);
        }

        ghost.SetActive(false);
        // Ghosts must never block placement rays, units or physics.
        Collider[] colliders = ghost.GetComponentsInChildren<Collider>(true);
        for (int index = 0; index < colliders.Length; index++)
        {
            colliders[index].enabled = false;
        }

        ghostInstancesByDefinitionIndex[definitionIndex] = ghost;
        return ghost;
    }

    // Draws the building's own shape, so the ghost can never look different from what gets placed. Null when the prefab has none.
    private static GameObject BuildGhostFromShapeSet(GameObject buildingPrefab)
    {
        if (buildingPrefab == null)
            return null;

        ShapeSetRendererAuthoring[] shapeRenderers = buildingPrefab.GetComponentsInChildren<ShapeSetRendererAuthoring>(true);
        if (shapeRenderers.Length == 0)
            return null;

        GameObject ghost = new GameObject(buildingPrefab.name + " Ghost");
        Matrix4x4 worldToPrefab = buildingPrefab.transform.worldToLocalMatrix;
        MaterialPropertyBlock shapeBlock = new MaterialPropertyBlock();
        for (int index = 0; index < shapeRenderers.Length; index++)
        {
            ShapeSetRendererAuthoring shapeRenderer = shapeRenderers[index];
            if (!ShapeSetValidation.TryResolveShape(shapeRenderer.shapeSet, shapeRenderer.shapeName, out int shapeIndex, out string problem))
            {
                Debug.LogError("[BuildGhost] '" + buildingPrefab.name + "' has no ghost. " + problem, buildingPrefab);
                continue;
            }

            GameObject art = new GameObject(shapeRenderer.name);
            art.transform.SetParent(ghost.transform, false);
            Matrix4x4 artToPrefab = worldToPrefab * shapeRenderer.transform.localToWorldMatrix;
            art.transform.localPosition = artToPrefab.GetPosition();
            art.transform.localRotation = artToPrefab.rotation;
            art.transform.localScale = artToPrefab.lossyScale;
            art.AddComponent<MeshFilter>().sharedMesh = shapeRenderer.shapeSet.templateMesh;
            MeshRenderer artRenderer = art.AddComponent<MeshRenderer>();
            artRenderer.sharedMaterial = shapeRenderer.shapeSet.material;
            shapeBlock.SetFloat(ShapeIndexPropertyId, shapeIndex);
            shapeBlock.SetFloat(ShapeBlendTargetPropertyId, shapeIndex);
            artRenderer.SetPropertyBlock(shapeBlock);
        }

        return ghost;
    }

    private void HideShownGhost()
    {
        if (shownGhost != null)
            shownGhost.SetActive(false);

        shownGhost = null;
        tintApplied = false;
    }

    private void OnDestroy()
    {
        foreach (KeyValuePair<int, GameObject> entry in ghostInstancesByDefinitionIndex)
        {
            if (entry.Value != null)
                Destroy(entry.Value);
        }

        ghostInstancesByDefinitionIndex.Clear();
    }
}
