#if UNITY_EDITOR
// Editor tools for the dialogue system. Menu: Tools > Dialogue > ...
//
//   Create Dialogue UI In Scene     - builds the whole dialogue box (faces, text, choices, answer box)
//                                     with anchors set, and links it to a DialogueManager
//   New Example Conversation        - a conversation asset using every line type, to copy from
//   New 'Done With Challenges' Conv. - Larry's "any more challenges? / anyone to help?" conversation
//   Check Conversations             - finds broken Go To links, duplicate ids, empty choices...
//   Open Responses Folder           - where the players' answers are saved
//   Combine Response Files...       - merges every session_*.csv in a folder into one file
//
// Put this file anywhere under Assets/ (the #if keeps it out of builds).
using System.IO;
using System.Linq;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

public static class DialogueEditorTools
{
    const string Root = "Tools/Dialogue/";
    const string DialogueFolder = "Assets/Dialogue";
    const string ChoicePrefabPath = DialogueFolder + "/ChoiceButton.prefab";

    // =====================================================================
    // Create Dialogue UI In Scene
    // =====================================================================

    [MenuItem(Root + "Create Dialogue UI In Scene")]
    static void CreateDialogueUI()
    {
        var existingManager = Object.FindAnyObjectByType<DialogueManager>();
        if (existingManager != null &&
            !EditorUtility.DisplayDialog("Create Dialogue UI",
                "This scene already has a DialogueManager. Build a new dialogue box and link it to that DialogueManager?",
                "Build new UI", "Cancel"))
        {
            return;
        }

        Canvas canvas = FindOrCreateCanvas();
        EnsureEventSystem();

        var tmp = new TMP_DefaultControls.Resources();

        // ---- The box along the bottom of the screen ----
        RectTransform group = MakeImage("DialogueGroup", canvas.transform, new Color(0.08f, 0.08f, 0.12f, 0.92f));
        Stretch(group, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0));
        group.offsetMin = new Vector2(50, 30);
        group.offsetMax = new Vector2(-50, 310);

        Image leftPortrait = MakeImage("LeftPortrait", group, Color.white).GetComponent<Image>();
        Place(leftPortrait.rectTransform, new Vector2(0, 0), new Vector2(20, 20), new Vector2(240, 240));
        leftPortrait.preserveAspect = true;

        Image rightPortrait = MakeImage("RightPortrait", group, Color.white).GetComponent<Image>();
        Place(rightPortrait.rectTransform, new Vector2(1, 0), new Vector2(-20, 20), new Vector2(240, 240));
        rightPortrait.preserveAspect = true;
        rightPortrait.gameObject.SetActive(false);

        TMP_Text nameText = MakeText("NameText", group, "Name", 36, FontStyles.Bold);
        Place(nameText.rectTransform, new Vector2(0, 1), new Vector2(280, -20), new Vector2(600, 50));

        TMP_Text dialogueText = MakeText("DialogueText", group, "Dialogue text goes here.", 30, FontStyles.Normal);
        Stretch(dialogueText.rectTransform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
        dialogueText.rectTransform.offsetMin = new Vector2(280, 30);
        dialogueText.rectTransform.offsetMax = new Vector2(-280, -80);
        dialogueText.overflowMode = TextOverflowModes.Ellipsis;

        TMP_Text continueText = MakeText("ContinueIndicator", group, "SPACE >", 22, FontStyles.Bold);
        Place(continueText.rectTransform, new Vector2(1, 0), new Vector2(-290, 20), new Vector2(140, 40));
        continueText.alignment = TextAlignmentOptions.BottomRight;

        // ---- Choice buttons appear in a column just above the box ----
        RectTransform choiceGroup = MakeRect("ChoiceGroup", group);
        Place(choiceGroup, new Vector2(0.5f, 1), new Vector2(0, 20), new Vector2(800, 0));
        choiceGroup.pivot = new Vector2(0.5f, 0);
        var layout = choiceGroup.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 10;
        layout.childAlignment = TextAnchor.LowerCenter;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        choiceGroup.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        Button choicePrefab = GetOrCreateChoiceButtonPrefab(tmp);

        // ---- Answer box for typed answers, also just above the box ----
        RectTransform questionGroup = MakeImage("QuestionGroup", group, new Color(0.08f, 0.08f, 0.12f, 0.92f));
        Place(questionGroup, new Vector2(0.5f, 1), new Vector2(0, 20), new Vector2(900, 200));
        questionGroup.pivot = new Vector2(0.5f, 0);

        GameObject inputGo = TMP_DefaultControls.CreateInputField(tmp);
        inputGo.name = "AnswerInput";
        inputGo.transform.SetParent(questionGroup, false);
        TMP_InputField answerInput = inputGo.GetComponent<TMP_InputField>();
        RectTransform inputRt = (RectTransform)inputGo.transform;
        Stretch(inputRt, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1));
        inputRt.offsetMin = new Vector2(20, -120);
        inputRt.offsetMax = new Vector2(-20, -20);
        answerInput.pointSize = 26;
        answerInput.characterLimit = 1000;

        GameObject submitGo = TMP_DefaultControls.CreateButton(tmp);
        submitGo.name = "SubmitButton";
        submitGo.transform.SetParent(questionGroup, false);
        Place((RectTransform)submitGo.transform, new Vector2(1, 0), new Vector2(-20, 20), new Vector2(200, 50));
        TMP_Text submitLabel = submitGo.GetComponentInChildren<TMP_Text>();
        submitLabel.text = "Submit";
        submitLabel.fontSize = 24;

        TMP_Text errorText = MakeText("ErrorText", questionGroup, "", 22, FontStyles.Italic);
        Place(errorText.rectTransform, new Vector2(0, 0), new Vector2(20, 20), new Vector2(600, 50));
        errorText.color = new Color(1f, 0.45f, 0.45f);
        errorText.gameObject.SetActive(false);

        // Hidden in the editor so the box looks tidy; DialogueManager shows them when needed.
        choiceGroup.gameObject.SetActive(false);
        questionGroup.gameObject.SetActive(false);

        // ---- Link everything to a DialogueManager ----
        DialogueManager manager = existingManager;
        if (manager == null)
        {
            var managerGo = new GameObject("DialogueManager");
            Undo.RegisterCreatedObjectUndo(managerGo, "Create Dialogue UI");
            manager = managerGo.AddComponent<DialogueManager>();
        }

        var so = new SerializedObject(manager);
        so.FindProperty("dialogueGroup").objectReferenceValue = group.gameObject;
        so.FindProperty("leftPortrait").objectReferenceValue = leftPortrait;
        so.FindProperty("rightPortrait").objectReferenceValue = rightPortrait;
        so.FindProperty("nameTextBox").objectReferenceValue = nameText;
        so.FindProperty("dialogueTextBox").objectReferenceValue = dialogueText;
        so.FindProperty("continueIndicator").objectReferenceValue = continueText.gameObject;
        so.FindProperty("choiceGroup").objectReferenceValue = choiceGroup;
        so.FindProperty("choiceButtonPrefab").objectReferenceValue = choicePrefab;
        so.FindProperty("questionGroup").objectReferenceValue = questionGroup.gameObject;
        so.FindProperty("answerInput").objectReferenceValue = answerInput;
        so.FindProperty("submitButton").objectReferenceValue = submitGo.GetComponent<Button>();
        so.FindProperty("answerErrorText").objectReferenceValue = errorText;
        so.ApplyModifiedProperties();

        Undo.RegisterCreatedObjectUndo(group.gameObject, "Create Dialogue UI");
        EditorSceneManager.MarkSceneDirty(group.gameObject.scene);
        Selection.activeGameObject = group.gameObject;

        Debug.Log("Dialogue UI created and linked to '" + manager.name + "'. " +
                  "Restyle the choice buttons by editing " + ChoicePrefabPath + ".", manager);
    }

    static Canvas FindOrCreateCanvas()
    {
        var canvas = Object.FindAnyObjectByType<Canvas>();
        if (canvas != null) return canvas;

        var go = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Undo.RegisterCreatedObjectUndo(go, "Create Dialogue UI");
        canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;

        var scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        return canvas;
    }

    static void EnsureEventSystem()
    {
        var existing = Object.FindAnyObjectByType<EventSystem>();
        if (existing != null)
        {
            if (existing.GetComponent<StandaloneInputModule>() != null)
                Debug.LogWarning("Your EventSystem uses the old StandaloneInputModule. Select it and click " +
                                 "'Replace with InputSystemUIInputModule' so buttons work with the new Input System.", existing);
            return;
        }

        var go = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        Undo.RegisterCreatedObjectUndo(go, "Create Dialogue UI");
    }

    // Reuses the prefab if it already exists, so your own styling isn't overwritten.
    static Button GetOrCreateChoiceButtonPrefab(TMP_DefaultControls.Resources tmp)
    {
        var existing = AssetDatabase.LoadAssetAtPath<Button>(ChoicePrefabPath);
        if (existing != null) return existing;

        EnsureFolder(DialogueFolder);

        GameObject buttonGo = TMP_DefaultControls.CreateButton(tmp);
        buttonGo.name = "ChoiceButton";
        ((RectTransform)buttonGo.transform).sizeDelta = new Vector2(800, 60);
        buttonGo.AddComponent<LayoutElement>().minHeight = 60;

        TMP_Text label = buttonGo.GetComponentInChildren<TMP_Text>();
        label.text = "1. Choice";
        label.fontSize = 26;
        label.alignment = TextAlignmentOptions.MidlineLeft;
        label.margin = new Vector4(20, 0, 20, 0);

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(buttonGo, ChoicePrefabPath);
        Object.DestroyImmediate(buttonGo);
        return prefab.GetComponent<Button>();
    }

    // ---- small helpers for building UI ----

    static RectTransform MakeRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = LayerMask.NameToLayer("UI");
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    static RectTransform MakeImage(string name, Transform parent, Color color)
    {
        RectTransform rt = MakeRect(name, parent);
        rt.gameObject.AddComponent<Image>().color = color;
        return rt;
    }

    static TMP_Text MakeText(string name, Transform parent, string text, float size, FontStyles style)
    {
        RectTransform rt = MakeRect(name, parent);
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        t.text = text;
        t.fontSize = size;
        t.fontStyle = style;
        t.color = Color.white;
        return t;
    }

    // Anchor and pivot at one point (e.g. bottom-left), then position and size.
    static void Place(RectTransform rt, Vector2 anchor, Vector2 position, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = anchor;
        rt.anchoredPosition = position;
        rt.sizeDelta = size;
    }

    static void Stretch(RectTransform rt, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot)
    {
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }

    // =====================================================================
    // New Example Conversation
    // =====================================================================

    [MenuItem(Root + "New Example Conversation")]
    static void NewExampleConversation()
    {
        string folder = DialogueFolder;
        string selected = Selection.activeObject != null ? AssetDatabase.GetAssetPath(Selection.activeObject) : "";
        if (AssetDatabase.IsValidFolder(selected)) folder = selected;
        EnsureFolder(folder);

        var data = ScriptableObject.CreateInstance<DialogueData>();
        data.conversationId = "example_intro";
        data.lines = new[]
        {
            new DialogueLine { type = DialogueLineType.Say, speakerName = "Guide",
                text = "Hi! Before we start, I'd like to get to know you a little." },

            new DialogueLine { type = DialogueLineType.Question, id = "org_name", speakerName = "Guide",
                text = "What is your organisation called?", answerType = AnswerType.ShortText,
                placeholder = "Organisation name", required = true },

            new DialogueLine { type = DialogueLineType.Choice, id = "org_size", speakerName = "Guide",
                text = "How many people work at {org_name}?",
                choices =
                {
                    new DialogueChoice { text = "Just me", value = "1" },
                    new DialogueChoice { text = "2 to 10 people", value = "2-10" },
                    new DialogueChoice { text = "More than 10", value = "10+" },
                } },

            new DialogueLine { type = DialogueLineType.Question, id = "main_challenge", speakerName = "Guide",
                text = "What is the biggest challenge {org_name} is facing right now?",
                answerType = AnswerType.LongText, placeholder = "Write a few sentences...",
                required = true, minLength = 20 },

            new DialogueLine { type = DialogueLineType.Choice, id = "ready", speakerName = "Guide",
                text = "Thanks! Shall we start?",
                choices =
                {
                    new DialogueChoice { text = "Yes, let's go!", value = "yes", goTo = "start" },
                    new DialogueChoice { text = "Not yet", value = "no", goTo = "not_yet" },
                } },

            new DialogueLine { type = DialogueLineType.Say, id = "start", speakerName = "Guide",
                text = "Great, let's begin!", endAfter = true },

            new DialogueLine { type = DialogueLineType.Say, id = "not_yet", speakerName = "Guide",
                text = "No problem. Come back whenever you're ready." },
        };

        string path = AssetDatabase.GenerateUniqueAssetPath(folder + "/ExampleConversation.asset");
        AssetDatabase.CreateAsset(data, path);
        AssetDatabase.SaveAssets();
        Selection.activeObject = data;
        EditorGUIUtility.PingObject(data);
    }

    // =====================================================================
    // New "Done With Challenges" Conversation
    // =====================================================================

    // Larry checks the player is done with challenges, then introduces the partners section.
    //   "Yes I am scared"     -> closes, back to adding asteroids
    //   "That's all"          -> asks about partners
    //   "Affirmative"         -> action start_partners
    //   "I don't have friends"-> a reassuring line, then also start_partners (partners can be prospective)
    // Add a portrait for Larry to each line afterwards.
    [MenuItem(Root + "New 'Done With Challenges' Conversation")]
    static void NewDoneWithChallengesConversation()
    {
        string folder = DialogueFolder;
        string selected = Selection.activeObject != null ? AssetDatabase.GetAssetPath(Selection.activeObject) : "";
        if (AssetDatabase.IsValidFolder(selected)) folder = selected;
        EnsureFolder(folder);

        var data = ScriptableObject.CreateInstance<DialogueData>();
        data.conversationId = "challenges_done";
        data.lines = new[]
        {
            new DialogueLine { type = DialogueLineType.Choice, id = "more_challenges", speakerName = "LARRY",
                text = "Do you see any more asteroids/challenges?",
                choices =
                {
                    new DialogueChoice { text = "Yes I am scared", value = "more", endAfter = true },
                    new DialogueChoice { text = "That's all", value = "done", goTo = "know_partners" },
                } },

            new DialogueLine { type = DialogueLineType.Choice, id = "know_partners", speakerName = "LARRY",
                text = "Do you know anyone that could help you overcome these challenges?",
                choices =
                {
                    new DialogueChoice { text = "I don't have friends", value = "no", goTo = "no_partners" },
                    new DialogueChoice { text = "Affirmative", value = "yes", endAfter = true, action = "start_partners" },
                } },

            new DialogueLine { type = DialogueLineType.Say, id = "no_partners", speakerName = "LARRY",
                text = "That's alright. Partners can also be people or companies you'd like to work with in the future. Let's add some!",
                endAfter = true, action = "start_partners" },
        };

        string path = AssetDatabase.GenerateUniqueAssetPath(folder + "/ChallengesDoneConversation.asset");
        AssetDatabase.CreateAsset(data, path);
        AssetDatabase.SaveAssets();
        Selection.activeObject = data;
        EditorGUIUtility.PingObject(data);
    }

    // =====================================================================
    // Check Conversations
    // =====================================================================

    [MenuItem(Root + "Check Conversations (selected, or all if none selected)")]
    static void CheckConversations()
    {
        DialogueData[] conversations = Selection.GetFiltered<DialogueData>(SelectionMode.Assets);
        if (conversations.Length == 0)
        {
            conversations = AssetDatabase.FindAssets("t:DialogueData")
                .Select(guid => AssetDatabase.LoadAssetAtPath<DialogueData>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(d => d != null)
                .ToArray();
        }

        int problemCount = 0;
        foreach (DialogueData conversation in conversations)
        {
            foreach (string problem in conversation.FindProblems())
            {
                Debug.LogWarning("Conversation '" + conversation.name + "' " + problem, conversation);
                problemCount++;
            }
        }

        EditorUtility.DisplayDialog("Check Conversations",
            problemCount == 0
                ? "Checked " + conversations.Length + " conversation(s). No problems found."
                : "Found " + problemCount + " problem(s) in " + conversations.Length + " conversation(s). " +
                  "See the Console; click a message to jump to the conversation.",
            "OK");
    }

    // =====================================================================
    // Responses
    // =====================================================================

    [MenuItem(Root + "Open Responses Folder")]
    static void OpenResponsesFolder()
    {
        Directory.CreateDirectory(DialogueResponseLog.DataFolder);
        EditorUtility.RevealInFinder(DialogueResponseLog.DataFolder);
    }

    // Pick a folder (e.g. one where you've collected files from several players)
    // and every session_*.csv in it is merged into one CSV, ready for Excel or Google Sheets.
    [MenuItem(Root + "Combine Response Files...")]
    static void CombineResponseFiles()
    {
        Directory.CreateDirectory(DialogueResponseLog.DataFolder);
        string folder = EditorUtility.OpenFolderPanel("Folder with session_*.csv files", DialogueResponseLog.DataFolder, "");
        if (string.IsNullOrEmpty(folder)) return;

        string[] files = Directory.GetFiles(folder, "session_*.csv", SearchOption.AllDirectories);
        if (files.Length == 0)
        {
            EditorUtility.DisplayDialog("Combine Response Files", "No session_*.csv files found in that folder.", "OK");
            return;
        }

        var combined = new StringBuilder();
        bool headerWritten = false;

        foreach (string file in files.OrderBy(f => f))
        {
            string content = File.ReadAllText(file).TrimStart('﻿');
            int firstNewLine = content.IndexOf('\n');
            if (firstNewLine < 0) continue; // header only

            if (!headerWritten)
            {
                combined.Append(content.Substring(0, firstNewLine + 1));
                headerWritten = true;
            }

            string rows = content.Substring(firstNewLine + 1);
            combined.Append(rows);
            if (rows.Length > 0 && !rows.EndsWith("\n")) combined.Append('\n');
        }

        string outPath = Path.Combine(folder, "all_responses_" + System.DateTime.Now.ToString("yyyyMMdd_HHmm") + ".csv");
        File.WriteAllText(outPath, combined.ToString(), new UTF8Encoding(true));
        EditorUtility.RevealInFinder(outPath);
        Debug.Log("Combined " + files.Length + " session file(s) into " + outPath);
    }
}
#endif
