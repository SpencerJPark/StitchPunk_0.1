using Unity.Entities;
using Unity.Mathematics;

// Camp electricity (CampPower_System.md). Rates are electricity a minute; the ledgers hold whole units.

// Anything a wire can go to. The grid fields are written by PowerGridSystem every frame.
public struct PowerNode : IComponentData
{
    public float3 wireAttachOffset;
    public float pickRadiusMetres;
    public int wireCount;
    public int gridNumber;          // same number = joined by wires. Meaningless while wireCount is 0
    public float gridMakesPerMinute;
    public float gridWantsPerMinute;
}

// An entity per wire. PowerGridSystem removes it when either end is gone or the caravan drives off.
public struct PowerWire : IComponentData
{
    public Entity firstNode;
    public Entity secondNode;
}

public struct PowerGenerator : IComponentData
{
    public GeneratorKind kind;
    public float currentPerMinute;
}

// On a generator that burns wood. The assigned zombie's load is kept here, so it can go back if the zombie dies or gets another order.
public struct GeneratorFuel : IComponentData
{
    public int woodInHopper;
    public float burnSecondsLeft;   // of the piece on the fire
    public bool isSwitchedOff;
    public Entity worker;
    public int woodWithWorker;
}

public struct PowerConsumer : IComponentData
{
    public PowerUse use;
    public bool wantsPower;         // written by whatever does the work, so an idle building draws nothing
    public bool isPowered;
}

// Beside a ledger with an Electricity row: the caravan and the batteries.
public struct PowerStorage : IComponentData
{
    public bool onlyTakes;          // the caravan: it charges but never feeds the camp
    public float partialCharge;     // what does not make a whole unit yet
}

// Beside a CampStore for bodies.
public struct BodyCooler : IComponentData
{
    public float warmSeconds;
}

// On a generator with a wheel or blades. Turns the part about its own z axis by how much electricity is being made.
public struct GeneratorSpin : IComponentData
{
    public Entity turningPart;
    public float fullPerMinute;
}
