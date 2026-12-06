using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// The "inspect" panel: appears when the camera zooms in on an object that has been
// filled in with an ObjectForm (e.g. an asteroid with its challenge), and shows:
//
//   - its name (the form's title field), a picture, and optionally the other answers
//   - Edit information: reopens the form with the saved answers filled in
//   - Move: pick the object up and put it somewhere else (Escape / right-click puts it back)
//
// Clicking empty space or pressing Escape zooms out as usual, which hides the panel.
//
// One inspector per kind of object: set Form Id to "challenge" for asteroids. A partner
// inspector would be a second one with its own form.
public class ObjectInspector : MonoBehaviour
{
    // The inspector's state machine:
    //   Hidden  - nothing inspected
    //   Showing - panel visible for 'target'
    //   Paused  - still inspecting 'target', but a form or conversation is open, so the panel waits
    private enum InspectState { Hidden, Showing, Paused }

    [Header("Which objects")]
    [Tooltip("Only objects filled in by this form are inspected (ObjectFormData.formId). Empty = any filled-in object.")]
    [SerializeField] private string formId = "challenge";
    [Tooltip("The answer shown as the heading.")]
    [SerializeField] private string titleFieldId = "title";

    [Header("Links (found automatically if empty)")]
    [SerializeField] private IsometricCamera isoCamera;
    [SerializeField] private Manager manager;
    [Tooltip("The form that Edit Information opens. Also used for the labels in the details text.")]
    [SerializeField] private ObjectForm form;

    [Header("Behaviour")]
    [Tooltip("Moving keeps the object inside the asteroid ring (on for asteroids).")]
    [SerializeField] private bool keepInAsteroidRing = true;
    [Tooltip("Show the other answers (difficulty, description...) under the picture.")]
    [SerializeField] private bool showDetails = true;
    [SerializeField] private int maxDetailCharacters = 180;
    [Tooltip("Picture used when the object has no InspectIcon component.")]
    [SerializeField] private Sprite defaultIcon;
    [Tooltip("How much of the screen the object fills when the camera zooms back in after a move. Same as ClickToZoom's Padding.")]
    [SerializeField] private float refocusPadding = 1.5f;

    [Header("Built UI (filled in by the Build UI button)")]
    [SerializeField] private GameObject panel;
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private Image iconImage;
    [SerializeField] private TMP_Text detailsText;
    [SerializeField] private Button editButton;
    [SerializeField] private Button moveButton;

    private InspectState state = InspectState.Hidden;
    private ObjectFormData target;
    private GameObject objectBeingMoved;

    void Awake()
    {
        if (isoCamera == null) isoCamera = FindAnyObjectByType<IsometricCamera>();
        if (manager == null) manager = FindAnyObjectByType<Manager>();
        if (form == null)
        {
            foreach (ObjectForm f in FindObjectsByType<ObjectForm>(FindObjectsSortMode.None))
            {
                if (string.IsNullOrEmpty(formId) || f.formId == formId) { form = f; break; }
            }
        }

        if (panel != null) panel.SetActive(false);
        if (editButton != null) editButton.onClick.AddListener(EditInformation);
        if (moveButton != null) moveButton.onClick.AddListener(Move);
        if (moveButton != null && manager == null) moveButton.gameObject.SetActive(false);
        if (editButton != null && form == null) editButton.gameObject.SetActive(false);
    }

    void OnEnable()
    {
        if (isoCamera != null) isoCamera.FocusChanged += OnFocusChanged;
        if (manager != null) manager.MoveFinished += OnMoveFinished;
        GameState.Changed += OnGameModeChanged;
    }

    void OnDisable()
    {
        if (isoCamera != null) isoCamera.FocusChanged -= OnFocusChanged;
        if (manager != null) manager.MoveFinished -= OnMoveFinished;
        GameState.Changed -= OnGameModeChanged;
    }

    // ================= Reacting to the game =================

    // The camera zoomed in on something (or back home, when focus is null).
    private void OnFocusChanged(Transform focus)
    {
        ObjectFormData data = focus != null ? focus.GetComponentInParent<ObjectFormData>() : null;
        bool matches = data != null && (string.IsNullOrEmpty(formId) || data.formId == formId);

        if (matches) Inspect(data);
        else Hide();
    }

    // A form opened (Edit information) or a conversation started: wait. Back to Exploring: show again.
    private void OnGameModeChanged(GameMode from, GameMode to)
    {
        if (state == InspectState.Showing && to != GameMode.Exploring)
        {
            panel.SetActive(false);
            state = InspectState.Paused;
        }
        else if (state == InspectState.Paused && to == GameMode.Exploring)
        {
            if (target == null) { Hide(); return; }

            Refresh();               // e.g. the title was just edited
            panel.SetActive(true);
            state = InspectState.Showing;
        }
    }

    // After Move: zoom back in on the object, which shows the panel again.
    private void OnMoveFinished(GameObject obj, bool placed)
    {
        if (obj == null || obj != objectBeingMoved) return;
        objectBeingMoved = null;

        if (isoCamera != null && TryGetBounds(obj, out Transform focusTransform, out Bounds bounds))
            isoCamera.FocusOn(focusTransform, bounds, refocusPadding);
    }

    void Update()
    {
        // The inspected object was deleted
        if (state != InspectState.Hidden && target == null) Hide();
    }

    // ================= Showing and hiding =================

    private void Inspect(ObjectFormData data)
    {
        if (panel == null)
        {
            Debug.LogWarning("ObjectInspector: no UI yet. Select this object and press 'Build UI' in the Inspector.", this);
            return;
        }

        target = data;
        Refresh();

        if (GameState.Is(GameMode.Exploring))
        {
            panel.SetActive(true);
            state = InspectState.Showing;
        }
        else
        {
            panel.SetActive(false);
            state = InspectState.Paused;
        }
    }

    public void Hide()
    {
        state = InspectState.Hidden;
        target = null;
        if (panel != null) panel.SetActive(false);
    }

    // Copies the object's answers into the panel.
    private void Refresh()
    {
        if (target == null) return;

        if (titleText != null)
        {
            string title = target.Get(titleFieldId);
            titleText.text = string.IsNullOrWhiteSpace(title) ? "Unnamed" : title;
        }

        if (iconImage != null)
        {
            InspectIcon custom = target.GetComponentInChildren<InspectIcon>();
            Sprite sprite = custom != null && custom.icon != null ? custom.icon : defaultIcon;
            iconImage.sprite = sprite;
            iconImage.enabled = sprite != null;
        }

        if (detailsText != null)
        {
            string details = showDetails ? BuildDetails() : "";
            detailsText.text = details;
            detailsText.gameObject.SetActive(details.Length > 0);
        }
    }

    // "Difficulty: 3 / 5" and so on, for every answer except the title.
    private string BuildDetails()
    {
        var sb = new StringBuilder();

        if (form != null)
        {
            foreach (FormField field in form.fields)
            {
                if (field.id == titleFieldId || !target.Has(field.id)) continue;

                string value = target.Get(field.id);
                if (field.type == FormFieldType.Slider) value += " / " + field.sliderMax;
                AppendLine(sb, field.label, value);
            }
        }
        else
        {
            foreach (ObjectFormData.Entry e in target.values)
            {
                if (e.id != titleFieldId) AppendLine(sb, e.id, e.value);
            }
        }

        return sb.ToString().TrimEnd();
    }

    private void AppendLine(StringBuilder sb, string label, string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        if (value.Length > maxDetailCharacters) value = value.Substring(0, maxDetailCharacters).TrimEnd() + "...";
        sb.Append("<b>").Append(label).Append(":</b> ").Append(value).Append('\n');
    }

    // ================= Buttons =================

    public void EditInformation()
    {
        if (target == null || form == null) return;
        form.Open(target.gameObject);   // pauses this panel until the form closes
    }

    public void Move()
    {
        if (target == null || manager == null) return;

        objectBeingMoved = target.gameObject;
        Hide();

        // Zoom out first, otherwise the camera would chase the object around while it moves.
        if (isoCamera != null) isoCamera.ReturnHome();

        if (keepInAsteroidRing) manager.MoveAsteroid(objectBeingMoved);
        else manager.MoveObject(objectBeingMoved);
    }

    // ================= Helpers =================

    // Same kind of bounds ClickToZoom uses: the object's collider, or its renderers if it has none.
    private static bool TryGetBounds(GameObject obj, out Transform focusTransform, out Bounds bounds)
    {
        Collider col = obj.GetComponentInChildren<Collider>();
        if (col != null)
        {
            focusTransform = col.transform;
            bounds = col.bounds;
            return true;
        }

        Renderer[] renderers = obj.GetComponentsInChildren<Renderer>();
        focusTransform = obj.transform;
        bounds = new Bounds(obj.transform.position, Vector3.zero);
        if (renderers.Length == 0) return false;

        bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
        return true;
    }
}
