using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class DialogueManager : MonoBehaviour
{
    // The dialogue box's own small state machine:
    //   Closed          - nothing showing
    //   Typing          - the current line is appearing letter by letter
    //   WaitingForInput - the line is fully shown, waiting for Space / Enter / click
    private enum DialogueState { Closed, Typing, WaitingForInput }

    // Kept so other scripts (like DialogueTrigger) still work.
    // Same as GameState.Is(GameMode.InDialogue).
    public static bool IsDialogueOpen => GameState.Is(GameMode.InDialogue);

    [Header("The whole dialogue box (turned on and off)")]
    [SerializeField] private GameObject dialogueGroup;

    [Header("Character faces")]
    [SerializeField] private Image leftPortrait;
    [SerializeField] private Image rightPortrait;

    [Header("Text boxes")]
    [SerializeField] private TMP_Text nameTextBox;
    [SerializeField] private TMP_Text dialogueTextBox;
    [SerializeField] private GameObject continueIndicator; // optional little arrow / "press space"

    [Header("Typing settings")]
    [SerializeField] private float charactersPerSecond = 40f;

    [Header("Input (New Input System)")]
    [Tooltip("Optional: drag in an action from your Input Actions asset. If empty, Space / Enter are used.")]
    [SerializeField] private InputActionReference continueAction;
    [SerializeField] private bool clickToContinue = false;

    [Header("Events")]
    public UnityEvent onDialogueStart;
    public UnityEvent onDialogueEnd;

    private DialogueState state = DialogueState.Closed;
    private DialogueData currentDialogue;
    private int currentLineIndex;
    private Coroutine typingRoutine;

    // Stops one key press from counting twice (e.g. Space pressing a selected UI button AND this script)
    private int lastAdvanceFrame = -1;

    void Awake()
    {
        // Hidden in Awake, not Start: a DialogueTrigger set to Play On Start opens its
        // conversation in its own Start, and this mustn't hide it again afterwards.
        dialogueGroup.SetActive(false);
        state = DialogueState.Closed;
    }

    // Call this from a button, a trigger, or another script
    public void StartDialogue(DialogueData dialogue)
    {
        if (dialogue == null || dialogue.lines == null || dialogue.lines.Length == 0) return;

        currentDialogue = dialogue;
        currentLineIndex = 0;

        // The press that opened the dialogue shouldn't also skip the first line
        lastAdvanceFrame = Time.frameCount;
        DeselectUI();

        dialogueGroup.SetActive(true);

        // Cancels any placing, and stops click-to-zoom and camera controls until we're done.
        GameState.Set(GameMode.InDialogue);
        onDialogueStart.Invoke();

        ShowLine(currentDialogue.lines[currentLineIndex]);
    }

    // Hook this to a "Next" button too, if you want one
    public void ContinueDialogue()
    {
        if (state == DialogueState.Closed) return;

        // Only allow one advance per frame
        if (lastAdvanceFrame == Time.frameCount) return;
        lastAdvanceFrame = Time.frameCount;

        // If a Next button was clicked it stays selected, and Space would "click" it again
        DeselectUI();

        switch (state)
        {
            case DialogueState.Typing:
                // First press while typing: finish the line instantly
                FinishTyping();
                break;

            case DialogueState.WaitingForInput:
                currentLineIndex++;
                if (currentLineIndex >= currentDialogue.lines.Length)
                    EndDialogue();
                else
                    ShowLine(currentDialogue.lines[currentLineIndex]);
                break;
        }
    }

    public void EndDialogue()
    {
        if (state == DialogueState.Closed) return;

        if (typingRoutine != null) StopCoroutine(typingRoutine);
        typingRoutine = null;

        state = DialogueState.Closed;
        dialogueGroup.SetActive(false);
        currentDialogue = null;

        if (GameState.Is(GameMode.InDialogue)) GameState.Set(GameMode.Exploring);
        onDialogueEnd.Invoke();
    }

    private void ShowLine(DialogueLine line)
    {
        nameTextBox.text = line.speakerName;
        ShowPortrait(line);

        if (typingRoutine != null) StopCoroutine(typingRoutine);
        typingRoutine = StartCoroutine(TypeLine(line.text));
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

    private void FinishTyping()
    {
        if (typingRoutine != null) StopCoroutine(typingRoutine);
        typingRoutine = null;

        dialogueTextBox.maxVisibleCharacters = int.MaxValue;
        state = DialogueState.WaitingForInput;
        if (continueIndicator != null) continueIndicator.SetActive(true);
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

    void Update()
    {
        if (state == DialogueState.Closed) return;

        if (ContinuePressedThisFrame())
        {
            ContinueDialogue();
        }
    }
}
