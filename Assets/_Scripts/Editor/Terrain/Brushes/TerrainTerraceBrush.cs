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

    private static readonly Color RaiseStrokeColor = new Color(0.55f, 0.85f, 0.45f, 0.22f);
    private static readonly Color CarveStrokeColor = new Color(0.95f, 0.45f, 0.35f, 0.22f);
    public const float MinHeightMetres = -12f;
    public const float MaxHeightMetres = 12f;
    private const float HeightKeyStepMetres = 0.5f;
    private const string RockCliffStylePath = "Assets/ScriptableObjects/Terrain/CliffStyles/CliffStyle_Rock.asset";

    private static float brushRadiusMetres = 6f;
    private static float plateauHeightMetres = 6f;
    private static readonly System.Collections.Generic.List<Vector2> strokeDabs = new System.Collections.Generic.List<Vector2>();
    private static bool isStroking;
    private static bool strokeCarves;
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

    // Measured from the sculpted ground, whatever the stroke passes over. Negative digs a pit.
    public static float PlateauHeightMetres
    {
        get { return plateauHeightMetres; }
        set
        {
            float clamped = Mathf.Clamp(value, MinHeightMetres, MaxHeightMetres);
            if (Mathf.Approximately(clamped, plateauHeightMetres)) return;
            plateauHeightMetres = clamped;
            RaiseStateChanged();
        }
    }

    public static bool IsEnabled { get { return isEnabled; } }

    public static string StatusText
    {
        get
        {
            string heightText = plateauHeightMetres < 0f ? (-plateauHeightMetres).ToString("0.#") + " m deep" : plateauHeightMetres.ToString("0.#") + " m high";
            return "Plateau brush: " + heightText + ", " + brushRadiusMetres.ToString("0.#") + " m wide";
        }
    }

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
        isStroking = false;
        strokeDabs.Clear();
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
        if (!TerrainEditorVisibility.ToolsLive) return;

        int controlId = GUIUtility.GetControlID(FocusType.Passive);
        if (currentEvent.type == EventType.Layout)
        {
            HandleUtility.AddDefaultControl(controlId);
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
            else if (SelectedEditablePlateau() != null)
            {
                if (currentEvent.keyCode == KeyCode.Delete || currentEvent.keyCode == KeyCode.Backspace)
                {
                    TerrainPlateauBrushCommands.DeletePlateauAndItsStack(SelectedEditablePlateau());
                    currentEvent.Use();
                }
                else if (currentEvent.keyCode == KeyCode.PageUp || currentEvent.keyCode == KeyCode.PageDown)
                {
                    TerrainPlateauBrushCommands.ChangeHeight(SelectedEditablePlateau(), currentEvent.keyCode == KeyCode.PageUp ? HeightKeyStepMetres : -HeightKeyStepMetres);
                    currentEvent.Use();
                }
            }
            return;
        }

        bool isPointerEvent = currentEvent.type == EventType.MouseMove || currentEvent.type == EventType.MouseDown
            || currentEvent.type == EventType.MouseDrag || currentEvent.type == EventType.MouseUp;
        if (!isPointerEvent) return;

        Vector3 hitPoint;
        bool hitGround = TryGetGroundPoint(currentEvent.mousePosition, out hitPoint);
        hasHover = hitGround;
        if (hitGround) hoverPoint = hitPoint;

        if (currentEvent.type == EventType.MouseDown && currentEvent.button == 0 && hitGround && (currentEvent.control || currentEvent.command))
        {
            // The brush owns the plain click, so picking a plateau to delete or raise needs its own gesture.
            TerrainPlateau picked = TerrainPlateauBrushCommands.FindTopmostBrushEditablePlateauAt(new Vector2(hitPoint.x, hitPoint.z));
            Selection.activeGameObject = picked != null ? picked.gameObject : null;
            currentEvent.Use();
        }
        else if (currentEvent.type == EventType.MouseDown && currentEvent.button == 0 && hitGround)
        {
            BeginStroke(new Vector2(hitPoint.x, hitPoint.z), currentEvent.shift);
            GUIUtility.hotControl = controlId;
            currentEvent.Use();
        }
        else if (currentEvent.type == EventType.MouseDrag && isStroking && hitGround)
        {
            Vector2 dab = new Vector2(hitPoint.x, hitPoint.z);
            // A dab every quarter radius is plenty; the stroke fills between dabs anyway.
            if (Vector2.Distance(strokeDabs[strokeDabs.Count - 1], dab) >= brushRadiusMetres * 0.25f) strokeDabs.Add(dab);
            currentEvent.Use();
        }
        else if (currentEvent.type == EventType.MouseUp && isStroking)
        {
            if (GUIUtility.hotControl == controlId) GUIUtility.hotControl = 0;
            EndStroke();
            currentEvent.Use();
        }
        sceneView.Repaint();
    }

    private static TerrainPlateau SelectedEditablePlateau()
    {
        TerrainPlateau selected = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponent<TerrainPlateau>() : null;
        return selected != null && TerrainPlateauBrushCommands.IsBrushEditable(selected) ? selected : null;
    }

    private static void BeginStroke(Vector2 firstDab, bool carve)
    {
        isStroking = true;
        strokeCarves = carve;
        strokeDabs.Clear();
        strokeDabs.Add(firstDab);
    }

    private static void EndStroke()
    {
        isStroking = false;
        if (strokeDabs.Count == 0) return;
        TerrainCliffStyle rockStyle = AssetDatabase.LoadAssetAtPath<TerrainCliffStyle>(RockCliffStylePath);
        System.Collections.Generic.List<TerrainPlateau> changed = TerrainPlateauBrushCommands.ApplyStroke(
            strokeDabs, brushRadiusMetres, strokeCarves ? TerrainPlateauStrokeMode.Carve : TerrainPlateauStrokeMode.Raise,
            plateauHeightMetres, rockStyle);
        strokeDabs.Clear();
        if (!strokeCarves && changed.Count > 0) Selection.activeGameObject = changed[changed.Count - 1].gameObject;
    }

    private static bool TryGetGroundPoint(Vector2 mousePosition, out Vector3 groundPoint)
    {
        Ray ray = HandleUtility.GUIPointToWorldRay(mousePosition);
        // The real ground first: on hills a flat plane at y = 0 puts the brush metres away from the cursor.
        if (TerrainBrushOverlay.TryRaycastGround(ray, out groundPoint)) return true;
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
        // While dragging: the stroke so far as flat discs only (MC-D12); the real walls are built on mouse-up.
        if (isStroking)
        {
            Handles.color = strokeCarves ? CarveStrokeColor : RaiseStrokeColor;
            float ghostY = hasHover ? hoverPoint.y + PreviewLiftMetres : PreviewLiftMetres;
            for (int dabIndex = 0; dabIndex < strokeDabs.Count; dabIndex++)
                Handles.DrawSolidDisc(new Vector3(strokeDabs[dabIndex].x, ghostY, strokeDabs[dabIndex].y), Vector3.up, brushRadiusMetres);
        }
        if (!hasHover) return;
        Handles.color = BrushColor;
        Handles.DrawWireDisc(hoverPoint + Vector3.up * PreviewLiftMetres, Vector3.up, brushRadiusMetres);
    }
}
#endif
