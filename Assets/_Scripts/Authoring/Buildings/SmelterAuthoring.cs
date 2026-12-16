using DotsAnimationToolkit.Authoring;
using Unity.Entities;
using UnityEngine;

// Pair with ResourceNodeAuthoring (ScrapMetal, amount 0) on the same object; that one bakes ResourceNode and PlayerInteractable.
[RequireComponent(typeof(ResourceNodeAuthoring))]
public class SmelterAuthoring : MonoBehaviour
{
    [Tooltip("Fire colour while it is not smelting. While it smelts, the fire has the art's third colour")]
    public Color coldFireColour = new Color32(58, 46, 44, 255);

    [BakingVersion("stitchpunk", 3)]
    public class Baker : Baker<SmelterAuthoring>
    {
        public override void Bake(SmelterAuthoring authoring)
        {
            Entity entity = GetEntity(TransformUsageFlags.Dynamic);
            AddComponent(entity, new Smelter());
            AddComponent<KeepWhenEmptied>(entity);
            AddComponent(entity, new LoopingSound { type = SoundType.FireCrackle, volumeMul = 1f, pitchMul = 1f });
            SetComponentEnabled<LoopingSound>(entity, false);

            ShapeSetRendererAuthoring art = GetComponentInChildren<ShapeSetRendererAuthoring>();
            if (art == null || !art.ownColours) return;

            AddComponent(entity, new SmelterArt
            {
                artEntity = GetEntity(art, TransformUsageFlags.Renderable),
                litFireColour = (Vector4)art.thirdColour.linear,
                coldFireColour = (Vector4)authoring.coldFireColour.linear,
            });
        }
    }
}
