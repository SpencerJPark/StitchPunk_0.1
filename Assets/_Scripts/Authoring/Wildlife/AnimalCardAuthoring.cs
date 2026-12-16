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

    // In front of the frame's name, as in 'Wolf FrontStand'. The side view has none.
    public const string FrontView = "Front";
    public const string AwayView = "Away";   // from behind at an angle, walking off to the right
    public const string BackView = "Back";

    [Tooltip("First word of this animal's shapes in the set, such as Wolf for 'Wolf Stand'")] public string animalName;
    [Tooltip("Height of the whole drawing cell. It sets the animal's size")] [Min(0.01f)] public float heightMetres = 1f;
    [Tooltip("Height of the standing animal inside its cell. A dead one is turned over about its middle")] [Min(0.01f)] public float standingHeightMetres = 1f;

    [BakingVersion("stitchpunk", 4)]
    public class Baker : Baker<AnimalCardAuthoring>
    {
        public override void Bake(AnimalCardAuthoring authoring)
        {
            ShapeSetRendererAuthoring art = GetComponent<ShapeSetRendererAuthoring>();
            if (art == null) return;

            DependsOn(art.shapeSet);
            if (!TryFindFrames(art.shapeSet, authoring.animalName + " ", out AnimalFrameShapes sideShapes, out string problem))
            {
                Debug.LogError("[AnimalCard] '" + authoring.name + "' will not move. " + problem, authoring);
                return;
            }

            // An animal drawn only from the side shows that side whichever way it walks.
            if (!TryFindFrames(art.shapeSet, authoring.animalName + " " + FrontView, out AnimalFrameShapes frontShapes, out problem)) frontShapes = sideShapes;
            if (!TryFindFrames(art.shapeSet, authoring.animalName + " " + AwayView, out AnimalFrameShapes awayShapes, out problem)) awayShapes = sideShapes;
            if (!TryFindFrames(art.shapeSet, authoring.animalName + " " + BackView, out AnimalFrameShapes backShapes, out problem)) backShapes = sideShapes;

            // NonUniformScale: AnimalPoseSystem draws through PostTransformMatrix.
            Entity entity = GetEntity(TransformUsageFlags.Dynamic | TransformUsageFlags.NonUniformScale);
            AddComponent(entity, new AnimalCard
            {
                heightMetres = authoring.heightMetres,
                standingHeightMetres = authoring.standingHeightMetres,
                facing = 1f,
                view = AnimalView.Side,
                sideShapes = sideShapes,
                frontShapes = frontShapes,
                awayShapes = awayShapes,
                backShapes = backShapes,
            });
        }

        private static bool TryFindFrames(ShapeSetAsset shapeSet, string namesStartWith, out AnimalFrameShapes shapes, out string problem)
        {
            shapes = default;
            if (!ShapeSetValidation.TryResolveShape(shapeSet, namesStartWith + StandFrame, out shapes.stand, out problem)
                || !ShapeSetValidation.TryResolveShape(shapeSet, namesStartWith + StepAFrame, out shapes.stepA, out problem)
                || !ShapeSetValidation.TryResolveShape(shapeSet, namesStartWith + StepBFrame, out shapes.stepB, out problem)) return false;

            // Only a bird has wings, and without a head-down frame AnimalPoseSystem tips the standing one.
            if (!ShapeSetValidation.TryResolveShape(shapeSet, namesStartWith + WingsUpFrame, out shapes.wingsUp, out string _)) shapes.wingsUp = shapes.stepA;
            if (!ShapeSetValidation.TryResolveShape(shapeSet, namesStartWith + WingsDownFrame, out shapes.wingsDown, out string _)) shapes.wingsDown = shapes.stepB;
            if (!ShapeSetValidation.TryResolveShape(shapeSet, namesStartWith + GrazeFrame, out shapes.graze, out string _)) shapes.graze = shapes.stand;
            return true;
        }
    }
}
