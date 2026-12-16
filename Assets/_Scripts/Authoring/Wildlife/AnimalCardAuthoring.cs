using DotsAnimationToolkit.Authoring;
using Unity.Entities;
using UnityEngine;

// On the card under an AnimalAuthoring root, next to VisualBillboardAuthoring and the shape set renderer. The drawings face right. WildlifeArtBuilder fills it in.
[RequireComponent(typeof(ShapeSetRendererAuthoring))]
public class AnimalCardAuthoring : MonoBehaviour
{
    public const string StandFrame = "Stand";
    public const string StepAFrame = "StepA";
    public const string StepBFrame = "StepB";
    public const string WingsUpFrame = "WingsUp";
    public const string WingsDownFrame = "WingsDown";
    public const string GrazeFrame = "Graze";

    [Tooltip("First word of this animal's shapes in the set, such as Wolf for 'Wolf Stand'")] public string animalName;
    [Tooltip("Height of the whole drawing cell. It sets the animal's size")] [Min(0.01f)] public float heightMetres = 1f;
    [Tooltip("Height of the standing animal inside its cell. A dead one is turned over about its middle")] [Min(0.01f)] public float standingHeightMetres = 1f;

    [BakingVersion("stitchpunk", 3)]
    public class Baker : Baker<AnimalCardAuthoring>
    {
        public override void Bake(AnimalCardAuthoring authoring)
        {
            ShapeSetRendererAuthoring art = GetComponent<ShapeSetRendererAuthoring>();
            if (art == null) return;

            DependsOn(art.shapeSet);
            if (!ShapeSetValidation.TryResolveShape(art.shapeSet, authoring.animalName + " " + StandFrame, out int standShapeIndex, out string problem)
                || !ShapeSetValidation.TryResolveShape(art.shapeSet, authoring.animalName + " " + StepAFrame, out int stepAShapeIndex, out problem)
                || !ShapeSetValidation.TryResolveShape(art.shapeSet, authoring.animalName + " " + StepBFrame, out int stepBShapeIndex, out problem))
            {
                Debug.LogError("[AnimalCard] '" + authoring.name + "' will not move. " + problem, authoring);
                return;
            }

            // Only a bird has wings.
            if (!ShapeSetValidation.TryResolveShape(art.shapeSet, authoring.animalName + " " + WingsUpFrame, out int wingsUpShapeIndex, out problem)) wingsUpShapeIndex = stepAShapeIndex;
            if (!ShapeSetValidation.TryResolveShape(art.shapeSet, authoring.animalName + " " + WingsDownFrame, out int wingsDownShapeIndex, out problem)) wingsDownShapeIndex = stepBShapeIndex;

            // Without a head-down frame AnimalPoseSystem tips the standing one.
            if (!ShapeSetValidation.TryResolveShape(art.shapeSet, authoring.animalName + " " + GrazeFrame, out int grazeShapeIndex, out problem)) grazeShapeIndex = standShapeIndex;

            // NonUniformScale: AnimalPoseSystem draws through PostTransformMatrix.
            Entity entity = GetEntity(TransformUsageFlags.Dynamic | TransformUsageFlags.NonUniformScale);
            AddComponent(entity, new AnimalCard
            {
                heightMetres = authoring.heightMetres,
                standingHeightMetres = authoring.standingHeightMetres,
                facing = 1f,
                standShapeIndex = standShapeIndex,
                stepAShapeIndex = stepAShapeIndex,
                stepBShapeIndex = stepBShapeIndex,
                wingsUpShapeIndex = wingsUpShapeIndex,
                wingsDownShapeIndex = wingsDownShapeIndex,
                grazeShapeIndex = grazeShapeIndex,
            });
        }
    }
}
