using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

// Lets conversations make things happen in the game.
//
// In a conversation asset, give a choice (or a line) an Action name, e.g. "start_partners".
// Here, add an entry with that same name and fill its event, e.g. PhaseController.GoTo("partners").
// When the player picks that choice, the event runs (after the dialogue has moved on or closed).
//
// One DialogueActions per scene is usually enough; it can hold as many actions as you like.
public class DialogueActions : MonoBehaviour
{
    [System.Serializable]
    public class ActionEvent
    {
        [Tooltip("Must match the Action name in the conversation, e.g. 'start_partners'.")]
        public string action;
        public UnityEvent onTriggered;
    }

    [SerializeField] private List<ActionEvent> actions = new List<ActionEvent>();
    [Tooltip("Log a warning when a conversation uses an action name that isn't in this list.")]
    [SerializeField] private bool warnAboutUnknownActions = true;

    void OnEnable()  { DialogueManager.ActionTriggered += OnAction; }
    void OnDisable() { DialogueManager.ActionTriggered -= OnAction; }

    private void OnAction(string actionName)
    {
        bool found = false;
        foreach (ActionEvent entry in actions)
        {
            if (entry.action != actionName) continue;
            entry.onTriggered.Invoke();
            found = true;
        }

        if (!found && warnAboutUnknownActions)
            Debug.LogWarning("DialogueActions: a conversation used the action '" + actionName +
                             "', but there's no entry with that name here.", this);
    }
}
