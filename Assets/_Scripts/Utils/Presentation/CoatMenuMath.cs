using Unity.Mathematics;

// Pure maths of the coat menu (CoatMenu_System.md), kept free of Unity objects so it tests without a World.
public static class CoatMenuMath
{
    public static float TimeScaleForOpenProgress(float openProgress01)
    {
        if (openProgress01 <= 0f)
        {
            return 1f;
        }
        if (openProgress01 >= 1f)
        {
            return 0f;
        }
        return 1f - math.smoothstep(0f, 1f, math.saturate(openProgress01));
    }

    public static float PurseFullness01(int currency)
    {
        if (currency <= 0)
        {
            return 0f;
        }
        if (currency >= ConstGameData.CameraView.COAT_MENU_CURRENCY_AT_WHICH_PURSE_IS_FULL)
        {
            return 1f;
        }
        float linearFullness01 = (float)currency / ConstGameData.CameraView.COAT_MENU_CURRENCY_AT_WHICH_PURSE_IS_FULL;
        return math.smoothstep(0f, 1f, linearFullness01);
    }

    public static float2 CursorParallaxOffset01(float2 cursorScreenPosition, float2 screenSizePixels)
    {
        if (screenSizePixels.x <= 0f || screenSizePixels.y <= 0f)
        {
            return float2.zero;
        }
        float2 screenCentre = screenSizePixels * 0.5f;
        float2 offsetFromCentre = (cursorScreenPosition - screenCentre) / screenCentre;
        return math.clamp(offsetFromCentre, new float2(-1f, -1f), new float2(1f, 1f));
    }

    public static bool PickRectangleContainsPoint(float2 rectangleMinimum, float2 rectangleMaximum, float2 point)
    {
        return math.all(point >= rectangleMinimum) && math.all(point <= rectangleMaximum);
    }
}
