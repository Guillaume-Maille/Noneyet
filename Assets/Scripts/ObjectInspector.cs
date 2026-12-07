using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Events;
using UnityEngine.EventSystems;

// The "inspect" panel: appears when the camera zooms in on an object that has been
// filled in with an ObjectForm (e.g. an asteroid with its challenge). It's built around
// the real 3D object instead of a picture:
//
//   - above the object: its name (the form's title field)
//   - below the object: optionally the other answers, then the buttons
//       Edit information - reopens the form (to the right of the object) with the saved answers
//       Move             - pick the object up and put it somewhere else (Escape / right-click puts it back)
//
// Both parts follow the object on screen (WorldAnchoredUI), so if the object changes after
// the form (e.g. AsteroidAppearance makes it bigger), the panel moves with it.
// Clicking empty space or pressing Escape zooms out as usual, which hides the panel.
//
// One inspector per kind of object: Form Id "challenge" for asteroids. A partner
// inspector would be a second one with its own form.
public class ObjectInspector : MonoBehaviour
{
    // The inspector's state machine:
    //   Hidden  - nothing inspected
    //   Showing - panel visible around 'target'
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
    [Tooltip("Show the other answers (difficulty, description...) between the object and the buttons.")]
    [SerializeField] private bool showDetails = true;
    [SerializeField] private int maxDetailCharacters = 180;
    [Tooltip("How much room to leave around the object when zooming back in after a move or a new form. " +
             "Bigger = object smaller on screen, more room for the name and buttons. Match ClickToZoom's Padding.")]
    [SerializeField] private float zoomPadding = 3f;

    [Header("Built UI (filled in by the Build UI button)")]
    [SerializeField] private GameObject panel;
    [Tooltip("Keeps the name above the object.")]
    [SerializeField] private WorldAnchoredUI titleAnchor;
    [Tooltip("Keeps the details and buttons below the object.")]
    [SerializeField] private WorldAnchoredUI actionsAnchor;
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text detailsText;
    [SerializeField] private Button editButton;
    [SerializeField] private Button moveButton;

    [Header("Events")]

    public UnityEvent OnAppear;
    public UnityEvent onCancelled;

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

        // A brand-new asteroid has no answers when the camera zooms in on it, so the panel
        // can't show then. Show it once its form is submitted instead.
        if (form != null) form.onSubmitted.AddListener(OnFormSubmitted);
    }

    void OnDestroy()
    {
        if (form != null) form.onSubmitted.RemoveListener(OnFormSubmitted);
    }

    void OnEnable()
    {
        if (isoCamera != null) isoCamera.FocusChanged += OnFocusChanged;
        if (manager != null) manager.MoveFinished += OnMoveFinished;
        GameState.Changed += OnGameModeChanged;
        OnAppear.Invoke();
    }

    void OnDisable()
    {
        if (isoCamera != null) isoCamera.FocusChanged -= OnFocusChanged;
        if (manager != null) manager.MoveFinished -= OnMoveFinished;
        GameState.Changed -= OnGameModeChanged;
        onCancelled.Invoke();
    }

    // ================= Reacting to the game =================

    // The camera zoomed in on something (or back home, when focus is null).
    private void OnFocusChanged(Transform focus)
    {
        ObjectFormData data = focus != null ? focus.GetComponentInParent<ObjectFormData>() : null;

        if (Matches(data)) Inspect(data);
        else Hide();
    }

    // The form was submitted: if the camera is looking at that object, show its panel.
    private void OnFormSubmitted(GameObject obj)
    {
        if (obj == null || isoCamera == null) return;

        Transform focused = isoCamera.FocusedObject;
        if (focused == null || !focused.IsChildOf(obj.transform)) return;

        ObjectFormData data = obj.GetComponent<ObjectFormData>();
        if (Matches(data)) Inspect(data);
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

        if (isoCamera != null && WorldBounds.TryGet(obj, out Transform focus, out Bounds bounds))
            isoCamera.FocusOn(focus, bounds, zoomPadding);
    }

    void Update()
    {
        // The inspected object was deleted
        if (state != InspectState.Hidden && target == null) Hide();
    }

    // ================= Showing and hiding =================

    private bool Matches(ObjectFormData data)
    {
        return data != null && (string.IsNullOrEmpty(formId) || data.formId == formId);
    }

    private void Inspect(ObjectFormData data)
    {
        if (panel == null)
        {
            Debug.LogWarning("ObjectInspector: no UI yet. Select this object and press 'Build UI' in the Inspector.", this);
            return;
        }

        target = data;
        Refresh();

        // Name above the object, buttons below it
        if (titleAnchor != null) titleAnchor.SetTarget(target.transform);
        if (actionsAnchor != null) actionsAnchor.SetTarget(target.transform);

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
        if (titleAnchor != null) titleAnchor.SetTarget(null);
        if (actionsAnchor != null) actionsAnchor.SetTarget(null);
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
        form.Open(target.gameObject);   // opens to the right of the object; this panel waits until it closes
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
}
