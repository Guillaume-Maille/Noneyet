using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class DialogueManager : MonoBehaviour
{
    // The dialogue box's state machine:
    //
    //   Closed            - nothing showing
    //   Typing            - the line is appearing letter by letter (Space finishes it)
    //   WaitingForInput   - a Say line is fully shown (Space goes on)
    //   ChoosingOption    - choice buttons are showing (click one, or press 1-9; Space does nothing)
    //   AnsweringQuestion - the answer box is showing (Enter or the Submit button; Space types a space)
    //
    //   Closed -> Typing -> WaitingForInput -> (next line) Typing ...
    //                    -> ChoosingOption  -> (choice picked)   Typing / Closed
    //                    -> AnsweringQuestion -> (answer sent)   Typing / Closed
    private enum DialogueState { Closed, Typing, WaitingForInput, ChoosingOption, AnsweringQuestion }

    // Kept so other scripts (like DialogueTrigger) still work.
    // Same as GameState.Is(GameMode.InDialogue).
    public static bool IsDialogueOpen => GameState.Is(GameMode.InDialogue);

    // Fires with a choice's or line's Action name (e.g. "start_partners").
    // DialogueActions components listen to this and run their events.
    public static event Action<string> ActionTriggered;

    [Header("The whole dialogue box (turned on and off)")]
    [SerializeField] private GameObject dialogueGroup;

    [Header("Character faces")]
    [SerializeField] private Image leftPortrait;
    [SerializeField] private Image rightPortrait;

    [Header("Text boxes")]
    [SerializeField] private TMP_Text nameTextBox;
    [SerializeField] private TMP_Text dialogueTextBox;
    [SerializeField] private GameObject continueIndicator; // optional little arrow / "press space"

    [Header("Choices")]
    [Tooltip("An object with a Vertical Layout Group. Choice buttons are created inside it.")]
    [SerializeField] private RectTransform choiceGroup;
    [Tooltip("A Button with a TMP text child. One copy is made for every choice.")]
    [SerializeField] private Button choiceButtonPrefab;
    [SerializeField] private bool showChoiceNumbers = true;

    [Header("Questions (typed answers)")]
    [SerializeField] private GameObject questionGroup;
    [SerializeField] private TMP_InputField answerInput;
    [SerializeField] private Button submitButton;
    [Tooltip("Optional: shows messages like 'Please type an answer'.")]
    [SerializeField] private TMP_Text answerErrorText;

    [Header("Typing settings")]
    [SerializeField] private float charactersPerSecond = 40f;

    [Header("Input (New Input System)")]
    [Tooltip("Optional: drag in an action from your Input Actions asset. If empty, Space / Enter are used.")]
    [SerializeField] private InputActionReference continueAction;
    [SerializeField] private bool clickToContinue = false;

    [Header("Events")]
    public UnityEvent onDialogueStart;

    public UnityEvent onCurrentDialogueEnd;
    public UnityEvent onAllDialogueEnd;

    private DialogueState state = DialogueState.Closed;
    private DialogueData currentDialogue;
    private int currentLineIndex;
    private Coroutine typingRoutine;
    private readonly List<Button> spawnedChoiceButtons = new List<Button>();
    private float answerWindowOpenedAt; // for "seconds to answer" in the data

    // Stops one key press from counting twice (e.g. Space pressing a selected UI button AND this script)
    private int lastAdvanceFrame = -1;

    private DialogueLine CurrentLine => currentDialogue.lines[currentLineIndex];

    void Awake()
    {
        // Hidden in Awake, not Start: a DialogueTrigger set to Play On Start opens its
        // conversation in its own Start, and this mustn't hide it again afterwards.
        dialogueGroup.SetActive(false);
        HideChoices();
        HideQuestion();
        state = DialogueState.Closed;

        if (submitButton != null) submitButton.onClick.AddListener(SubmitAnswer);

        // Enter submits single-line answers. (Long answers use the Submit button,
        // because Enter makes a new line there.)
        if (answerInput != null) answerInput.onSubmit.AddListener(_ => SubmitAnswer());
    }

    // ================= Starting and ending =================

    // Call this from a button, a trigger, or another script
    public void StartDialogue(DialogueData dialogue)
    {
        if (dialogue == null || dialogue.lines == null || dialogue.lines.Length == 0) return;

        currentDialogue = dialogue;

        // The press that opened the dialogue shouldn't also skip the first line
        lastAdvanceFrame = Time.frameCount;
        DeselectUI();

        dialogueGroup.SetActive(true);

        // Cancels any placing, and stops click-to-zoom and camera controls until we're done.
        GameState.Set(GameMode.InDialogue);
        onDialogueStart.Invoke();

        ShowLine(0);
    }

        public void EndCurrentDialogue()
    {
        if (state == DialogueState.Closed) return;

        if (typingRoutine != null) StopCoroutine(typingRoutine);
        typingRoutine = null;

        HideChoices();
        HideQuestion();

        state = DialogueState.Closed;
        dialogueGroup.SetActive(false);
        currentDialogue = null;

        if (GameState.Is(GameMode.InDialogue)) GameState.Set(GameMode.Exploring);
        onCurrentDialogueEnd.Invoke();
    }

    public void EndAllDialogue()
    {
        if (state == DialogueState.Closed) return;

        if (typingRoutine != null) StopCoroutine(typingRoutine);
        typingRoutine = null;

        HideChoices();
        HideQuestion();

        state = DialogueState.Closed;
        dialogueGroup.SetActive(false);
        currentDialogue = null;

        if (GameState.Is(GameMode.InDialogue)) GameState.Set(GameMode.Exploring);
        onAllDialogueEnd.Invoke();
    }

    // ================= Moving through lines =================

    // Hook this to a "Next" button too, if you want one
    public void ContinueDialogue()
    {
        
        if (state != DialogueState.Typing && state != DialogueState.WaitingForInput) return;

        if (!UseThisFrame()) return;
        DeselectUI();
        switch (state)
        {
            case DialogueState.Typing:
                // First press while typing: finish the line instantly
                FinishTyping();
                break;

            case DialogueState.WaitingForInput:
                DialogueLine line = CurrentLine;
                Advance(line.goTo, line.endAfter, line.action);
                break;
        }
        
    }

    // Goes to the line called goTo, or the next one if goTo is empty, or ends the conversation.
    private void GoNext(string goTo, bool endAfter)
    {
        if (endAfter)
        {
            EndAllDialogue();
            return;
        }

        int next = currentLineIndex + 1;

        if (!string.IsNullOrEmpty(goTo))
        {
            int target = currentDialogue.FindLineIndex(goTo);
            if (target >= 0) next = target;
            else Debug.LogWarning("Dialogue '" + currentDialogue.Id + "': no line with id '" + goTo + "'. Going to the next line instead.", currentDialogue);
        }

        if (next >= currentDialogue.lines.Length) EndAllDialogue();
        else ShowLine(next);
    }

    private void ShowLine(int index)
    {
        currentLineIndex = index;
        DialogueLine line = CurrentLine;

        HideChoices();
        HideQuestion();

        nameTextBox.text = DialogueResponseLog.FillIn(line.speakerName);
        ShowPortrait(line);

        if (typingRoutine != null) StopCoroutine(typingRoutine);
        typingRoutine = StartCoroutine(TypeLine(DialogueResponseLog.FillIn(line.text)));
    }

    private void ShowPortrait(DialogueLine line)
    {
        bool onLeft = line.side == DialogueLine.PortraitSide.Left;
        Image activePortrait = onLeft ? leftPortrait : rightPortrait;
        Image otherPortrait = onLeft ? rightPortrait : leftPortrait;

        if (otherPortrait != null) otherPortrait.gameObject.SetActive(false);

        if (activePortrait != null)
        {
            activePortrait.sprite = line.portrait;
            activePortrait.gameObject.SetActive(line.portrait != null);
        }
    }

    // One place that moves on from a line, choice or answer.
    private void Advance(string goTo, bool endAfter, string action)
    {
        GoNext(goTo, endAfter);   // may close the box (state -> Closed, fires onCurrentDialogueEnd)
        TriggerAction(action);    // may start the next conversation (state -> Typing)

        // Still closed? Then nothing followed, and the whole chain is finished.
        if (state == DialogueState.Closed)
            onAllDialogueEnd.Invoke();
    }

    // ================= Typing =================

    private IEnumerator TypeLine(string text)
    {
        state = DialogueState.Typing;
        if (continueIndicator != null) continueIndicator.SetActive(false);

        // Using maxVisibleCharacters means rich text tags like <b> or <color> still work
        dialogueTextBox.text = text;
        dialogueTextBox.maxVisibleCharacters = 0;
        dialogueTextBox.ForceMeshUpdate();

        int totalCharacters = dialogueTextBox.textInfo.characterCount;
        float delay = 1f / Mathf.Max(charactersPerSecond, 1f);

        for (int i = 0; i <= totalCharacters; i++)
        {
            dialogueTextBox.maxVisibleCharacters = i;
            yield return new WaitForSeconds(delay);
        }

        FinishTyping();
    }

    // The line is fully shown. What happens next depends on the line type.
    private void FinishTyping()
    {
        if (typingRoutine != null) StopCoroutine(typingRoutine);
        typingRoutine = null;

        dialogueTextBox.maxVisibleCharacters = int.MaxValue;

        switch (CurrentLine.type)
        {
            case DialogueLineType.Choice:
                ShowChoices(CurrentLine);
                break;

            case DialogueLineType.Question:
                ShowQuestion(CurrentLine);
                break;

            default:
                state = DialogueState.WaitingForInput;
                if (continueIndicator != null) continueIndicator.SetActive(true);
                break;
        }
    }

    // ================= Choices =================

    private void ShowChoices(DialogueLine line)
    {
        if (choiceGroup == null || choiceButtonPrefab == null || line.choices == null || line.choices.Count == 0)
        {
            Debug.LogWarning("Dialogue: Choice line '" + line.id + "' can't be shown (no choices, or the Choices slots on DialogueManager are empty). Skipping it.", this);
            state = DialogueState.WaitingForInput;
            return;
        }

        state = DialogueState.ChoosingOption;
        answerWindowOpenedAt = Time.unscaledTime;
        choiceGroup.gameObject.SetActive(true);

        for (int i = 0; i < line.choices.Count; i++)
        {
            Button button = Instantiate(choiceButtonPrefab, choiceGroup);
            button.gameObject.SetActive(true);

            TMP_Text label = button.GetComponentInChildren<TMP_Text>(true);
            if (label != null)
            {
                string text = DialogueResponseLog.FillIn(line.choices[i].text);
                label.text = showChoiceNumbers && i < 9 ? (i + 1) + ". " + text : text;
            }

            int choiceIndex = i; // copy for the click listener
            button.onClick.AddListener(() => PickChoice(choiceIndex));
            spawnedChoiceButtons.Add(button);
        }
    }

    // Called by the choice buttons and number keys.
    public void PickChoice(int index)
    {
        if (state != DialogueState.ChoosingOption) return;
        if (index < 0 || index >= CurrentLine.choices.Count) return;
        if (!UseThisFrame()) return;

        DialogueLine line = CurrentLine;
        DialogueChoice choice = line.choices[index];
        string value = string.IsNullOrEmpty(choice.value) ? choice.text : choice.value;

        DialogueResponseLog.Record(currentDialogue, line, value, index, Time.unscaledTime - answerWindowOpenedAt);

        DeselectUI();
        HideChoices();

        // After moving on (or closing), so the action can e.g. start placing or open a form.
        Advance(line.goTo, line.endAfter, line.action);
    }

    private void HideChoices()
    {
        foreach (Button b in spawnedChoiceButtons)
        {
            if (b != null) Destroy(b.gameObject);
        }
        spawnedChoiceButtons.Clear();

        if (choiceGroup != null) choiceGroup.gameObject.SetActive(false);
    }

    // ================= Questions =================

    private void ShowQuestion(DialogueLine line)
    {
        if (questionGroup == null || answerInput == null)
        {
            Debug.LogWarning("Dialogue: Question line '" + line.id + "' can't be shown (the Questions slots on DialogueManager are empty). Skipping it.", this);
            state = DialogueState.WaitingForInput;
            return;
        }

        state = DialogueState.AnsweringQuestion;
        answerWindowOpenedAt = Time.unscaledTime;
        questionGroup.SetActive(true);
        SetError("");

        switch (line.answerType)
        {
            case AnswerType.Number:
                answerInput.contentType = TMP_InputField.ContentType.DecimalNumber;
                answerInput.lineType = TMP_InputField.LineType.SingleLine;
                break;
            case AnswerType.LongText:
                answerInput.contentType = TMP_InputField.ContentType.Standard;
                answerInput.lineType = TMP_InputField.LineType.MultiLineNewline;
                break;
            default:
                answerInput.contentType = TMP_InputField.ContentType.Standard;
                answerInput.lineType = TMP_InputField.LineType.SingleLine;
                break;
        }

        if (answerInput.placeholder is TMP_Text placeholderText)
            placeholderText.text = line.placeholder;

        answerInput.text = "";
        answerInput.ForceLabelUpdate();

        // Put the cursor in the box so the player can type straight away.
        answerInput.Select();
        answerInput.ActivateInputField();
    }

    // Called by the Submit button and by Enter in a single-line answer box.
    public void SubmitAnswer()
    {
        if (state != DialogueState.AnsweringQuestion) return;

        DialogueLine line = CurrentLine;
        string answer = answerInput.text.Trim();

        // Check the answer before accepting it
        if (line.required && answer.Length == 0)
        {
            SetError("Please type an answer.");
            answerInput.ActivateInputField();
            return;
        }
        if (answer.Length > 0 && answer.Length < line.minLength)
        {
            SetError("Please write at least " + line.minLength + " characters.");
            answerInput.ActivateInputField();
            return;
        }

        if (!UseThisFrame()) return;

        DialogueResponseLog.Record(currentDialogue, line, answer, -1, Time.unscaledTime - answerWindowOpenedAt);

        answerInput.DeactivateInputField();
        DeselectUI();
        HideQuestion();
        Advance(line.goTo, line.endAfter, line.action);
    }

    private void HideQuestion()
    {
        if (questionGroup != null) questionGroup.SetActive(false);
    }

    private void SetError(string message)
    {
        if (answerErrorText == null) return;
        answerErrorText.text = message;
        answerErrorText.gameObject.SetActive(!string.IsNullOrEmpty(message));
    }

    private static void TriggerAction(string action)
    {
        if (!string.IsNullOrWhiteSpace(action)) ActionTriggered?.Invoke(action.Trim());
    }

    // ================= Input =================

    // Returns false if something already moved the dialogue on this frame.
    // (Stops one Enter press from both sending an answer and skipping the next line.)
    private bool UseThisFrame()
    {
        if (lastAdvanceFrame == Time.frameCount) return false;
        lastAdvanceFrame = Time.frameCount;
        return true;
    }

    private void DeselectUI()
    {
        if (EventSystem.current != null)
        {
            EventSystem.current.SetSelectedGameObject(null);
        }
    }

    void OnEnable()
    {
        if (continueAction != null) continueAction.action.Enable();
    }

    void OnDisable()
    {
        if (continueAction != null) continueAction.action.Disable();
    }

    private bool ContinuePressedThisFrame()
    {
        // Using an action from your Input Actions asset
        if (continueAction != null)
        {
            return continueAction.action.WasPressedThisFrame();
        }

        // Fallback: read the keyboard directly
        bool pressed = false;

        if (Keyboard.current != null)
        {
            pressed = Keyboard.current.spaceKey.wasPressedThisFrame
                   || Keyboard.current.enterKey.wasPressedThisFrame;
        }

        if (clickToContinue && Mouse.current != null)
        {
            pressed = pressed || Mouse.current.leftButton.wasPressedThisFrame;
        }

        return pressed;
    }

    // Number keys 1-9 (top row or numpad) pick a choice. Returns -1 if none pressed.
    private int NumberKeyPressedThisFrame()
    {
        if (Keyboard.current == null) return -1;

        for (int i = 0; i < 9; i++)
        {
            if (Keyboard.current[(Key)((int)Key.Digit1 + i)].wasPressedThisFrame ||
                Keyboard.current[(Key)((int)Key.Numpad1 + i)].wasPressedThisFrame)
            {
                return i;
            }
        }
        return -1;
    }

    void Update()
    {
        switch (state)
        {
            case DialogueState.Typing:
            case DialogueState.WaitingForInput:
                if (ContinuePressedThisFrame()) ContinueDialogue();
                break;

            case DialogueState.ChoosingOption:
                int number = NumberKeyPressedThisFrame();
                if (number >= 0) PickChoice(number);
                break;

            // AnsweringQuestion: the input field handles the keyboard itself.
            // Closed: nothing to do.
        }
    }
}
