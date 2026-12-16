using DotsAnimationToolkit;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Picks the animals' drawn frames, and hops, waddles and topples their cards. VisualBillboardSystem owns the card's rotation, so all of it goes into the post transform.
[UpdateInGroup(typeof(AnimationSystemGroup))]
[BurstCompile]
public partial struct AnimalPoseSystem : ISystem
{
    private ComponentLookup<Animal> animalLookup;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<AnimalCard>();
        state.RequireForUpdate<AnimationToolkitCameraData>();
        animalLookup = state.GetComponentLookup<Animal>(true);
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        float3 cameraForward = SystemAPI.GetSingleton<AnimationToolkitCameraData>().forward;
        float3 flatCameraForward = math.normalizesafe(new float3(cameraForward.x, 0f, cameraForward.z), new float3(0f, 0f, 1f));
        animalLookup.Update(ref state);
        state.Dependency = new PoseAnimalCardJob
        {
            deltaTime = SystemAPI.Time.DeltaTime,
            elapsedSeconds = (float)SystemAPI.Time.ElapsedTime,
            cameraRight = math.cross(math.up(), flatCameraForward),
            flatCameraForward = flatCameraForward,
            animalLookup = animalLookup,
        }.Schedule(state.Dependency);
    }
}

[BurstCompile]
public partial struct PoseAnimalCardJob : IJobEntity
{
    // A squirrel up a tree shares its spot with the trunk card: draw it just in front.
    private const float InFrontOfTrunkMetres = 0.4f;

    public float deltaTime;
    public float elapsedSeconds;
    public float3 cameraRight;
    public float3 flatCameraForward;
    [ReadOnly] public ComponentLookup<Animal> animalLookup;

    private void Execute(Entity entity, ref AnimalCard card, ref ShapeIndexProperty shownShape, ref PostTransformMatrix postTransform, in Parent parent)
    {
        if (!animalLookup.TryGetComponent(parent.Value, out Animal animal)) return;

        bool isInTheAir = animal.kind == AnimalKind.Bird && animal.activity == AnimalActivity.Flying;

        // A climbing or dead animal is turned about inside the picture, which only works from the side.
        card.view = animal.activity == AnimalActivity.Dead || animal.activity == AnimalActivity.UpATree
            ? AnimalView.Side
            : WildlifeRules.ChooseView(animal.heading, cameraRight, flatCameraForward, card.view);
        bool isHeadOn = card.view == AnimalView.Front || card.view == AnimalView.Back;
        AnimalFrameShapes shapes = ShapesSeenFrom(card.view, in card);

        // Swings round like paper on a stick. Straight at the camera or away from it keeps the side it already shows.
        float sideways = math.dot(animal.heading, cameraRight);
        float wantedFacing = !isHeadOn && math.abs(sideways) > 0.15f ? math.sign(sideways) : (card.facing < 0f ? -1f : 1f);
        float turn = ConstGameData.Wildlife.TURN_PER_SECOND * deltaTime;
        card.facing += math.clamp(wantedFacing - card.facing, -turn, turn);

        AnimalTraits traits = ConstGameData.Wildlife.TraitsOf(animal.kind);
        float3 offset = new float3(0f, animal.height, animal.activity == AnimalActivity.UpATree ? -InFrontOfTrunkMetres : 0f);
        float2 stretch = new float2(1f, 1f);
        float tilt = 0f;              // positive = nose up
        float pivotHeight = 0f;
        int shapeIndex = shapes.stand;

        if (animal.activity == AnimalActivity.Dead)
        {
            tilt = math.PI;
            pivotHeight = card.standingHeightMetres * 0.5f;
        }
        else if (isInTheAir)
        {
            float flap = math.sin((elapsedSeconds * ConstGameData.Wildlife.FLAPS_PER_SECOND + entity.Index * 0.37f) * 2f * math.PI);
            shapeIndex = flap > 0f ? shapes.wingsUp : shapes.wingsDown;
            offset.y += ConstGameData.Wildlife.FLAP_BOB_METRES * flap;
        }
        else if (animal.activity == AnimalActivity.UpATree)
        {
            bool isClimbing = animal.height < ConstGameData.Wildlife.SQUIRREL_PERCH_HEIGHT_METRES;
            tilt = isClimbing ? 1.1f : 0f;
            if (isClimbing) shapeIndex = math.frac(animal.height / traits.strideMetres) < 0.5f ? shapes.stepA : shapes.stepB;
        }
        else if (animal.activity == AnimalActivity.WindingUp)
        {
            shapeIndex = shapes.stepB;
            stretch = new float2(1.12f, 0.82f);
            tilt = ConstGameData.Wildlife.RUN_TILT_RADIANS;
            if (!isHeadOn) offset.y += math.sin(tilt) * ConstGameData.Wildlife.CROUCHED_FEET_REACH * card.heightMetres;
        }
        else if (animal.activity == AnimalActivity.Recovering)
        {
            // The lunge: thrown forward at first, then settling.
            float lunge = math.saturate(animal.activitySecondsLeft / ConstGameData.Wildlife.BITE_RECOVER_SECONDS * 3f - 2f);
            if (lunge > 0f) shapeIndex = shapes.stepA;
            if (isHeadOn)
            {
                // Moving toward the camera barely shows, so it grows or shrinks instead.
                stretch *= 1f + (card.view == AnimalView.Front ? lunge : -lunge) * ConstGameData.Wildlife.HEAD_ON_LUNGE_GROWTH;
            }
            else
            {
                offset.x += card.facing * lunge * 0.6f;
                tilt = -lunge * 0.3f;
            }

            // The card tips about its middle, which would push the outstretched front feet into the ground.
            offset.y += -math.sin(tilt) * ConstGameData.Wildlife.LUNGING_FEET_REACH * card.heightMetres;
        }
        else if (animal.speedNow > 0.1f)
        {
            bool isRunning = animal.speedNow > math.lerp(traits.walkSpeed, traits.runSpeed, 0.4f);
            bool isSmall = animal.kind == AnimalKind.Rabbit || animal.kind == AnimalKind.Bird || animal.kind == AnimalKind.Squirrel;
            float hopShare = isRunning ? 1f : isSmall ? 0.5f : 0.15f;
            float hopPhase = animal.distanceMoved / math.max(0.05f, traits.strideMetres) * math.PI;
            float airborne01 = math.abs(math.sin(hopPhase));
            offset.y += airborne01 * traits.hopMetres * hopShare;
            shapeIndex = ChooseStepShape(in shapes, airborne01, isRunning);
            tilt = math.sin(hopPhase * 2f) * (isRunning ? ConstGameData.Wildlife.RUN_TILT_RADIANS : ConstGameData.Wildlife.WALK_TILT_RADIANS);
        }
        else if (animal.activity == AnimalActivity.Resting)
        {
            // Nose down, up, down: grazing for the big ones, pecking for birds.
            float pace = animal.kind == AnimalKind.Bird ? 7f : 1.6f;
            float nibble = math.saturate(math.sin(elapsedSeconds * pace + entity.Index) * 1.6f);
            bool hasGrazeDrawing = shapes.graze != shapes.stand;
            if (hasGrazeDrawing)
            {
                if (nibble > 0.5f) shapeIndex = shapes.graze;
            }
            else if (WildlifeRules.IsPredator(animal.kind))
            {
                tilt = -nibble * ConstGameData.Wildlife.PREDATOR_REST_TILT_RADIANS;
                if (!isHeadOn) offset.y += -math.sin(tilt) * ConstGameData.Wildlife.STANDING_FEET_REACH * card.heightMetres;
            }
            else
            {
                tilt = -nibble * ConstGameData.Wildlife.GRAZE_TILT_RADIANS;
            }
        }

        shownShape.Value = shapeIndex;

        // Tipping the nose down would look like falling over sideways from here: dip instead.
        if (isHeadOn)
        {
            stretch.y *= 1f - math.abs(tilt) * ConstGameData.Wildlife.HEAD_ON_SQUASH_PER_TILT_RADIAN;
            tilt = 0f;
        }

        // Turning round passes through edge-on; a zero width would break the normals.
        float width = card.heightMetres * stretch.x * (math.abs(card.facing) < 0.05f ? 0.05f : card.facing);
        float4x4 pivotAndTilt = float4x4.TRS(offset + new float3(0f, pivotHeight, 0f),
            quaternion.RotateZ(tilt * (card.facing < 0f ? -1f : 1f)), new float3(1f, 1f, 1f));
        // The drawings stand on their own origin, at the bottom of the cell.
        float4x4 cardAbovePivot = float4x4.TRS(new float3(0f, -pivotHeight, 0f), quaternion.identity, new float3(width, card.heightMetres * stretch.y, 1f));
        postTransform.Value = math.mul(pivotAndTilt, cardAbovePivot);
    }

    // Stretched out at the top of a hop, gathered as it lands. A slow animal passes through the standing frame between the two.
    private static int ChooseStepShape(in AnimalFrameShapes shapes, float airborne01, bool isRunning)
    {
        if (isRunning) return airborne01 > ConstGameData.Wildlife.RUN_STRETCHED_ABOVE_01 ? shapes.stepA : shapes.stepB;
        if (airborne01 > ConstGameData.Wildlife.WALK_STRETCHED_ABOVE_01) return shapes.stepA;
        return airborne01 < ConstGameData.Wildlife.WALK_GATHERED_BELOW_01 ? shapes.stepB : shapes.stand;
    }

    private static AnimalFrameShapes ShapesSeenFrom(AnimalView view, in AnimalCard card)
    {
        switch (view)
        {
            case AnimalView.Front: return card.frontShapes;
            case AnimalView.Away: return card.awayShapes;
            case AnimalView.Back: return card.backShapes;
            default: return card.sideShapes;
        }
    }
}
