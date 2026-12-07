using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

// The big steps of a scene, as a state machine. Only one phase is active at a time, e.g.
//
//   challenges -> partners -> (next section)
//
// For each phase you list:
//   - Show During: objects that are only on during this phase (its buttons, hints, a Done button...)
//   - On Enter / On Exit: anything else to do, e.g. Manager.SetAsteroidsAllowed(false),
//     Manager.PlacePartner, DialogueTrigger.TriggerDialogue, LoadSceneButton.LoadScene
//
// Change phase with GoTo("partners") from a button, a DialogueActions event, or any script.
// Every phase change is also saved in the data file (when it started), so you can see how long
// each player spent on each part.
public class PhaseController : MonoBehaviour
{
    [System.Serializable]
    public class Phase
    {
        [Tooltip("Short name used by GoTo, e.g. 'challenges'.")]
        public string name = "phase";
        [Tooltip("Turned on when this phase starts, off when it ends.")]
        public GameObject[] showDuring;
        public UnityEvent onEnter;
        public UnityEvent onExit;
    }

    [SerializeField] private List<Phase> phases = new List<Phase>();
    [Tooltip("The phase to start in. Empty = the first one in the list.")]
    [SerializeField] private string startPhase = "";
    [Tooltip("Save each phase change (and when it happened) in the session's data file.")]
    [SerializeField] private bool recordInData = true;

    [Tooltip("Fires with the new phase's name.")]
    public UnityEvent<string> onPhaseChanged;

    private Phase current;

    public string Current => current != null ? current.name : "";
    public bool Is(string phaseName) => current != null && current.name == phaseName;

    /*void Update()
    {
        Debug.LogWarning(string phase)
    }*/

    void Start()
    {
        // Everything phase-specific starts hidden; the start phase turns its own objects on.
        foreach (Phase phase in phases)
            SetObjects(phase, false);

        string first = !string.IsNullOrEmpty(startPhase) ? startPhase
                     : phases.Count > 0 ? phases[0].name
                     : "";
        if (first.Length > 0) GoTo(first);
    }

    public void GoTo(string phaseName)
    {
        Phase next = Find(phaseName);
        if (next == null)
        {
            Debug.LogWarning("PhaseController: there's no phase called '" + phaseName + "'.", this);
            return;
        }
        if (next == current) return;

        Phase previous = current;
        if (previous != null)
        {
            SetObjects(previous, false);
            previous.onExit.Invoke();
        }

        current = next;
        SetObjects(current, true);

        if (recordInData)
            DialogueResponseLog.RecordValue("flow", "phase", "Phase", "Phase started", current.name, 0f);

        current.onEnter.Invoke();
        onPhaseChanged.Invoke(current.name);
    }

    // Goes to the phase after the current one in the list (handy for a generic "Next" button).
    public void Next()
    {
        int index = phases.IndexOf(current);
        if (index >= 0 && index + 1 < phases.Count) GoTo(phases[index + 1].name);
    }

    private Phase Find(string phaseName)
    {
        foreach (Phase phase in phases)
        {
            if (phase.name == phaseName) return phase;
        }
        return null;
    }

    private static void SetObjects(Phase phase, bool on)
    {
        if (phase.showDuring == null) return;
        foreach (GameObject obj in phase.showDuring)
        {
            if (obj != null) obj.SetActive(on);
        }
    }
}
