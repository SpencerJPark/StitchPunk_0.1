using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

// Bottom-centre toasts for failed squad orders. Comes up on its own after scene load and borrows the scene's
// shared PanelSettings from the first UIDocument it finds (retries each frame until one exists).
public class CommandFeedbackToastUI : MonoBehaviour
{
    private const float ToastLifetimeSeconds = 2f;
    private const float ToastFadeSeconds = 0.3f;
    private const int MaxVisibleToasts = 3;
    private const float FontSizePixels = 18f;
    private const float BottomMarginPixels = 90f;
    private const float SortingOrderAboveHud = 51f;

    private class ActiveToast
    {
        public VisualElement element;
        public float expireTime;
    }

    private readonly List<ActiveToast> activeToasts = new List<ActiveToast>();

    private UIDocument toastDocument;
    private VisualElement toastColumn;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (FindFirstObjectByType<CommandFeedbackToastUI>() != null)
            return;

        GameObject toastObject = new GameObject("CommandFeedbackToastUI");
        toastObject.AddComponent<CommandFeedbackToastUI>();
        DontDestroyOnLoad(toastObject);
    }

    private bool TryBuildToastColumn()
    {
        PanelSettings sharedPanelSettings = null;
        foreach (UIDocument candidateDocument in FindObjectsByType<UIDocument>(FindObjectsInactive.Include))
        {
            if (candidateDocument != toastDocument && candidateDocument.panelSettings != null)
            {
                sharedPanelSettings = candidateDocument.panelSettings;
                break;
            }
        }
        if (sharedPanelSettings == null)
            return false;

        if (toastDocument == null)
        {
            toastDocument = gameObject.AddComponent<UIDocument>();
            toastDocument.panelSettings = sharedPanelSettings;
            toastDocument.sortingOrder = SortingOrderAboveHud;
        }

        VisualElement root = toastDocument.rootVisualElement;
        if (root == null)
            return false;

        toastColumn = new VisualElement();
        toastColumn.pickingMode = PickingMode.Ignore;
        toastColumn.style.position = Position.Absolute;
        toastColumn.style.left = 0f;
        toastColumn.style.right = 0f;
        toastColumn.style.bottom = BottomMarginPixels;
        toastColumn.style.flexDirection = FlexDirection.Column;
        toastColumn.style.alignItems = Align.Center;
        root.Add(toastColumn);
        return true;
    }

    private void OnDestroy()
    {
        if (toastDocument != null)
            Destroy(toastDocument);
    }

    private static VisualElement BuildToastElement(string message)
    {
        Label toastLabel = new Label(message);
        toastLabel.pickingMode = PickingMode.Ignore;
        toastLabel.style.fontSize = FontSizePixels;
        toastLabel.style.color = Color.white;
        toastLabel.style.backgroundColor = new Color(0.05f, 0.05f, 0.07f, 0.8f);
        toastLabel.style.paddingLeft = 16f;
        toastLabel.style.paddingRight = 16f;
        toastLabel.style.paddingTop = 8f;
        toastLabel.style.paddingBottom = 8f;
        toastLabel.style.marginTop = 4f;
        toastLabel.style.borderTopLeftRadius = 8f;
        toastLabel.style.borderTopRightRadius = 8f;
        toastLabel.style.borderBottomLeftRadius = 8f;
        toastLabel.style.borderBottomRightRadius = 8f;
        toastLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
        return toastLabel;
    }

    private void Update()
    {
        if (toastColumn == null && !TryBuildToastColumn())
            return;

        float now = Time.unscaledTime;

        string message;
        while (CommandFeedback.TryDequeue(out message))
        {
            ActiveToast toast = new ActiveToast
            {
                element = BuildToastElement(message),
                expireTime = now + ToastLifetimeSeconds
            };
            activeToasts.Add(toast);
            // Column layout: first child on top, so appending keeps the newest at the bottom.
            toastColumn.Add(toast.element);

            while (activeToasts.Count > MaxVisibleToasts)
                RemoveToast(0);
        }

        for (int toastIndex = activeToasts.Count - 1; toastIndex >= 0; toastIndex--)
        {
            ActiveToast toast = activeToasts[toastIndex];
            float remaining = toast.expireTime - now;
            if (remaining <= 0f)
            {
                RemoveToast(toastIndex);
                continue;
            }
            toast.element.style.opacity = Mathf.Clamp01(remaining / ToastFadeSeconds);
        }
    }

    private void RemoveToast(int toastIndex)
    {
        activeToasts[toastIndex].element.RemoveFromHierarchy();
        activeToasts.RemoveAt(toastIndex);
    }
}
