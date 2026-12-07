using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;

// Places partners, gaps and asteroids where the mouse points on the placement plane.
// MousePosition.cs has been merged into this script: both guides (partner and asteroid)
// are now plain previews that this script aims and moves, using one raycast.
//
// While placing, the game is in GameMode.Placing, so ClickToZoom leaves the mouse alone.
// If a conversation starts while placing, placing is cancelled.
//
// On Asteroid Placed / On Partner Placed fire with the new object, e.g. to open its form.
//
// Allow Asteroids / Allow Partners switch each kind of placing on and off, so a PhaseController
// can allow only asteroids in the challenges phase and only partners in the partners phase.
//
// MoveAsteroid(obj) / MoveObject(obj) pick up something already placed: it follows the mouse,
// a click puts it down, and Escape or right-click puts it back where it was.
public class Manager : MonoBehaviour
{
    // What the player is placing. Only used while GameState is Placing.
    private enum PlacingMode { None, Partner, Asteroid, Move }

    [Header("Partners")]
    [Tooltip("A see-through preview that follows the mouse. Its colliders are removed at Start.")]
    [SerializeField] GameObject guidePartner;
    [SerializeField] GameObject newPartner;
    [SerializeField] GameObject newGap;
    [SerializeField] private GameObject creationGroup;
    [Tooltip("Optional: an empty object to put placed partners under, to keep the Hierarchy tidy.")]
    [SerializeField] private Transform partnerParent;
    [Tooltip("Open the old creation menu after placing a partner. Turned off by Tools > Forms > Create Partner Form, " +
             "because the partner form replaces it.")]
    [SerializeField] private bool openCreationMenuAfterPartner = true;
    [Tooltip("Fires with each new partner. Tools > Forms > Create Partner Form links the partner form here.")]
    public UnityEvent<GameObject> onPartnerPlaced;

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
    [Tooltip("Hold this while clicking to keep placing more asteroids. " +
             "(If a form opens on placing, the form takes over and placing stops.)")]
    [SerializeField] private KeyCode keepPlacingKey = KeyCode.LeftShift;
    [Tooltip("Fires with each new asteroid. Tools > Forms > Create Challenge Form links the challenge form here.")]
    public UnityEvent<GameObject> onAsteroidPlaced;

    [Header("What can be placed right now")]
    [Tooltip("Turn off to stop asteroid placing (e.g. outside the challenges phase).")]
    [SerializeField] private bool allowAsteroids = true;
    [Tooltip("Turn off to stop partner placing, including the C key (e.g. during the challenges phase).")]
    [SerializeField] private bool allowPartners = true;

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

    // Moving something that's already placed (PlacingMode.Move)
    private GameObject movingObject;
    private Vector3 moveStartPosition;
    private bool moveKeepInRing;

    // Fires when a move ends: (the object, true if it was put down / false if cancelled and put back).
    public event Action<GameObject, bool> MoveFinished;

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
        if (creationGroup != null) creationGroup.SetActive(false);
    }

    // Switch placing on or off. Handy in a PhaseController's On Enter events.
    public void SetAsteroidsAllowed(bool allowed)
    {
        allowAsteroids = allowed;
        if (!allowed && mode == PlacingMode.Asteroid) StopPlacing();
    }

    public void SetPartnersAllowed(bool allowed)
    {
        allowPartners = allowed;
        if (!allowed && mode == PlacingMode.Partner) StopPlacing();
    }

    // Starts Partner placement (C key, or a button).
    public void PlacePartner()
    {
        if (!allowPartners) return;
        BeginPlacing(PlacingMode.Partner);
    }

    // Starts asteroid placement. Hook this to your UI Button's OnClick.
    public void PlaceAsteroid()
    {
        if (!allowAsteroids) return;
        if (asteroidPrefabs == null || asteroidPrefabs.Length == 0)
        {
            Debug.LogWarning("Manager: no asteroid prefabs assigned.", this);
            return;
        }

        BeginPlacing(PlacingMode.Asteroid);
    }

    // Picks up an asteroid that's already placed. It stays inside the asteroid ring.
    public void MoveAsteroid(GameObject asteroid)
    {
        BeginMove(asteroid, true);
    }

    // Picks up anything that's already placed (e.g. a partner), anywhere on the plane.
    public void MoveObject(GameObject obj)
    {
        BeginMove(obj, false);
    }

    private void BeginMove(GameObject obj, bool keepInRing)
    {
        if (obj == null) return;

        BeginPlacing(PlacingMode.Move);
        if (mode != PlacingMode.Move) return; // couldn't start (e.g. a conversation is open)

        movingObject = obj;
        moveStartPosition = obj.transform.position;
        moveKeepInRing = keepInRing;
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
            // InDialogue / InForm: the conversation or form owns the input, so do nothing.
        }
    }

    private void UpdateExploring()
    {
        // The key that just closed a form or conversation isn't meant for us.
        if (GameState.ChangedThisFrame) return;

        if (Input.GetKeyDown(KeyCode.C))
        {
            PlacePartner();
            return;
        }

        // Right-click closes the menu.
        if (Input.GetKeyDown(KeyCode.Mouse1) && creationGroup != null) creationGroup.SetActive(false);
    }

    private void UpdatePlacing()
    {
        // The click that started placing (e.g. on a button, or a dialogue choice) isn't the click that places.
        if (GameState.ChangedThisFrame) return;

        // C switches to Partners, even while placing asteroids.
        if (Input.GetKeyDown(KeyCode.C) && mode != PlacingMode.Partner && allowPartners) PlacePartner();

        // Right-click closes the menu and cancels placing.
        if (Input.GetKeyDown(KeyCode.Mouse1))
        {
            if (creationGroup != null) creationGroup.SetActive(false);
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
        else if (mode == PlacingMode.Move) UpdateMoving();
    }

    private void BeginPlacing(PlacingMode newMode)
    {
        // No placing in the middle of a conversation or a form.
        if (GameState.Is(GameMode.InDialogue) || GameState.Is(GameMode.InForm)) return;

        ClearPlacing();
        if (creationGroup != null) creationGroup.SetActive(false);
        mode = newMode;
        GameState.Set(GameMode.Placing);
    }

    // Resets placing without touching GameState (used on exit and before switching type).
    private void ClearPlacing()
    {
        // Stopped in the middle of a move (Escape, right-click, a conversation...): put it back.
        if (movingObject != null)
        {
            GameObject obj = movingObject;
            movingObject = null;
            obj.transform.position = moveStartPosition;
            MoveFinished?.Invoke(obj, false);
        }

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
        GameObject guide = mode == PlacingMode.Partner ? guidePartner
                         : mode == PlacingMode.Asteroid ? guideAsteroid
                         : null;   // when moving, the object itself follows the mouse

        Ray ray = cam.ScreenPointToRay(Input.mousePosition);
        if (!Physics.Raycast(ray, out RaycastHit hit, float.MaxValue, placementLayer))
        {
            hasPlacement = false;
            if (guide != null) guide.SetActive(false);
            return;
        }

        bool inRing = mode == PlacingMode.Asteroid || (mode == PlacingMode.Move && moveKeepInRing);
        placementPoint = inRing ? ClampToRing(hit.point) : hit.point;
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
        GameObject placed = Instantiate(prefab, placementPoint, Quaternion.identity, partnerParent);
        SetPlacedLayer(placed);

        if (openCreationMenuAfterPartner && creationGroup != null) creationGroup.SetActive(true);
        StopPlacing();

        // E.g. opens the partner form for this partner.
        if (prefab == newPartner) onPartnerPlaced.Invoke(placed);
    }

    // ---------------- Asteroids ----------------

    private void UpdateAsteroidPlacing()
    {
        if (Input.GetKeyDown(KeyCode.Mouse0) && hasPlacement && !PointerOverUI())
        {
            GameObject asteroid = SpawnAsteroid();

            // Holding Shift keeps placing; otherwise we're done.
            if (!Input.GetKey(keepPlacingKey)) StopPlacing();

            // E.g. opens the challenge form for this asteroid (which also stops placing).
            if (asteroid != null) onAsteroidPlaced.Invoke(asteroid);
        }
    }

    private GameObject SpawnAsteroid()
    {
        GameObject prefab = asteroidPrefabs[UnityEngine.Random.Range(0, asteroidPrefabs.Length)];
        if (prefab == null) return null;

        Quaternion rotation = randomRotation ? UnityEngine.Random.rotation : Quaternion.identity;
        GameObject asteroid = Instantiate(prefab, placementPoint, rotation, asteroidParent);
        asteroid.transform.localScale *= UnityEngine.Random.Range(scaleRange.x, scaleRange.y);
        SetPlacedLayer(asteroid);
        return asteroid;
    }

    // ---------------- Moving ----------------

    private void UpdateMoving()
    {
        if (movingObject == null)   // deleted while moving
        {
            StopPlacing();
            return;
        }

        if (!hasPlacement) return;
        movingObject.transform.position = placementPoint;

        if (Input.GetKeyDown(KeyCode.Mouse0) && !PointerOverUI())
        {
            GameObject obj = movingObject;
            movingObject = null;          // so StopPlacing doesn't put it back
            StopPlacing();
            MoveFinished?.Invoke(obj, true);
        }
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
