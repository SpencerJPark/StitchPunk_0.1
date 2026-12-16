// Animals that live in the world outside the game loop (Wildlife_System.md). Append only: prefabs serialize the number.
public enum AnimalKind : byte { Bird, Rabbit, Squirrel, Deer, Wolf, Bear }

public enum AnimalActivity : byte
{
    Resting,      // grazing, pecking, sitting
    Wandering,
    Watching,     // something is near but not too near: stand still and look. For a bear this is the warning before it charges.
    Fleeing,
    Flying,       // birds only
    UpATree,      // squirrels only
    Stalking,     // wolves circling
    Charging,
    WindingUp,    // the tell before a bite
    Recovering,
    Dead,
}

// Which side of an animal the camera sees, in the order it turns from facing the camera to facing away (WildlifeRules.ChooseView compares them).
public enum AnimalView : byte { Front, Side, Away, Back }
