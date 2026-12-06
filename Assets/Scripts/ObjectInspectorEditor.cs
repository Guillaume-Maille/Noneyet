#if UNITY_EDITOR
// Editor tools for ObjectInspector (the panel that appears after zooming in on an asteroid).
//
//   - A "Build UI" button in the ObjectInspector Inspector: builds the panel
//     (name, picture, details, Edit information and Move buttons) and links it up.
//   - Tools > Forms > Create Inspect Panel In Scene: does all of that for challenges in one click.
//
// Uses the colours and helpers from ObjectFormEditor.cs, so the panels all match.
// Put this file anywhere under Assets/ (the #if keeps it out of builds).
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using F = ObjectFormEditor;   // shorter name for the shared style helpers

[CustomEditor(typeof(ObjectInspector))]
public class ObjectInspectorEditor : Editor
{
    // Sizes at 1920 x 1080, matching the mock-up.
    const float PanelWidth = 600f;
    const float IconWidth = 290f;
    const float IconHeight = 275f;
    const float ButtonHeight = 90f;

    static readonly Color IconBoxColor = F.Hex("1E6E8F", 0.55f);
    static readonly Color ButtonColor  = F.Hex("13506E", 0.9f);

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        EditorGUILayout.Space(10);
        if (GUILayout.Button("Build UI (rebuilds the panel)", GUILayout.Height(30)))
        {
            foreach (Object t in targets) Build((ObjectInspector)t);
        }
        EditorGUILayout.HelpBox(
            "Rebuilding replaces the panel, so changes made by hand to it are lost. " +
            "Colours are shared with the forms (top of ObjectFormEditor.cs).",
            MessageType.None);
    }

    [MenuItem("Tools/Forms/Create Inspect Panel In Scene")]
    static void CreateInspectPanel()
    {
        Canvas canvas = F.FindOrCreateCanvas();
        F.EnsureEventSystem();

        var go = new GameObject("ChallengeInspector", typeof(RectTransform));
        go.layer = LayerMask.NameToLayer("UI");
        Undo.RegisterCreatedObjectUndo(go, "Create Inspect Panel");
        go.transform.SetParent(canvas.transform, false);

        var rt = (RectTransform)go.transform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;

        var inspector = go.AddComponent<ObjectInspector>();
        Build(inspector);

        // Link the challenge form, Manager and camera now, so it's visible in the Inspector.
        var so = new SerializedObject(inspector);
        so.FindProperty("isoCamera").objectReferenceValue = Object.FindAnyObjectByType<IsometricCamera>();
        so.FindProperty("manager").objectReferenceValue = Object.FindAnyObjectByType<Manager>();
        foreach (ObjectForm form in Object.FindObjectsByType<ObjectForm>(FindObjectsSortMode.None))
        {
            if (form.formId == "challenge") { so.FindProperty("form").objectReferenceValue = form; break; }
        }
        so.ApplyModifiedProperties();

        if (so.FindProperty("form").objectReferenceValue == null)
            Debug.LogWarning("Inspect panel created, but there's no challenge form in this scene yet. " +
                             "Use Tools > Forms > Create Challenge Form In Scene, or Edit Information will be hidden.", inspector);

        Selection.activeGameObject = go;
        EditorSceneManager.MarkSceneDirty(go.scene);
    }

    static void Build(ObjectInspector inspector)
    {
        if (inspector.GetComponentInParent<Canvas>() == null)
        {
            Debug.LogError("ObjectInspector: put this object under a Canvas first, then press Build UI.", inspector);
            return;
        }

        var so = new SerializedObject(inspector);

        var oldPanel = so.FindProperty("panel").objectReferenceValue as GameObject;
        if (oldPanel != null) Undo.DestroyObjectImmediate(oldPanel);

        var tmp = new TMP_DefaultControls.Resources();

        // ---- Column on the left of the screen, no background (like the mock-up) ----
        RectTransform panel = F.MakeRect("Panel", inspector.transform);
        panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0f, 0.5f);
        panel.anchoredPosition = new Vector2(180f, 40f);
        panel.sizeDelta = new Vector2(PanelWidth, 0f);

        var layout = panel.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 22;
        layout.childAlignment = TextAnchor.UpperCenter;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        panel.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        // ---- Name ----
        TMP_Text title = F.MakeText("Title", panel, "Name of challenge", 52, FontStyles.Normal, F.HeadingColor, 70);
        title.alignment = TextAlignmentOptions.Center;
        title.overflowMode = TextOverflowModes.Ellipsis;

        // ---- Picture in a tinted box, centred ----
        RectTransform iconRow = F.MakeRect("IconRow", panel);
        F.Layout(iconRow.gameObject, IconHeight);
        var row = iconRow.gameObject.AddComponent<HorizontalLayoutGroup>();
        row.childAlignment = TextAnchor.MiddleCenter;
        row.childControlWidth = row.childControlHeight = false;

        RectTransform iconBox = F.MakeRect("IconBox", iconRow);
        iconBox.sizeDelta = new Vector2(IconWidth, IconHeight);
        iconBox.gameObject.AddComponent<Image>().color = IconBoxColor;

        RectTransform iconRt = F.MakeRect("Icon", iconBox);
        iconRt.anchorMin = Vector2.zero;
        iconRt.anchorMax = Vector2.one;
        iconRt.offsetMin = new Vector2(12, 12);
        iconRt.offsetMax = new Vector2(-12, -12);
        var icon = iconRt.gameObject.AddComponent<Image>();
        icon.preserveAspect = true;
        icon.raycastTarget = false;
        icon.enabled = false;   // turned on when there's a picture

        // ---- Details (other answers), grows with the text ----
        RectTransform detailsRt = F.MakeRect("Details", panel);
        var details = detailsRt.gameObject.AddComponent<TextMeshProUGUI>();
        details.text = "<b>Difficulty:</b> 3 / 5\n<b>Challenge description:</b> ...";
        details.fontSize = 26;
        details.color = F.TextColor;
        details.alignment = TextAlignmentOptions.TopLeft;
        details.richText = true;

        // ---- Buttons ----
        Button edit = MakeButton("EditButton", panel, "Edit information", tmp);
        Button move = MakeButton("MoveButton", panel, "Move", tmp);

        // ---- Link it all ----
        so.FindProperty("panel").objectReferenceValue = panel.gameObject;
        so.FindProperty("titleText").objectReferenceValue = title;
        so.FindProperty("iconImage").objectReferenceValue = icon;
        so.FindProperty("detailsText").objectReferenceValue = details;
        so.FindProperty("editButton").objectReferenceValue = edit;
        so.FindProperty("moveButton").objectReferenceValue = move;
        so.ApplyModifiedProperties();

        Undo.RegisterCreatedObjectUndo(panel.gameObject, "Build Inspect Panel");
        EditorSceneManager.MarkSceneDirty(inspector.gameObject.scene);
    }

    static Button MakeButton(string name, Transform parent, string label, TMP_DefaultControls.Resources tmp)
    {
        GameObject go = TMP_DefaultControls.CreateButton(tmp);
        go.name = name;
        go.layer = LayerMask.NameToLayer("UI");
        go.transform.SetParent(parent, false);
        F.Layout(go, ButtonHeight);

        go.GetComponent<Image>().color = ButtonColor;
        F.AddBorder(go, F.BorderColor);

        // Slightly dim normally, brighter when hovered (same feel as the form's Submit button).
        var button = go.GetComponent<Button>();
        ColorBlock colors = F.Tint(new Color(0.75f, 0.75f, 0.75f), Color.white);
        colors.pressedColor = new Color(0.85f, 0.85f, 0.85f);
        colors.colorMultiplier = 1.35f;
        button.colors = colors;

        TMP_Text text = go.GetComponentInChildren<TMP_Text>();
        text.text = label;
        text.fontSize = 44;
        text.color = F.LabelColor;
        text.alignment = TextAlignmentOptions.Center;

        return button;
    }
}
#endif
