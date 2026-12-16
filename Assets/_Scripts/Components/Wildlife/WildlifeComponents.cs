using Unity.Entities;
using Unity.Mathematics;

// Root of an animal. WildlifeBehaviourSystem decides and moves; AnimalPoseSystem draws it. Never saved: animals come and go around the player.
public struct Animal : IComponentData
{
    public AnimalKind kind;
    public AnimalActivity activity;
    public int groupId;
    public float3 home;               // the spot it wanders around; a squirrel's tree
    public float3 goal;
    public float3 heading;            // flat unit vector it last moved along
    public float3 swerveHeading;      // birds: where the latest random turn wants to go
    public float activitySecondsLeft;
    public float secondsUntilNextThought;
    public float secondsUntilNextSwerve;
    public float distanceMoved;       // drives the hop and the waddle
    public float height;              // above the ground: in flight or up a tree
    public float speedNow;
    public Entity quarry;             // what a predator is after
    public Entity biteTarget;         // set for one frame when a bite lands; AnimalBiteSystem turns it into damage
    public Entity homeTree;           // squirrels only
    public int lastSeenHealth;
    public Random random;
}

// The drawn card, a child of the animal: one shape of the wildlife set, with the frames AnimalPoseSystem swaps between.
public struct AnimalCard : IComponentData
{
    public float heightMetres;          // of the whole drawing cell; a shape is one unit high
    public float standingHeightMetres;  // of the animal inside it
    public float facing;                // 1 = drawn as painted (facing right), -1 = mirrored, between = turning round. Front and back look the same either way
    public AnimalView view;             // which side of the animal the camera sees
    public AnimalFrameShapes sideShapes;
    public AnimalFrameShapes frontShapes;
    public AnimalFrameShapes awayShapes;
    public AnimalFrameShapes backShapes;
}

// One view's drawings, as shape indices.
public struct AnimalFrameShapes
{
    public int stand;
    public int stepA;      // stretched out
    public int stepB;      // feet gathered under the body
    public int wingsUp;    // the same as the steps for anything without wings
    public int wingsDown;
    public int graze;      // head down; the same as the stand for an animal without that drawing
}

// Singleton from WildlifeAuthoring with its WildlifePrefab buffer. No singleton in the scene = no animals.
public struct WildlifeSpawner : IComponentData
{
    public double nextPassTime;
    public double nextPredatorTime;   // 0 = not scheduled yet
    public int nextGroupId;
    public bool hasFilledOnce;
    public Random random;
}

public struct WildlifePrefab : IBufferElementData
{
    public AnimalKind kind;
    public Entity prefab;
}

// The player's aim assist and lock-on skip this entity. On harmless animals, so a deer never pulls a shot meant for a raider.
public struct AimAssistIgnored : IComponentData { }

// Bullets and thrown things normally have to pass within PROJECTILE_UNIT_HIT_RADIUS_METRES of the root. Added to anything drawn much wider than a person.
public struct ExtraHitRadius : IComponentData { public float metres; }
