#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

public static class TerrainTerraceBrush
{
    private const float MinRadiusMetres = 1f;
    private const float MaxRadiusMetres = 40f;
    private const float PreviewLiftMetres = 0.2f;

    private static readonly Color BrushColor = new Color(1f, 1f, 1f, 0.9f);

    private static float brushRadiusMetres = 6f;
    private static bool isEnabled;
    private static bool hasHover;
    private static Vector3 hoverPoint;

    public static event Action StateChanged;

    public static float BrushRadiusMetres
    {
        get { return brushRadiusMetres; }
        set
        {
            float clamped = Mathf.Clamp(value, MinRadiusMetres, MaxRadiusMetres);
            if (Mathf.Approximately(clamped, brushRadiusMetres)) return;
            brushRadiusMetres = clamped;
            RaiseStateChanged();
        }
    }

    public static bool IsEnabled { get { return isEnabled; } }

    public static string StatusText { get { return "Plateau brush (moving to plateau objects)"; } }

    public static void Enable()
    {
        if (isEnabled) return;
        isEnabled = true;
        SceneView.duringSceneGui -= OnSceneGui;
        SceneView.duringSceneGui += OnSceneGui;
        RaiseStateChanged();
    }

    public static void Disable()
    {
        if (!isEnabled) return;
        isEnabled = false;
        SceneView.duringSceneGui -= OnSceneGui;
        hasHover = false;
        RaiseStateChanged();
    }

    private static void RaiseStateChanged()
    {
        if (StateChanged != null) StateChanged();
    }

    private static void OnSceneGui(SceneView sceneView)
    {
        Event currentEvent = Event.current;
        if (currentEvent == null) return;

        if (currentEvent.type == EventType.Layout)
        {
            HandleUtility.AddDefaultControl(GUIUtility.GetControlID(FocusType.Passive));
        }

        if (currentEvent.type == EventType.Repaint)
        {
            DrawOverlay();
            return;
        }

        if (currentEvent.alt) return;

        if (currentEvent.type == EventType.KeyDown)
        {
            if (currentEvent.keyCode == KeyCode.LeftBracket)
            {
                BrushRadiusMetres = brushRadiusMetres - 1f;
                currentEvent.Use();
            }
            else if (currentEvent.keyCode == KeyCode.RightBracket)
            {
                BrushRadiusMetres = brushRadiusMetres + 1f;
                currentEvent.Use();
            }
            return;
        }

        if (currentEvent.type != EventType.MouseMove) return;

        Vector3 hitPoint;
        bool hitGround = TryGetGroundPoint(currentEvent.mousePosition, out hitPoint);
        hasHover = hitGround;
        if (hitGround) hoverPoint = hitPoint;
        sceneView.Repaint();
    }

    private static bool TryGetGroundPoint(Vector2 mousePosition, out Vector3 groundPoint)
    {
        Ray ray = HandleUtility.GUIPointToWorldRay(mousePosition);
        Plane groundPlane = new Plane(Vector3.up, Vector3.zero);
        float distance;
        if (groundPlane.Raycast(ray, out distance))
        {
            groundPoint = ray.GetPoint(distance);
            return true;
        }
        groundPoint = Vector3.zero;
        return false;
    }

    private static void DrawOverlay()
    {
        if (!hasHover) return;
        Handles.color = BrushColor;
        Handles.DrawWireDisc(hoverPoint + Vector3.up * PreviewLiftMetres, Vector3.up, brushRadiusMetres);
    }
}
#endif
