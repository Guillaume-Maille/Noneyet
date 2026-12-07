#if UNITY_EDITOR
// Editor tools for ObjectInspector (the panel that appears after zooming in on an asteroid).
//
//   - A "Build UI" button in the ObjectInspector Inspector: builds the panel around the 3D object
//     (name above it; details, Edit information and Move below it) and links it up.
//   - Tools > Forms > Create Challenge / Partner Inspect Panel In Scene: does all of that in one click.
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
    // Sizes at 1920 x 1080, matching the mock-up. The 3D object itself takes the place of the picture.
    const float PanelWidth = 600f;
    const float ButtonHeight = 90f;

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

    [MenuItem("Tools/Forms/Create Challenge Inspect Panel In Scene")]
    static void CreateChallengeInspectPanel()
    {
        CreateInspectPanel("ChallengeInspector", "challenge", true);
    }

    [MenuItem("Tools/Forms/Create Partner Inspect Panel In Scene")]
    static void CreatePartnerInspectPanel()
    {
        CreateInspectPanel("PartnerInspector", "partner", false);
    }

    // formId must match the form it belongs to (Tools > Forms > Create ... Form makes "challenge" and "partner").
    static void CreateInspectPanel(string objectName, string formId, bool keepInAsteroidRing)
    {
        Canvas canvas = F.FindOrCreateCanvas();
        F.EnsureEventSystem();

        var go = new GameObject(objectName, typeof(RectTransform));
        go.layer = LayerMask.NameToLayer("UI");
        Undo.RegisterCreatedObjectUndo(go, "Create " + objectName);
        go.transform.SetParent(canvas.transform, false);

        var rt = (RectTransform)go.transform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;

        var inspector = go.AddComponent<ObjectInspector>();
        Build(inspector);

        // Link the form, Manager and camera now, so it's visible in the Inspector.
        var so = new SerializedObject(inspector);
        so.FindProperty("formId").stringValue = formId;
        so.FindProperty("keepInAsteroidRing").boolValue = keepInAsteroidRing;
        so.FindProperty("isoCamera").objectReferenceValue = Object.FindAnyObjectByType<IsometricCamera>();
        so.FindProperty("manager").objectReferenceValue = Object.FindAnyObjectByType<Manager>();
        foreach (ObjectForm form in Object.FindObjectsByType<ObjectForm>(FindObjectsSortMode.None))
        {
            if (form.formId == formId) { so.FindProperty("form").objectReferenceValue = form; break; }
        }
        so.ApplyModifiedProperties();

        if (so.FindProperty("form").objectReferenceValue == null)
            Debug.LogWarning(objectName + " created, but there's no form with Form Id '" + formId + "' in this scene yet. " +
                             "Make the form first (Tools > Forms), or Edit Information will be hidden.", inspector);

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

        // ---- A full-screen holder that's turned on and off. The two groups inside it follow the object. ----
        RectTransform panel = F.MakeRect("Panel", inspector.transform);
        panel.anchorMin = Vector2.zero;
        panel.anchorMax = Vector2.one;
        panel.offsetMin = panel.offsetMax = Vector2.zero;

        // ---- Above the object: the name ----
        RectTransform titleGroup = MakeGroup("TitleGroup (above object)", panel, WorldAnchoredUI.Side.Above, 24f,
                                             out WorldAnchoredUI titleAnchor);
        TMP_Text title = F.MakeText("Title", titleGroup, "Name of challenge", 52, FontStyles.Normal, F.HeadingColor, 70);
        title.alignment = TextAlignmentOptions.Center;
        title.overflowMode = TextOverflowModes.Ellipsis;

        // ---- Below the object: details, then the buttons ----
        RectTransform actionsGroup = MakeGroup("ActionsGroup (below object)", panel, WorldAnchoredUI.Side.Below, 30f,
                                               out WorldAnchoredUI actionsAnchor);

        RectTransform detailsRt = F.MakeRect("Details", actionsGroup);
        var details = detailsRt.gameObject.AddComponent<TextMeshProUGUI>();
        details.text = "<b>Difficulty:</b> 3 / 5\n<b>Challenge description:</b> ...";
        details.fontSize = 26;
        details.color = F.TextColor;
        details.alignment = TextAlignmentOptions.Top;
        details.richText = true;

        Button edit = MakeButton("EditButton", actionsGroup, "Edit information", tmp);
        Button move = MakeButton("MoveButton", actionsGroup, "Move", tmp);

        // ---- Link it all ----
        so.FindProperty("panel").objectReferenceValue = panel.gameObject;
        so.FindProperty("titleAnchor").objectReferenceValue = titleAnchor;
        so.FindProperty("actionsAnchor").objectReferenceValue = actionsAnchor;
        so.FindProperty("titleText").objectReferenceValue = title;
        so.FindProperty("detailsText").objectReferenceValue = details;
        so.FindProperty("editButton").objectReferenceValue = edit;
        so.FindProperty("moveButton").objectReferenceValue = move;
        so.ApplyModifiedProperties();

        Undo.RegisterCreatedObjectUndo(panel.gameObject, "Build Inspect Panel");
        EditorSceneManager.MarkSceneDirty(inspector.gameObject.scene);
    }

    // A column that grows to fit its contents and keeps itself next to the object.
    static RectTransform MakeGroup(string name, Transform parent, WorldAnchoredUI.Side side, float gap,
                                   out WorldAnchoredUI anchor)
    {
        RectTransform group = F.MakeRect(name, parent);
        group.anchorMin = group.anchorMax = group.pivot = new Vector2(0.5f, 0.5f);
        group.sizeDelta = new Vector2(PanelWidth, 0f);

        var layout = group.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 20;
        layout.childAlignment = TextAnchor.UpperCenter;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        group.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        anchor = group.gameObject.AddComponent<WorldAnchoredUI>();
        anchor.Configure(side, gap);
        return group;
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
