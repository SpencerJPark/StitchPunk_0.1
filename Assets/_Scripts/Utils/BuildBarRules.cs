// Pure rules behind the build bar (OS-D36), so they can be tested without a panel or a World.
public static class BuildBarRules
{
    public static bool IsCursorInRaiseZone(float cursorHeightPixels, float screenHeightPixels)
    {
        return screenHeightPixels > 0f
            && cursorHeightPixels <= screenHeightPixels * ConstGameData.BuildBar.RAISE_ZONE_SCREEN_HEIGHT01;
    }

    // A pick lowers the bar so it stops covering the ground; it stays down until the cursor has left the raise zone once.
    public static bool StaysLoweredAfterPick(bool wasLoweredByPick, bool isCursorInRaiseZone)
    {
        return wasLoweredByPick && isCursorInRaiseZone;
    }

    public static bool IsRaised(bool isKeyHeld, bool isCursorInRaiseZone, bool isLoweredByPick)
    {
        return isKeyHeld || (isCursorInRaiseZone && !isLoweredByPick);
    }
}
