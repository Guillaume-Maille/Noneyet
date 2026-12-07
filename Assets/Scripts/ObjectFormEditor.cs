#if UNITY_EDITOR
// Editor tools for ObjectForm.
//
//   - A "Build UI" button in the ObjectForm Inspector: generates the panel from the Fields list
//     (heading, labels, text boxes, sliders with numbers, Submit button) and links it up.
//     Change the list and press it again to rebuild.
//   - Tools > Forms > Create Challenge Form In Scene: makes the "Identify the challenge" form
//     ready to go, under your Canvas.
//
// Put this file anywhere under Assets/ (the #if keeps it out of builds).
using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

[CustomEditor(typeof(ObjectForm))]
public class ObjectFormEditor : Editor
{
    // ---- Style (matches the "Identify the challenge" mock-up) ----
    // ObjectInspectorEditor uses these too, so all panels match.
    internal static readonly Color PanelColor       = Hex("0D3A52", 0.96f);
    internal static readonly Color BorderColor      = Hex("2C9BC4");
    internal static readonly Color HeadingColor     = Hex("19B4E3");
    internal static readonly Color LabelColor       = Hex("3CC0EA");
    internal static readonly Color FieldColor       = Hex("11506D");
    internal static readonly Color FieldFocusColor  = Hex("17648A");
    internal static readonly Color PlaceholderColor = Hex("2FA6D4", 0.8f);
    internal static readonly Color TextColor        = Hex("DFF6FF");
    internal static readonly Color TrackColor       = Hex("17506A");
    internal static readonly Color ErrorColor       = Hex("FF8080");

    const float PanelWidth = 560f;

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        EditorGUILayout.Space(10);
        if (GUILayout.Button("Build UI (rebuilds the panel from the Fields list)", GUILayout.Height(30)))
        {
            foreach (Object t in targets) Build((ObjectForm)t);
        }
        EditorGUILayout.HelpBox(
            "Rebuilding replaces the panel, so changes made by hand to it are lost. " +
            "To restyle every form at once, change the colours at the top of ObjectFormEditor.cs.",
            MessageType.None);
    }

    // =====================================================================
    // Create Challenge Form In Scene
    // =====================================================================

    [MenuItem("Tools/Forms/Create Challenge Form In Scene")]
    static void CreateChallengeForm()
    {
        CreateForm("ChallengeForm", "challenge", "IDENTIFY THE CHALLENGE", new List<FormField>
        {
            new FormField { id = "title", label = "Challenge title", type = FormFieldType.ShortText,
                            required = true, placeholder = "Give the challenge a short name" },
            new FormField { id = "difficulty", label = "Difficulty", type = FormFieldType.Slider,
                            sliderMin = 1, sliderMax = 5, sliderStart = 3 },
            new FormField { id = "description", label = "Challenge description", type = FormFieldType.LongText,
                            required = true, placeholder = "Describe the challenge..." },
        },
        manager => manager.onAsteroidPlaced, "On Asteroid Placed");
    }

    [MenuItem("Tools/Forms/Create Partner Form In Scene")]
    static void CreatePartnerForm()
    {
        CreateForm("PartnerForm", "partner", "IDENTIFY THE PARTNER", new List<FormField>
        {
            new FormField { id = "title", label = "Company name", type = FormFieldType.ShortText,
                            required = true, placeholder = "Who could help?" },
            new FormField { id = "partnership_type", label = "Type of partnership", type = FormFieldType.Options,
                            required = true, options = new List<string> { "Option A", "Option B", "Prospective" } },
            new FormField { id = "other_info", label = "Other information", type = FormFieldType.LongText,
                            required = false, placeholder = "Anything else about this partner..." },
        },
        manager => manager.onPartnerPlaced, "On Partner Placed");

        // The partner form replaces the old creation menu that used to open after placing a partner.
        var managerInScene = Object.FindAnyObjectByType<Manager>();
        if (managerInScene != null)
        {
            var so = new SerializedObject(managerInScene);
            SerializedProperty reopen = so.FindProperty("openCreationMenuAfterPartner");
            if (reopen != null) { reopen.boolValue = false; so.ApplyModifiedProperties(); }
        }
    }

    // Makes a form under the Canvas, builds its UI, and links it to one of Manager's "placed" events.
    // The title field should have the id "title": the inspect panel shows it as the heading.
    static void CreateForm(string objectName, string formId, string heading, List<FormField> fields,
                           System.Func<Manager, UnityEngine.Events.UnityEvent<GameObject>> placedEvent, string eventLabel)
    {
        Canvas canvas = FindOrCreateCanvas();
        EnsureEventSystem();

        var go = new GameObject(objectName, typeof(RectTransform));
        go.layer = LayerMask.NameToLayer("UI");
        Undo.RegisterCreatedObjectUndo(go, "Create " + objectName);
        go.transform.SetParent(canvas.transform, false);
        StretchFull((RectTransform)go.transform);

        var form = go.AddComponent<ObjectForm>();
        form.formId = formId;
        form.heading = heading;
        form.fields = fields;

        Build(form);

        // Hook it to Manager, so placing the object opens the form.
        var manager = Object.FindAnyObjectByType<Manager>();
        if (manager != null)
        {
            Undo.RecordObject(manager, "Create " + objectName);
            // A "dynamic" listener: Open gets the object that was just placed.
            UnityEditor.Events.UnityEventTools.AddPersistentListener(placedEvent(manager), form.Open);
            EditorUtility.SetDirty(manager);
            Debug.Log(objectName + " created and linked to Manager's " + eventLabel + ".", form);
        }
        else
        {
            Debug.Log(objectName + " created. No Manager in this scene: call form.Open(obj) yourself, " +
                      "or link it in Manager's " + eventLabel + " event.", form);
        }

        Selection.activeGameObject = go;
        EditorSceneManager.MarkSceneDirty(go.scene);
    }

    // =====================================================================
    // Build UI
    // =====================================================================

    static void Build(ObjectForm form)
    {
        if (form.GetComponentInParent<Canvas>() == null)
        {
            Debug.LogError("ObjectForm: put this object under a Canvas first, then press Build UI.", form);
            return;
        }

        var so = new SerializedObject(form);

        // Remove the old panel
        var oldPanel = so.FindProperty("panel").objectReferenceValue as GameObject;
        if (oldPanel != null) Undo.DestroyObjectImmediate(oldPanel);

        var tmp = new TMP_DefaultControls.Resources();

        // ---- Panel, centred on screen, grows to fit its contents ----
        RectTransform panel = MakeRect("Panel", form.transform);
        panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0.5f, 0.5f);
        panel.sizeDelta = new Vector2(PanelWidth, 0);
        panel.gameObject.AddComponent<Image>().color = PanelColor;
        AddBorder(panel.gameObject, BorderColor);

        var layout = panel.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(36, 36, 30, 30);
        layout.spacing = 8;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        panel.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        // Follows the object: to its right on screen (or its left if there's no room).
        var anchor = panel.gameObject.AddComponent<WorldAnchoredUI>();
        anchor.Configure(WorldAnchoredUI.Side.Right, 40f);

        // ---- Heading ----
        TMP_Text heading = MakeText("Heading", panel, form.heading, 32, FontStyles.Bold, HeadingColor, 60);
        heading.alignment = TextAlignmentOptions.Center;

        // ---- One block per field ----
        var fieldUIs = new List<FormFieldUI>();
        foreach (FormField field in form.fields)
        {
            MakeText(field.label + " Label", panel, field.label, 24, FontStyles.Normal, LabelColor, 34);

            var ui = new FormFieldUI { id = field.id };
            switch (field.type)
            {
                case FormFieldType.Slider:
                    ui.slider = MakeSlider(field, panel);
                    break;
                case FormFieldType.Options:
                    ui.toggles = MakeOptions(field, panel);
                    break;
                case FormFieldType.LongText:
                    ui.input = MakeInput(field, panel, tmp, 190, true);
                    break;
                default:
                    ui.input = MakeInput(field, panel, tmp, 52, false);
                    break;
            }
            fieldUIs.Add(ui);

            Spacer(panel, 10);
        }

        // ---- Error message (hidden until needed) ----
        TMP_Text error = MakeText("ErrorText", panel, "", 20, FontStyles.Italic, ErrorColor, 28);
        error.alignment = TextAlignmentOptions.Center;
        error.gameObject.SetActive(false);

        // ---- Submit button, centred ----
        RectTransform buttonRow = MakeRect("SubmitRow", panel);
        Layout(buttonRow.gameObject, 70);
        var row = buttonRow.gameObject.AddComponent<HorizontalLayoutGroup>();
        row.childAlignment = TextAnchor.MiddleCenter;
        row.childControlWidth = row.childControlHeight = false;

        GameObject submitGo = TMP_DefaultControls.CreateButton(tmp);
        submitGo.name = "SubmitButton";
        submitGo.layer = LayerMask.NameToLayer("UI");
        submitGo.transform.SetParent(buttonRow, false);
        ((RectTransform)submitGo.transform).sizeDelta = new Vector2(260, 56);

        Button submit = submitGo.GetComponent<Button>();
        submitGo.GetComponent<Image>().color = Hex("0F4561");
        AddBorder(submitGo, BorderColor);

        // Slightly dim normally, full brightness when hovered (the multiplier lifts it back up).
        ColorBlock buttonColors = Tint(new Color(0.72f, 0.72f, 0.72f), Color.white);
        buttonColors.pressedColor = new Color(0.85f, 0.85f, 0.85f);
        buttonColors.colorMultiplier = 1.4f;
        submit.colors = buttonColors;

        TMP_Text submitLabel = submitGo.GetComponentInChildren<TMP_Text>();
        submitLabel.text = "Submit";
        submitLabel.fontSize = 28;
        submitLabel.fontStyle = FontStyles.Bold;
        submitLabel.color = LabelColor;

        // ---- Link it all to the form ----
        so.FindProperty("panel").objectReferenceValue = panel.gameObject;
        so.FindProperty("panelAnchor").objectReferenceValue = anchor;
        so.FindProperty("headingText").objectReferenceValue = heading;
        so.FindProperty("submitButton").objectReferenceValue = submit;
        so.FindProperty("errorText").objectReferenceValue = error;

        SerializedProperty list = so.FindProperty("fieldUIs");
        list.arraySize = fieldUIs.Count;
        for (int i = 0; i < fieldUIs.Count; i++)
        {
            SerializedProperty element = list.GetArrayElementAtIndex(i);
            element.FindPropertyRelative("id").stringValue = fieldUIs[i].id;
            element.FindPropertyRelative("input").objectReferenceValue = fieldUIs[i].input;
            element.FindPropertyRelative("slider").objectReferenceValue = fieldUIs[i].slider;

            SerializedProperty toggles = element.FindPropertyRelative("toggles");
            List<Toggle> built = fieldUIs[i].toggles ?? new List<Toggle>();
            toggles.arraySize = built.Count;
            for (int t = 0; t < built.Count; t++)
                toggles.GetArrayElementAtIndex(t).objectReferenceValue = built[t];
        }
        so.ApplyModifiedProperties();

        Undo.RegisterCreatedObjectUndo(panel.gameObject, "Build Form UI");
        EditorSceneManager.MarkSceneDirty(form.gameObject.scene);
    }

    // ---- Field widgets ----

    static TMP_InputField MakeInput(FormField field, Transform parent, TMP_DefaultControls.Resources tmp, float height, bool multiLine)
    {
        GameObject go = TMP_DefaultControls.CreateInputField(tmp);
        go.name = field.id + " Input";
        go.layer = LayerMask.NameToLayer("UI");
        go.transform.SetParent(parent, false);
        Layout(go, height);

        var input = go.GetComponent<TMP_InputField>();
        go.GetComponent<Image>().color = Color.white;
        input.colors = Tint(FieldColor, FieldFocusColor);
        input.pointSize = 22;
        input.characterLimit = multiLine ? 2000 : 120;
        input.lineType = multiLine ? TMP_InputField.LineType.MultiLineNewline : TMP_InputField.LineType.SingleLine;

        input.textViewport.offsetMin = new Vector2(16, 10);
        input.textViewport.offsetMax = new Vector2(-16, -10);

        input.textComponent.color = TextColor;
        input.textComponent.alignment = multiLine ? TextAlignmentOptions.TopLeft : TextAlignmentOptions.MidlineLeft;

        if (input.placeholder is TMP_Text placeholder)
        {
            placeholder.text = field.placeholder;
            placeholder.color = PlaceholderColor;
            placeholder.fontStyle = FontStyles.Italic;
            placeholder.alignment = input.textComponent.alignment;
        }
        return input;
    }

    // Round "pick one" buttons, one per option, indented under the label (like the partner mock-up).
    static List<Toggle> MakeOptions(FormField field, Transform parent)
    {
        RectTransform block = MakeRect(field.id + " Options", parent);
        var column = block.gameObject.AddComponent<VerticalLayoutGroup>();
        column.padding = new RectOffset(40, 0, 2, 2);
        column.spacing = 6;
        column.childControlWidth = column.childControlHeight = true;
        column.childForceExpandWidth = true;
        column.childForceExpandHeight = false;

        var group = block.gameObject.AddComponent<ToggleGroup>();
        group.allowSwitchOff = true;   // so nothing is picked until the player picks

        var toggles = new List<Toggle>();
        foreach (string option in field.options)
        {
            RectTransform row = MakeRect(option + " Option", block);
            Layout(row.gameObject, 34);

            // The box (also what the player clicks)
            RectTransform box = MakeRect("Box", row);
            box.anchorMin = box.anchorMax = box.pivot = new Vector2(0f, 0.5f);
            box.anchoredPosition = Vector2.zero;
            box.sizeDelta = new Vector2(22, 22);
            var boxImage = box.gameObject.AddComponent<Image>();
            boxImage.color = Color.white;

            // The dot inside it when picked
            RectTransform check = MakeRect("Check", box);
            check.anchorMin = Vector2.zero;
            check.anchorMax = Vector2.one;
            check.offsetMin = new Vector2(5, 5);
            check.offsetMax = new Vector2(-5, -5);
            var checkImage = check.gameObject.AddComponent<Image>();
            checkImage.color = LabelColor;
            checkImage.raycastTarget = false;

            TMP_Text label = MakeText("Label", row, option, 22, FontStyles.Italic, PlaceholderColor, 0);
            Object.DestroyImmediate(label.GetComponent<LayoutElement>());
            var labelRt = label.rectTransform;
            labelRt.anchorMin = new Vector2(0, 0);
            labelRt.anchorMax = new Vector2(1, 1);
            labelRt.offsetMin = new Vector2(36, 0);
            labelRt.offsetMax = Vector2.zero;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.raycastTarget = true;   // clicking the text picks the option too

            var toggle = row.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = boxImage;
            toggle.graphic = checkImage;
            toggle.colors = Tint(FieldColor, FieldFocusColor);
            toggle.group = group;
            toggle.isOn = false;

            toggles.Add(toggle);
        }
        return toggles;
    }

    static Slider MakeSlider(FormField field, Transform parent)
    {
        // A block holding the slider and the numbers under it
        RectTransform block = MakeRect(field.id + " Slider Block", parent);
        Layout(block.gameObject, 60);

        GameObject sliderGo = DefaultControls.CreateSlider(new DefaultControls.Resources());
        sliderGo.name = field.id + " Slider";
        SetLayerRecursive(sliderGo, LayerMask.NameToLayer("UI"));
        sliderGo.transform.SetParent(block, false);

        var sliderRt = (RectTransform)sliderGo.transform;
        sliderRt.anchorMin = new Vector2(0, 1);
        sliderRt.anchorMax = new Vector2(1, 1);
        sliderRt.pivot = new Vector2(0.5f, 1);
        sliderRt.anchoredPosition = Vector2.zero;
        sliderRt.sizeDelta = new Vector2(0, 22);

        var slider = sliderGo.GetComponent<Slider>();
        slider.wholeNumbers = true;
        slider.minValue = field.sliderMin;
        slider.maxValue = Mathf.Max(field.sliderMax, field.sliderMin + 1);
        slider.value = Mathf.Clamp(field.sliderStart, slider.minValue, slider.maxValue);

        SetImageColor(sliderGo.transform, "Background", TrackColor);
        SetImageColor(sliderGo.transform, "Fill Area/Fill", BorderColor);
        SetImageColor(sliderGo.transform, "Handle Slide Area/Handle", LabelColor);

        // Numbers under the slider, each lined up with its handle position.
        // (The handle area is inset 10 px on each side.)
        int min = (int)slider.minValue, max = (int)slider.maxValue;
        for (int n = min; n <= max; n++)
        {
            float t = (float)(n - min) / (max - min);
            TMP_Text number = MakeText(n.ToString(), block, n.ToString(), 20, FontStyles.Italic, LabelColor, 0);
            var rt = number.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(t, 0);
            rt.pivot = new Vector2(0.5f, 0);
            rt.anchoredPosition = new Vector2(Mathf.Lerp(10, -10, t), 0);
            rt.sizeDelta = new Vector2(40, 30);
            number.alignment = TextAlignmentOptions.Center;
        }

        return slider;
    }

    // ---- Small helpers ----

    internal static RectTransform MakeRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = LayerMask.NameToLayer("UI");
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    internal static TMP_Text MakeText(string name, Transform parent, string text, float size, FontStyles style, Color color, float height)
    {
        RectTransform rt = MakeRect(name, parent);
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        t.text = text;
        t.fontSize = size;
        t.fontStyle = style;
        t.color = color;
        t.alignment = TextAlignmentOptions.BottomLeft;
        Layout(rt.gameObject, height);
        return t;
    }

    internal static void Layout(GameObject go, float height)
    {
        var le = go.AddComponent<LayoutElement>();
        le.minHeight = height;
        le.preferredHeight = height;
    }

    static void Spacer(Transform parent, float height)
    {
        Layout(MakeRect("Space", parent).gameObject, height);
    }

    // A 2 px outline around an Image, used as the border.
    internal static void AddBorder(GameObject go, Color color)
    {
        var outline = go.AddComponent<Outline>();
        outline.effectColor = color;
        outline.effectDistance = new Vector2(2, -2);
    }

    // Colour tint: normal colour, and a lighter one when hovered / selected / pressed.
    internal static ColorBlock Tint(Color normal, Color active)
    {
        ColorBlock c = ColorBlock.defaultColorBlock;
        c.normalColor = normal;
        c.highlightedColor = active;
        c.selectedColor = active;
        c.pressedColor = active;
        c.disabledColor = normal * 0.6f;
        c.colorMultiplier = 1f;
        c.fadeDuration = 0.08f;
        return c;
    }

    static void SetImageColor(Transform root, string path, Color color)
    {
        Transform t = root.Find(path);
        if (t != null && t.TryGetComponent(out Image image)) image.color = color;
    }

    static void SetLayerRecursive(GameObject go, int layer)
    {
        foreach (Transform t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
    }

    static void StretchFull(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    internal static Color Hex(string hex, float alpha = 1f)
    {
        ColorUtility.TryParseHtmlString("#" + hex, out Color c);
        c.a = alpha;
        return c;
    }

    internal static Canvas FindOrCreateCanvas()
    {
        var canvas = Object.FindAnyObjectByType<Canvas>();
        if (canvas != null) return canvas;

        var go = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Undo.RegisterCreatedObjectUndo(go, "Create Canvas");
        canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;

        var scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        return canvas;
    }

    internal static void EnsureEventSystem()
    {
        if (Object.FindAnyObjectByType<EventSystem>() != null) return;
        var go = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        Undo.RegisterCreatedObjectUndo(go, "Create EventSystem");
    }
}
#endif
