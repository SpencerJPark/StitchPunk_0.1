// A pick lowers the bar so it stops covering the ground; these say what brings it back.
public enum BuildBarPickState : byte
{
    NotLowered,
    LoweredUntilCursorLeavesTheBar,
    LoweredUntilCursorReturnsToTheBar,
}

// Pure rules behind the build bar (OS-D36), so they can be tested without a panel or a World.
public static class BuildBarRules
{
    public static bool IsCursorInRaiseZone(float cursorHeightPixels, float screenHeightPixels)
    {
        return screenHeightPixels > 0f
            && cursorHeightPixels <= screenHeightPixels * ConstGameData.BuildBar.RAISE_ZONE_SCREEN_HEIGHT01;
    }

    // isCursorWhereBarSits: the cursor is on the strip the raised bar covers, whether or not it is up right now.
    public static BuildBarPickState NextPickState(BuildBarPickState pickState, bool isCursorInRaiseZone, bool isCursorWhereBarSits)
    {
        if (!isCursorInRaiseZone)
            return BuildBarPickState.NotLowered;
        if (pickState == BuildBarPickState.LoweredUntilCursorLeavesTheBar && !isCursorWhereBarSits)
            return BuildBarPickState.LoweredUntilCursorReturnsToTheBar;
        if (pickState == BuildBarPickState.LoweredUntilCursorReturnsToTheBar && isCursorWhereBarSits)
            return BuildBarPickState.NotLowered;
        return pickState;
    }

    public static bool IsRaised(bool isKeyHeld, bool isCursorInRaiseZone, BuildBarPickState pickState)
    {
        return isKeyHeld || (isCursorInRaiseZone && pickState == BuildBarPickState.NotLowered);
    }
}
