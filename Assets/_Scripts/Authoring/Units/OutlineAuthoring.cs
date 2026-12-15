using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

public class OutlineAuthoring : MonoBehaviour
{
    public bool outlined = false;

    [BakingVersion("stitchpunk", 2)]
    public class Baker : Baker<OutlineAuthoring>
    {
        public override void Bake(OutlineAuthoring authoring)
        {
            Entity entity = GetEntity(TransformUsageFlags.Dynamic);
            
            AddComponent(entity, new Outline
            {
                outlineColor = new float4(
                    ConstGameData.Outlines.UNIT_SPRITE_OUTLINE_COLOUR.r,
                    ConstGameData.Outlines.UNIT_SPRITE_OUTLINE_COLOUR.g,
                    ConstGameData.Outlines.UNIT_SPRITE_OUTLINE_COLOUR.b,
                    ConstGameData.Outlines.UNIT_SPRITE_OUTLINE_COLOUR.a),
                outlineWidth = ConstGameData.Outlines.UNIT_SPRITE_OUTLINE_WIDTH,
            });
            SetComponentEnabled<Outline>(entity, authoring.outlined);
        }
    }
}


