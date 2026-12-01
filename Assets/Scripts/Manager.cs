using UnityEngine;
using UnityEngine.EventSystems;

// Places partners, gaps and asteroids where the mouse points on the placement plane.
// MousePosition.cs has been merged into this script: both guides (partner and asteroid)
// are now plain previews that this script aims and moves, using one raycast.
//
// While placing, the game is in GameMode.Placing, so ClickToZoom leaves the mouse alone.
// If a conversation starts while placing, placing is cancelled.
public class Manager : MonoBehaviour
{
    // What the player is placing. Only used while GameState is Placing.
    private enum PlacingMode { None, Partner, Asteroid }

    [Header("Partners")]
    [Tooltip("A see-through preview that follows the mouse. Its colliders are removed at Start.")]
    [SerializeField] GameObject guidePartner;
    [SerializeField] GameObject newPartner;
    [SerializeField] GameObject newGap;
    [SerializeField] private GameObject creationGroup;

    [Header("Asteroids")]
    [Tooltip("One is picked at random each time. Give each a collider if you want click-to-zoom on it.")]
    [SerializeField] private GameObject[] asteroidPrefabs;
    [Tooltip("A see-through preview that follows the mouse. Its colliders are removed at Start.")]
    [SerializeField] private GameObject guideAsteroid;
    [Tooltip("Optional: an empty object to put spawned asteroids under, to keep the Hierarchy tidy.")]
    [SerializeField] private Transform asteroidParent;
    [Tooltip("The centre of the ring asteroids are placed in. Leave empty to use (0,0,0).")]
    [SerializeField] private Transform centre;
    [SerializeField] private float minRadius = 3f;
    [SerializeField] private float maxRadius = 15f;
    [SerializeField] private bool randomRotation = true;
    [SerializeField] private Vector2 scaleRange = new Vector2(0.7f, 1.3f);
    [Tooltip("Hold this while clicking to keep placing more asteroids.")]
    [SerializeField] private KeyCode keepPlacingKey = KeyCode.LeftShift;

    [Header("Mouse aiming")]
    [SerializeField] private Camera cam;
    [Tooltip("The layer your placement plane is on. Partners and asteroids are both aimed at it.")]
    [SerializeField] private LayerMask placementLayer;

    [Header("Placed objects")]
    [Tooltip("Everything this script places (Partners, gaps, asteroids) is put on this layer, " +
             "so ClickToZoom can find them. Must match a layer in Tags & Layers. Leave empty to keep the prefab's own layer.")]
    [SerializeField] private string placedLayerName = "Zoomable";

    private int placedLayer = -1;

    private PlacingMode mode = PlacingMode.None;

    // Where the mouse points right now (on the plane, and pulled into the ring for asteroids).
    private Vector3 placementPoint;
    private bool hasPlacement;

    // Still here so older code keeps working. Same as GameState.Is(GameMode.Placing).
    public bool IsPlacing => mode != PlacingMode.None;

    void Start()
    {
        if (cam == null) cam = Camera.main;

        if (placementLayer.value == 0)
        {
            Debug.LogWarning("Manager: Placement Layer is set to Nothing, so nothing can be placed. " +
                             "Set it to your placement plane's layer (it used to come from MousePosition, which is merged in now).", this);
        }

        guidePartner = SetUpGuide(guidePartner, "Guide Partner");
        guideAsteroid = SetUpGuide(guideAsteroid, "Guide Asteroid");

        if (!string.IsNullOrEmpty(placedLayerName))
        {
            placedLayer = LayerMask.NameToLayer(placedLayerName);
            if (placedLayer == -1)
                Debug.LogWarning($"Manager: there's no layer called '{placedLayerName}'. Add it in Edit > Project Settings > Tags and Layers, " +
                                 "or placed objects keep their prefab's layer.", this);
        }
    }

    void OnEnable()  { GameState.Changed += OnGameModeChanged; }
    void OnDisable() { GameState.Changed -= OnGameModeChanged; }

    // If something else takes over (e.g. a conversation starts), stop placing.
    private void OnGameModeChanged(GameMode from, GameMode to)
    {
        if (to != GameMode.Placing && mode != PlacingMode.None) ClearPlacing();
    }

    // ---------------- Public (buttons, other scripts) ----------------

    public void CloseCreateMenu()
    {
        creationGroup.SetActive(false);
    }

    // Starts Partner placement (C key, or a button).
    public void PlacePartner()
    {
        BeginPlacing(PlacingMode.Partner);
    }

    // Starts asteroid placement. Hook this to your UI Button's OnClick.
    public void PlaceAsteroid()
    {
        if (asteroidPrefabs == null || asteroidPrefabs.Length == 0)
        {
            Debug.LogWarning("Manager: no asteroid prefabs assigned.", this);
            return;
        }

        BeginPlacing(PlacingMode.Asteroid);
    }

    // Cancels whatever is being placed, hides the previews and goes back to Exploring.
    public void StopPlacing()
    {
        ClearPlacing();
        if (GameState.Is(GameMode.Placing)) GameState.Set(GameMode.Exploring);
    }

    // ---------------- State machine ----------------

    void Update()
    {
        switch (GameState.Mode)
        {
            case GameMode.Exploring: UpdateExploring(); break;
            case GameMode.Placing:   UpdatePlacing();   break;
            // InDialogue: the conversation owns the input, so do nothing.
        }
    }

    private void UpdateExploring()
    {
        if (Input.GetKeyDown(KeyCode.C))
        {
            PlacePartner();
            return;
        }

        // Right-click closes the menu.
        if (Input.GetKeyDown(KeyCode.Mouse1)) creationGroup.SetActive(false);
    }

    private void UpdatePlacing()
    {
        // C switches to Partners, even while placing asteroids.
        if (Input.GetKeyDown(KeyCode.C) && mode != PlacingMode.Partner) PlacePartner();

        // Right-click closes the menu and cancels placing.
        if (Input.GetKeyDown(KeyCode.Mouse1))
        {
            creationGroup.SetActive(false);
            StopPlacing();
            return;
        }

        // Escape cancels placing (Partners and asteroids).
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            StopPlacing();
            return;
        }

        UpdateAim();

        if (mode == PlacingMode.Partner) UpdatePartnerPlacing();
        else if (mode == PlacingMode.Asteroid) UpdateAsteroidPlacing();
    }

    private void BeginPlacing(PlacingMode newMode)
    {
        // No placing in the middle of a conversation.
        if (GameState.Is(GameMode.InDialogue)) return;

        ClearPlacing();
        creationGroup.SetActive(false);
        mode = newMode;
        GameState.Set(GameMode.Placing);
    }

    // Resets placing without touching GameState (used on exit and before switching type).
    private void ClearPlacing()
    {
        mode = PlacingMode.None;
        hasPlacement = false;
        if (guidePartner != null) guidePartner.SetActive(false);
        if (guideAsteroid != null) guideAsteroid.SetActive(false);
    }

    // ---------------- Aiming (was MousePosition.cs) ----------------

    // One raycast for both kinds: find where the mouse points on the placement plane,
    // pull it into the ring for asteroids, and move the matching guide there.
    private void UpdateAim()
    {
        GameObject guide = mode == PlacingMode.Partner ? guidePartner : guideAsteroid;

        Ray ray = cam.ScreenPointToRay(Input.mousePosition);
        if (!Physics.Raycast(ray, out RaycastHit hit, float.MaxValue, placementLayer))
        {
            hasPlacement = false;
            if (guide != null) guide.SetActive(false);
            return;
        }

        placementPoint = mode == PlacingMode.Asteroid ? ClampToRing(hit.point) : hit.point;
        hasPlacement = true;

        if (guide != null)
        {
            guide.SetActive(true);
            guide.transform.position = placementPoint;
        }
    }

    // Keeps the flat (horizontal) distance from the centre between min and max radius,
    // and keeps the plane's height.
    private Vector3 ClampToRing(Vector3 point)
    {
        Vector3 c = centre != null ? centre.position : Vector3.zero;

        Vector3 offset = point - c;
        float height = offset.y;
        offset.y = 0f;

        float distance = offset.magnitude;
        if (distance < 0.0001f)
            offset = Vector3.forward * minRadius;                    // mouse exactly on the centre
        else
            offset = offset / distance * Mathf.Clamp(distance, minRadius, maxRadius);

        offset.y = height;
        return c + offset;
    }

    // ---------------- Partner  ----------------

    private void UpdatePartnerPlacing()
    {
        if (!hasPlacement) return;

        if (Input.GetKeyDown(KeyCode.Mouse0) && !PointerOverUI())
        {
            PlaceAndFinish(newPartner);
        }
        else if (Input.GetKeyDown(KeyCode.Q))
        {
            PlaceAndFinish(newGap);
        }
    }

    private void PlaceAndFinish(GameObject prefab)
    {
        GameObject placed = Instantiate(prefab, placementPoint, Quaternion.identity);
        SetPlacedLayer(placed);

        creationGroup.SetActive(true);
        StopPlacing();
    }

    // ---------------- Asteroids ----------------

    private void UpdateAsteroidPlacing()
    {
        if (Input.GetKeyDown(KeyCode.Mouse0) && hasPlacement && !PointerOverUI())
        {
            SpawnAsteroid();

            // Holding Shift keeps placing; otherwise we're done.
            if (!Input.GetKey(keepPlacingKey)) StopPlacing();
        }
    }

    private void SpawnAsteroid()
    {
        GameObject prefab = asteroidPrefabs[Random.Range(0, asteroidPrefabs.Length)];
        if (prefab == null) return;

        Quaternion rotation = randomRotation ? Random.rotation : Quaternion.identity;
        GameObject asteroid = Instantiate(prefab, placementPoint, rotation, asteroidParent);
        asteroid.transform.localScale *= Random.Range(scaleRange.x, scaleRange.y);
        SetPlacedLayer(asteroid);
    }

    // ---------------- Setup ----------------

    // Makes a guide safe to use as a preview. Returns the object to use
    // (a scene copy, if a prefab from the Project window was dragged in).
    private GameObject SetUpGuide(GameObject guide, string label)
    {
        if (guide == null)
        {
            Debug.LogWarning($"Manager: no {label} assigned. Placing still works, but there's no preview.", this);
            return null;
        }

        // A prefab from the Project window isn't in the scene, so turning it on shows nothing.
        // Make a copy in the scene to use instead.
        if (!guide.scene.IsValid())
        {
            guide = Instantiate(guide);
            guide.name = label + " (copy)";
        }

        // The preview mustn't block the mouse ray or be clickable, so remove its colliders
        // and put it on the built-in Ignore Raycast layer.
        foreach (Collider col in guide.GetComponentsInChildren<Collider>(true))
            Destroy(col);

        int ignoreRaycast = LayerMask.NameToLayer("Ignore Raycast");
        foreach (Transform t in guide.GetComponentsInChildren<Transform>(true))
            t.gameObject.layer = ignoreRaycast;

        // A guide under an inactive parent can never show up.
        Transform parent = guide.transform.parent;
        if (parent != null && !parent.gameObject.activeInHierarchy)
        {
            Debug.LogWarning($"Manager: the {label} is inside '{parent.name}', which is turned off, " +
                             "so it can't show. Moving it out to the top of the Hierarchy.", this);
            guide.transform.SetParent(null, true);
        }

        guide.SetActive(false);
        return guide;
    }

    // ---------------- Helpers ----------------

    // Puts the object and all its children on the placed-objects layer
    // (children too, in case the collider sits on a child mesh).
    private void SetPlacedLayer(GameObject obj)
    {
        if (placedLayer == -1) return;
        foreach (Transform t in obj.GetComponentsInChildren<Transform>(true))
            t.gameObject.layer = placedLayer;
    }

    private bool PointerOverUI()
    {
        return EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
    }

    // Shows the asteroid ring in the Scene view when this object is selected.
    void OnDrawGizmosSelected()
    {
        Vector3 c = centre != null ? centre.position : Vector3.zero;
        Gizmos.color = new Color(1f, 0.6f, 0f);
        Gizmos.DrawWireSphere(c, minRadius);
        Gizmos.DrawWireSphere(c, maxRadius);
    }
}
