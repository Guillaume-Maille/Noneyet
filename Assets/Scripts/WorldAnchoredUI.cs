using UnityEngine;

// Keeps a UI panel next to a 3D object on screen: to its right, left, above or below.
// It follows the object every frame (while the camera glides and zooms, or the object moves),
// flips to the other side if there's no room, and never goes off the edge of the screen.
//
// Other scripts give it the object with SetTarget(obj). With no target it sits in the middle
// of the screen. Used by ObjectForm (form to the right of the asteroid) and ObjectInspector
// (name above, buttons below), but works for any UI that belongs to a 3D object.
//
// Put it on the panel itself. Its parent should fill the canvas (both builders do this).
[DefaultExecutionOrder(210)] // after IsometricCamera has moved this frame
[RequireComponent(typeof(RectTransform))]
public class WorldAnchoredUI : MonoBehaviour
{
    public enum Side { Right, Left, Above, Below }

    [SerializeField] private Side side = Side.Right;
    [Tooltip("Gap between the object's edge on screen and the panel, in canvas units (like UI pixels at 1920x1080).")]
    [SerializeField] private float gap = 40f;
    [Tooltip("Use the opposite side when the panel doesn't fit on the chosen side.")]
    [SerializeField] private bool flipIfNoRoom = true;
    [Tooltip("Minimum space kept between the panel and the screen edge.")]
    [SerializeField] private float screenMargin = 20f;
    [Tooltip("The camera that sees the object. Empty = the Main Camera.")]
    [SerializeField] private Camera cam;

    private Transform target;
    private RectTransform rt;
    private RectTransform parentRt;
    private Canvas canvas;

    public Transform Target => target;

    void Awake()
    {
        rt = (RectTransform)transform;
        parentRt = rt.parent as RectTransform;
        canvas = GetComponentInParent<Canvas>();
    }

    // Used by the editor builders.
    public void Configure(Side newSide, float newGap)
    {
        side = newSide;
        gap = newGap;
    }

    public void SetTarget(Transform newTarget)
    {
        target = newTarget;
        if (target == null) Centre();
        else UpdatePosition();
    }

    void LateUpdate()
    {
        if (target != null) UpdatePosition();
    }

    private void UpdatePosition()
    {
        if (rt == null) Awake();
        if (cam == null) cam = Camera.main;
        if (cam == null || parentRt == null || canvas == null) return;

        if (!WorldBounds.TryGet(target.gameObject, out _, out Bounds bounds))
            bounds = new Bounds(target.position, Vector3.zero);

        // The object's box on screen: project all 8 corners of its bounds.
        Vector2 screenMin = new Vector2(float.MaxValue, float.MaxValue);
        Vector2 screenMax = new Vector2(float.MinValue, float.MinValue);
        bool inFront = false;

        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = bounds.center + Vector3.Scale(bounds.extents, new Vector3(
                (i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));

            Vector3 s = cam.WorldToScreenPoint(corner);
            if (s.z <= 0f) continue;   // behind the camera
            inFront = true;
            screenMin = Vector2.Min(screenMin, s);
            screenMax = Vector2.Max(screenMax, s);
        }
        if (!inFront) return;

        // Screen pixels -> the parent's own units (which include the Canvas Scaler).
        Camera uiCam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(parentRt, screenMin, uiCam, out Vector2 localMin);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(parentRt, screenMax, uiCam, out Vector2 localMax);

        Rect obj = Rect.MinMaxRect(localMin.x, localMin.y, localMax.x, localMax.y);
        Rect area = parentRt.rect;
        Vector2 size = rt.rect.size;

        Side useSide = flipIfNoRoom ? PickSide(obj, area, size) : side;

        Vector2 pivot, pos;
        switch (useSide)
        {
            case Side.Left:  pivot = new Vector2(1f, 0.5f); pos = new Vector2(obj.xMin - gap, obj.center.y); break;
            case Side.Above: pivot = new Vector2(0.5f, 0f); pos = new Vector2(obj.center.x, obj.yMax + gap); break;
            case Side.Below: pivot = new Vector2(0.5f, 1f); pos = new Vector2(obj.center.x, obj.yMin - gap); break;
            default:         pivot = new Vector2(0f, 0.5f); pos = new Vector2(obj.xMax + gap, obj.center.y); break;
        }

        // Keep the whole panel on screen.
        float left = Clamp(pos.x - pivot.x * size.x, area.xMin + screenMargin, area.xMax - screenMargin - size.x);
        float bottom = Clamp(pos.y - pivot.y * size.y, area.yMin + screenMargin, area.yMax - screenMargin - size.y);
        pos = new Vector2(left + pivot.x * size.x, bottom + pivot.y * size.y);

        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = pivot;
        rt.anchoredPosition = pos - area.center;   // anchored position is measured from the parent's centre
    }

    // The chosen side, or the opposite one if only that fits.
    private Side PickSide(Rect obj, Rect area, Vector2 size)
    {
        switch (side)
        {
            case Side.Right:
                if (obj.xMax + gap + size.x > area.xMax - screenMargin && obj.xMin - gap - size.x >= area.xMin + screenMargin) return Side.Left;
                break;
            case Side.Left:
                if (obj.xMin - gap - size.x < area.xMin + screenMargin && obj.xMax + gap + size.x <= area.xMax - screenMargin) return Side.Right;
                break;
            case Side.Above:
                if (obj.yMax + gap + size.y > area.yMax - screenMargin && obj.yMin - gap - size.y >= area.yMin + screenMargin) return Side.Below;
                break;
            case Side.Below:
                if (obj.yMin - gap - size.y < area.yMin + screenMargin && obj.yMax + gap + size.y <= area.yMax - screenMargin) return Side.Above;
                break;
        }
        return side;
    }

    private static float Clamp(float value, float min, float max)
    {
        return Mathf.Clamp(value, min, Mathf.Max(min, max));
    }

    private void Centre()
    {
        if (rt == null) Awake();
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
    }
}

// The space an object takes up in the world, from its meshes (or colliders if it has no meshes).
// Shared by WorldAnchoredUI, ObjectForm and ObjectInspector.
public static class WorldBounds
{
    // focus = the transform to give IsometricCamera.FocusOn.
    public static bool TryGet(GameObject obj, out Transform focus, out Bounds bounds)
    {
        focus = obj.transform;
        bounds = new Bounds(obj.transform.position, Vector3.zero);
        bool found = false;

        foreach (Renderer r in obj.GetComponentsInChildren<Renderer>())
        {
            if (!r.enabled || r is ParticleSystemRenderer) continue;
            if (!found) { bounds = r.bounds; found = true; }
            else bounds.Encapsulate(r.bounds);
        }

        if (!found)
        {
            foreach (Collider c in obj.GetComponentsInChildren<Collider>())
            {
                if (!found) { bounds = c.bounds; found = true; }
                else bounds.Encapsulate(c.bounds);
            }
        }

        return found;
    }
}
