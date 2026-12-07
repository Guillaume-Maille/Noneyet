using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Options = pick one from a list (e.g. "Type of partnership"). Keep new types at the END of this list,
// because Unity saves the type as a number.
public enum FormFieldType { ShortText, LongText, Slider, Options }

// One question on the form. Edit the list in the Inspector, then press "Build UI".
[System.Serializable]
public class FormField
{
    [Tooltip("Short name used in the saved data, e.g. 'title'.")]
    public string id = "field";
    [Tooltip("The label shown above the field.")]
    public string label = "Field";
    public FormFieldType type = FormFieldType.ShortText;
    [Tooltip("Text and Options fields: the player can't submit while this is empty / nothing is picked.")]
    public bool required = true;
    [Tooltip("Text fields only: grey hint text in the empty box.")]
    public string placeholder = "";

    [Header("Slider only")]
    public int sliderMin = 1;
    public int sliderMax = 5;
    public int sliderStart = 3;

    [Header("Options only")]
    [Tooltip("The choices shown as round buttons. The picked text is what gets saved.")]
    public List<string> options = new List<string>();
}

// Links a field to the UI that was built for it. Filled in by "Build UI".
[System.Serializable]
public class FormFieldUI
{
    public string id;
    public TMP_InputField input;
    public Slider slider;
    public List<Toggle> toggles = new List<Toggle>();   // Options fields: one per option
}

// A pop-up form that collects information about an object, e.g. "Identify the challenge"
// for an asteroid. Open it with Open(theObject), for example from Manager's On Asteroid Placed event.
//
//   Submit - saves the answers onto the object (ObjectFormData) and into the session's data file
//   Escape - cancels; a brand-new object is removed again (so no asteroid is left without a challenge)
//
// While open, GameState is InForm, so typing doesn't move the camera or start placing.
//
// The panel sits to the right of the object on screen (WorldAnchoredUI), and the camera zooms
// in on the object first if it isn't already. After Submit, the object is told its answers
// changed (ObjectFormData.NotifyChanged), so e.g. AsteroidAppearance can update it.
public class ObjectForm : MonoBehaviour
{
    // The form's own small state machine.
    private enum FormState { Hidden, Editing }

    [Header("What the form asks")]
    [Tooltip("Used in the saved data: each submitted object becomes challenge_1, challenge_2...")]
    public string formId = "challenge";
    public string heading = "IDENTIFY THE CHALLENGE";
    public List<FormField> fields = new List<FormField>();

    [Header("Behaviour")]
    [Tooltip("Escape closes the form without saving.")]
    [SerializeField] private bool allowCancel = true;
    [Tooltip("If the form is cancelled for an object that has never been filled in, remove that object.")]
    [SerializeField] private bool removeNewObjectOnCancel = true;

    [Header("Camera")]
    [Tooltip("Zoom the camera in on the object when the form opens (unless it's already zoomed in on it).")]
    [SerializeField] private bool zoomToObject = true;
    [Tooltip("How much room to leave around the object. Bigger = object smaller on screen, more room for the panel.")]
    [SerializeField] private float zoomPadding = 3f;
    [Tooltip("Found automatically if empty.")]
    [SerializeField] private IsometricCamera isoCamera;

    [Header("Built UI (filled in by the Build UI button)")]
    [SerializeField] private GameObject panel;
    [Tooltip("Keeps the panel to the right of the object on screen.")]
    [SerializeField] private WorldAnchoredUI panelAnchor;
    [SerializeField] private TMP_Text headingText;
    [SerializeField] private List<FormFieldUI> fieldUIs = new List<FormFieldUI>();
    [SerializeField] private Button submitButton;
    [SerializeField] private TMP_Text errorText;

    [Header("Events")]
    public UnityEvent<GameObject> onSubmitted;
    public UnityEvent onCancelled;

    private FormState state = FormState.Hidden;
    private GameObject target;
    private bool targetIsNew;
    private float openedAt;
    private int submittedCount;

    public bool IsOpen => state == FormState.Editing;

    void Awake()
    {
        if (isoCamera == null) isoCamera = FindAnyObjectByType<IsometricCamera>();
        if (panel != null) panel.SetActive(false);
        if (submitButton != null) submitButton.onClick.AddListener(Submit);
        SetError("");
    }

    // ================= Opening and closing =================

    // Opens the form for an object. If the object was filled in before, its answers are
    // shown so they can be edited. Can also be used with no object (from a Button).
    public void Open(GameObject forObject)
    {
        if (state == FormState.Editing) return;
        if (panel == null)
        {
            Debug.LogWarning("ObjectForm: no UI yet. Select this object and press 'Build UI' in the Inspector.", this);
            return;
        }

        target = forObject;
        ObjectFormData existing = target != null ? target.GetComponent<ObjectFormData>() : null;
        targetIsNew = existing == null;

        if (headingText != null) headingText.text = heading;
        FillFields(existing);
        SetError("");

        panel.SetActive(true);
        state = FormState.Editing;
        openedAt = Time.unscaledTime;
        GameState.Set(GameMode.InForm);

        // Sit next to the object (or in the middle of the screen if there isn't one)
        if (panelAnchor != null) panelAnchor.SetTarget(target != null ? target.transform : null);
        if (zoomToObject && target != null) ZoomTo(target);

        SelectField(0);
    }

    public void Submit()
    {
        if (state != FormState.Editing) return;

        // Check required fields first
        var missing = new List<string>();
        foreach (FormField field in fields)
        {
            if (field.required && field.type != FormFieldType.Slider && string.IsNullOrWhiteSpace(ReadValue(field)))
                missing.Add(field.label);
        }
        if (missing.Count > 0)
        {
            SetError("Please fill in: " + string.Join(", ", missing));
            return;
        }

        ObjectFormData data = null;
        if (target != null)
        {
            data = target.GetComponent<ObjectFormData>();
            if (data == null) data = target.AddComponent<ObjectFormData>();
        }

        // Editing an object keeps its number; a new one gets the next number.
        string entryId = data != null && !string.IsNullOrEmpty(data.entryId)
            ? data.entryId
            : formId + "_" + (++submittedCount);

        float seconds = Time.unscaledTime - openedAt;

        foreach (FormField field in fields)
        {
            string value = ReadValue(field);
            DialogueResponseLog.RecordValue(entryId, field.id, "Form", field.label, value, seconds);
            if (data != null) data.Set(field.id, value);
        }

        if (data != null)
        {
            data.formId = formId;
            data.entryId = entryId;
        }

        GameObject submittedObject = target;
        Close();

        // Let the object change itself based on the answers (e.g. AsteroidAppearance).
        if (data != null) data.NotifyChanged();
        onSubmitted.Invoke(submittedObject);
    }

    public void Cancel()
    {
        if (state != FormState.Editing) return;

        if (targetIsNew && removeNewObjectOnCancel && target != null) Destroy(target);

        Close();
        onCancelled.Invoke();
    }

    private void Close()
    {
        state = FormState.Hidden;
        panel.SetActive(false);
        target = null;

        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        if (GameState.Is(GameMode.InForm)) GameState.Set(GameMode.Exploring);
    }

    private void ZoomTo(GameObject obj)
    {
        if (isoCamera == null) return;

        // Already looking at it (e.g. Edit Information from the inspect panel): leave the camera alone.
        Transform focused = isoCamera.FocusedObject;
        if (focused != null && focused.IsChildOf(obj.transform)) return;

        if (WorldBounds.TryGet(obj, out Transform focus, out Bounds bounds))
            isoCamera.FocusOn(focus, bounds, zoomPadding);
    }

    // ================= Fields =================

    private FormFieldUI FindUI(string id)
    {
        foreach (FormFieldUI ui in fieldUIs)
        {
            if (ui != null && ui.id == id) return ui;
        }
        return null;
    }

    private string ReadValue(FormField field)
    {
        FormFieldUI ui = FindUI(field.id);
        if (ui == null) return "";

        if (field.type == FormFieldType.Slider)
            return ui.slider != null ? Mathf.RoundToInt(ui.slider.value).ToString() : "";

        if (field.type == FormFieldType.Options)
        {
            for (int i = 0; i < ui.toggles.Count && i < field.options.Count; i++)
            {
                if (ui.toggles[i] != null && ui.toggles[i].isOn) return field.options[i];
            }
            return "";
        }

        // (Tab is used to jump between fields, so remove any tab characters it typed.)
        return ui.input != null ? ui.input.text.Replace("\t", "").Trim() : "";
    }

    // Empty fields for a new object, or its saved answers for an existing one.
    private void FillFields(ObjectFormData existing)
    {
        foreach (FormField field in fields)
        {
            FormFieldUI ui = FindUI(field.id);
            if (ui == null) continue;

            bool hasSaved = existing != null && existing.Has(field.id);
            string saved = hasSaved ? existing.Get(field.id) : "";

            if (field.type == FormFieldType.Slider && ui.slider != null)
            {
                ui.slider.value = hasSaved && float.TryParse(saved, out float v) ? v : field.sliderStart;
            }
            else if (field.type == FormFieldType.Options)
            {
                // Nothing picked for a new object; the saved choice when editing.
                for (int i = 0; i < ui.toggles.Count; i++)
                {
                    if (ui.toggles[i] == null) continue;
                    ui.toggles[i].SetIsOnWithoutNotify(hasSaved && i < field.options.Count && field.options[i] == saved);
                }
            }
            else if (ui.input != null)
            {
                ui.input.text = saved;
            }
        }
    }

    // Puts the cursor in the text field at (or after) this position in the list.
    private void SelectField(int startIndex)
    {
        for (int i = 0; i < fieldUIs.Count; i++)
        {
            FormFieldUI ui = fieldUIs[(startIndex + i) % fieldUIs.Count];
            if (ui != null && ui.input != null)
            {
                ui.input.Select();
                ui.input.ActivateInputField();
                return;
            }
        }
    }

    private int SelectedFieldIndex()
    {
        if (EventSystem.current == null) return -1;
        GameObject selected = EventSystem.current.currentSelectedGameObject;

        for (int i = 0; i < fieldUIs.Count; i++)
        {
            FormFieldUI ui = fieldUIs[i];
            if (ui == null) continue;
            if ((ui.input != null && ui.input.gameObject == selected) ||
                (ui.slider != null && ui.slider.gameObject == selected))
                return i;
        }
        return -1;
    }

    private void SetError(string message)
    {
        if (errorText == null) return;
        errorText.text = message;
        errorText.gameObject.SetActive(!string.IsNullOrEmpty(message));
    }

    // ================= Input =================

    void Update()
    {
        if (state != FormState.Editing || Keyboard.current == null) return;

        if (allowCancel && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            Cancel();
            return;
        }

        // Tab jumps to the next text field
        if (Keyboard.current.tabKey.wasPressedThisFrame)
        {
            SelectField(SelectedFieldIndex() + 1);
        }
    }
}
