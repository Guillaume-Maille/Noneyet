using UnityEngine;
using UnityEngine.EventSystems;

// Click an object on a Zoomable layer to glide the camera over and zoom in.
// Click anywhere else (or press Escape) to glide back home.
//
// Only objects on Zoomable Layers count. The placement plane is always ignored,
// even if its layer is ticked by mistake, so clicking empty space never zooms.
//
// Only listens while GameState is Exploring. On the frame the mode changes
// (e.g. the click that placed a planet, or the press that closed a conversation)
// it ignores input, so that click doesn't also zoom. No execution order needed.
public class ClickToZoom : MonoBehaviour
{
    [SerializeField] private IsometricCamera isoCamera;
    [SerializeField] private Camera cam;

    [Tooltip("Only objects on these layers can be clicked to zoom. Create a layer (e.g. 'Zoomable') " +
             "and tick only that. If left on Nothing, the script uses a layer called 'Zoomable' if it exists.")]
    [SerializeField] private LayerMask zoomableLayers = 0;

    [Tooltip("The placement plane's layer. Always ignored by click-to-zoom.")]
    [SerializeField] private LayerMask placementLayer = 0;

    [Tooltip("1 = object fills the screen height, 2 = object takes up half.")]
    [SerializeField] private float padding = 1.5f;

    [SerializeField] private KeyCode backKey = KeyCode.Escape;

    private int rayMask;

    void Start()
    {
        if (cam == null) cam = Camera.main;

        // Look on the camera first, then anywhere in the scene.
        if (isoCamera == null && cam != null) isoCamera = cam.GetComponent<IsometricCamera>();
        if (isoCamera == null) isoCamera = FindAnyObjectByType<IsometricCamera>();

        if (cam == null)
            Debug.LogError("ClickToZoom: no camera found. Tag your camera 'MainCamera' or drag it into the Cam field.", this);
        if (isoCamera == null)
            Debug.LogError("ClickToZoom: no IsometricCamera found in the scene. Add it to your camera, or drag it into the Iso Camera field.", this);

        // Fall back to a layer named "Zoomable" if nothing was picked.
        if (zoomableLayers.value == 0) zoomableLayers = LayerMask.GetMask("Zoomable");
        if (zoomableLayers.value == 0)
            Debug.LogWarning("ClickToZoom: no Zoomable Layers set, so nothing can be clicked to zoom. " +
                             "Create a 'Zoomable' layer and put your planets/asteroids on it.", this);

        // Zoomable layers, minus the placement layer.
        rayMask = zoomableLayers.value & ~placementLayer.value;
    }

    void Update()
    {
        if (cam == null || isoCamera == null) return; // setup problem, already reported in Start

        // Placing and dialogue own the mouse and keyboard.
        if (!GameState.Is(GameMode.Exploring)) return;

        // The click or key that just ended placing / a conversation isn't meant for us.
        if (GameState.ChangedThisFrame) return;

        if (Input.GetKeyDown(backKey))
        {
            isoCamera.ReturnHome();
            return;
        }

        if (!Input.GetKeyDown(KeyCode.Mouse0)) return;

        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return; // clicked on UI

        Ray ray = cam.ScreenPointToRay(Input.mousePosition);

        // The ray passes straight through anything not on a zoomable layer (like the plane).
        // Trigger colliders are ignored too, so invisible trigger zones can't be clicked.
        if (rayMask != 0 &&
            Physics.Raycast(ray, out RaycastHit hit, float.MaxValue, rayMask, QueryTriggerInteraction.Ignore))
        {
            isoCamera.FocusOn(hit.collider.transform, hit.collider.bounds, padding);
        }
        else if (isoCamera.IsFocusedOnObject)
        {
            isoCamera.ReturnHome();   // clicked empty space
        }
    }
}
