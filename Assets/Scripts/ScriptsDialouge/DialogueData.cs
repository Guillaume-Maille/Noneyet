using System.Collections.Generic;
using UnityEngine;

// What kind of line this is. The dialogue box behaves differently for each:
//   Say      - the character talks, the player presses Space to continue
//   Choice   - the character talks, then the player picks one of several buttons
//   Question - the character asks something, and the player types their own answer
public enum DialogueLineType { Say, Choice, Question }

// For Question lines: what kind of answer box to show.
public enum AnswerType { ShortText, LongText, Number }

// One button the player can pick on a Choice line.
[System.Serializable]
public class DialogueChoice
{
    [Tooltip("What the button says.")]
    public string text;

    [Tooltip("What gets saved in the data when this is picked. Leave empty to save the button text. " +
             "Short codes like 'agree' / 'disagree' are easier to analyse later than full sentences.")]
    public string value;

    [Tooltip("Id of the line to jump to after picking this. Leave empty to go to the next line.")]
    public string goTo;

    [Tooltip("End the conversation after picking this.")]
    public bool endAfter;

    [Tooltip("Optional: a name like 'start_partners'. When this is picked, any DialogueActions component " +
             "with that name runs its events (e.g. go to the next phase). Leave empty for none.")]
    public string action;
}

// One line of dialogue. Which fields are shown in the Inspector depends on its type
// (see DialogueLineDrawer.cs).
[System.Serializable]
public class DialogueLine
{
    public enum PortraitSide { Left, Right }

    [Tooltip("A short, unique name for this line, e.g. 'org_name' or 'role'. " +
             "Choice and Question answers are saved under this name, other lines can jump here with Go To, " +
             "and you can show the answer in later text by writing {org_name}.")]
    public string id;

    public DialogueLineType type = DialogueLineType.Say;

    public string speakerName;
    public Sprite portrait;
    public PortraitSide side = PortraitSide.Left;

    [TextArea(3, 6)]
    [Tooltip("What the character says. Write {some_id} to insert the player's earlier answer to the line with that id.")]
    public string text;

    // ---- Choice lines ----
    public List<DialogueChoice> choices = new List<DialogueChoice>();

    // ---- Question lines ----
    public AnswerType answerType = AnswerType.ShortText;
    [Tooltip("Grey hint text shown in the empty answer box.")]
    public string placeholder = "Type your answer...";
    [Tooltip("The player can't continue with an empty answer.")]
    public bool required = true;
    [Tooltip("Minimum number of characters (0 = no minimum).")]
    public int minLength = 0;

    // ---- Say and Question lines ----
    [Tooltip("Id of the line to jump to next. Leave empty to go to the next line in the list.")]
    public string goTo;
    [Tooltip("End the conversation after this line.")]
    public bool endAfter;

    [Tooltip("Optional: a name like 'start_partners'. When the player moves on from this line, any DialogueActions " +
             "component with that name runs its events. (Choice lines use the action on each choice instead.)")]
    public string action;
}

// A full conversation you can create in the Project window:
// Right click > Create > Dialogue > Conversation
// (or Tools > Dialogue > New Example Conversation for one with every line type filled in)
[CreateAssetMenu(fileName = "NewConversation", menuName = "Dialogue/Conversation")]
public class DialogueData : ScriptableObject
{
    [Tooltip("Name used in the saved data. Leave empty to use the asset's file name.")]
    public string conversationId;

    [Tooltip("Save the player's choices and typed answers from this conversation.")]
    public bool recordAnswers = true;

    public DialogueLine[] lines;

    public string Id => string.IsNullOrEmpty(conversationId) ? name : conversationId;

    // Returns -1 if no line has this id.
    public int FindLineIndex(string lineId)
    {
        if (lines == null || string.IsNullOrEmpty(lineId)) return -1;

        for (int i = 0; i < lines.Length; i++)
        {
            if (lines[i] != null && lines[i].id == lineId) return i;
        }
        return -1;
    }

    // Choice and Question lines need an id, because that's the column their answer is saved under.
    // Fill in a sensible one automatically if it's been left empty.
    void OnValidate()
    {
        if (lines == null) return;

        for (int i = 0; i < lines.Length; i++)
        {
            DialogueLine line = lines[i];
            if (line == null || line.type == DialogueLineType.Say) continue;

            if (string.IsNullOrWhiteSpace(line.id))
            {
                line.id = line.type.ToString().ToLower() + "_" + (i + 1);
            }
        }
    }

    // Used by Tools > Dialogue > Check Selected Conversations.
    // Returns a list of problems (empty if everything is fine).
    public List<string> FindProblems()
    {
        var problems = new List<string>();
        if (lines == null || lines.Length == 0)
        {
            problems.Add("has no lines.");
            return problems;
        }

        var seenIds = new HashSet<string>();
        for (int i = 0; i < lines.Length; i++)
        {
            DialogueLine line = lines[i];
            string where = "Line " + i + (string.IsNullOrEmpty(line.id) ? "" : " (" + line.id + ")");

            if (!string.IsNullOrEmpty(line.id) && !seenIds.Add(line.id))
                problems.Add(where + ": the id '" + line.id + "' is used more than once.");

            if (string.IsNullOrWhiteSpace(line.text))
                problems.Add(where + ": has no text.");

            if (line.type == DialogueLineType.Choice)
            {
                if (line.choices == null || line.choices.Count == 0)
                    problems.Add(where + ": is a Choice line with no choices.");
                else
                {
                    if (line.choices.Count > 9)
                        problems.Add(where + ": has more than 9 choices (number keys only go up to 9).");

                    foreach (DialogueChoice choice in line.choices)
                    {
                        if (string.IsNullOrWhiteSpace(choice.text))
                            problems.Add(where + ": has a choice with no text.");
                        if (!string.IsNullOrEmpty(choice.goTo) && FindLineIndex(choice.goTo) < 0)
                            problems.Add(where + ": choice '" + choice.text + "' goes to '" + choice.goTo + "', which doesn't exist.");
                    }
                }
            }
            else if (!string.IsNullOrEmpty(line.goTo) && FindLineIndex(line.goTo) < 0)
            {
                problems.Add(where + ": goes to '" + line.goTo + "', which doesn't exist.");
            }
        }
        return problems;
    }
}
