using System.Collections.Generic;
using Unity.Entities;

// Main-thread bridge from the order code (SquadCommandManager) to the on-screen readouts: toast text for
// failures and the entity a squad was just ordered to attack. Lives in Utils so both MonoBehaviours and UI see it.
public static class CommandFeedback
{
    private static readonly Queue<string> PendingToastMessages = new Queue<string>();

    public static Entity LastOrderedAttackTarget { get; private set; } = Entity.Null;
    public static float LastOrderedAttackTargetTime { get; private set; } = float.NegativeInfinity;

    public static void Post(string message)
    {
        if (string.IsNullOrEmpty(message)) return;
        PendingToastMessages.Enqueue(message);
    }

    public static bool TryDequeue(out string message)
    {
        if (PendingToastMessages.Count == 0)
        {
            message = null;
            return false;
        }
        message = PendingToastMessages.Dequeue();
        return true;
    }

    public static void MarkOrderedAttackTarget(Entity target, float realtimeSinceStartup)
    {
        LastOrderedAttackTarget = target;
        LastOrderedAttackTargetTime = realtimeSinceStartup;
    }

    // Domain reload can be disabled in this project; statics must not leak between play sessions.
    [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        PendingToastMessages.Clear();
        LastOrderedAttackTarget = Entity.Null;
        LastOrderedAttackTargetTime = float.NegativeInfinity;
    }
}
