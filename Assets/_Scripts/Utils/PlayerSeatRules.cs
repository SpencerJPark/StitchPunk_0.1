// Pure command-seat input rules, kept out of PlayerInputManager so they can be tested (OS-D17).
public static class PlayerSeatRules
{
    // E mounts the seat and E leaves it. The press that mounted is still held when the ControlUnits map
    // turns on, so the seat stays deaf to E until the key has been seen released once since mounting.
    public static bool IsLeaveKeyArmed(bool wasArmed, bool leaveKeyHeldNow)
    {
        return wasArmed || !leaveKeyHeldNow;
    }

    public static bool ShouldLeaveSeat(bool leaveKeyArmed, bool leaveKeyPressedThisFrame)
    {
        return leaveKeyArmed && leaveKeyPressedThisFrame;
    }
}
