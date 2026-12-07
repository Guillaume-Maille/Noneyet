using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.SceneManagement;

// One answer the player gave: a picked choice, a typed answer, or a form field.
// Every field becomes a column in the saved CSV.
[Serializable]
public class DialogueResponse
{
    public string sessionId;        // one id per play session, so you can tell players apart
    public string timestampUtc;     // when it was answered, e.g. 2026-12-03T18:05:12Z
    public string scene;            // which scene it was answered in
    public string conversation;     // DialogueData.Id, or a form entry like "challenge_3"
    public string questionId;       // the line's id, e.g. "org_name"
    public string type;             // "Choice", "Question" or "Form"
    public string prompt;           // what the character asked
    public string answer;           // the choice's value, or what the player typed
    public int choiceIndex;         // which button (0, 1, 2...), or -1 for typed answers
    public float secondsToAnswer;   // how long the player took
}

// Collects every answer the player gives in any conversation, and saves them.
//
//   - Every answer is written to disk straight away, so nothing is lost if the game crashes.
//     File: <persistentDataPath>/Responses/session_<id>.csv   (Tools > Dialogue > Open Responses Folder)
//   - DialogueResponseLog.GetAnswer("org_name") gives you an answer back in any script, in any scene.
//   - DialogueResponseLog.Recorded fires for every new answer. Subscribe to it later to send
//     answers to a server or Google Sheet, without changing the dialogue code.
//   - Set CollectionEnabled = false (e.g. if the player doesn't agree to the privacy agreement)
//     and nothing is written to disk. Answers are still kept in memory for {id} text.
public static class DialogueResponseLog
{
    public static bool CollectionEnabled = true;

    public static string SessionId { get; private set; }
    public static event Action<DialogueResponse> Recorded;

    public static IReadOnlyList<DialogueResponse> All => responses;
    public static string DataFolder => Path.Combine(Application.persistentDataPath, "Responses");
    public static string SessionFilePath => Path.Combine(DataFolder, "session_" + SessionId + ".csv");

    private static readonly List<DialogueResponse> responses = new List<DialogueResponse>();
    private static readonly Dictionary<string, string> latestAnswers = new Dictionary<string, string>();

    private static readonly string[] CsvColumns =
    {
        "session_id", "timestamp_utc", "scene", "conversation", "question_id",
        "type", "prompt", "answer", "choice_index", "seconds_to_answer"
    };

    // ---------- Recording ----------

    // Called by DialogueManager for picked choices and typed answers.
    public static void Record(DialogueData conversation, DialogueLine line, string answer, int choiceIndex, float secondsToAnswer)
    {
        bool shouldSave = conversation == null || conversation.recordAnswers;
        Save(conversation != null ? conversation.Id : "", line.id, line.id, line.type.ToString(),
             line.text, answer, choiceIndex, secondsToAnswer, shouldSave);
    }

    // For anything that isn't dialogue, e.g. forms. One call per answer:
    //   group      - what it belongs to, e.g. "challenge_3" (goes in the 'conversation' column)
    //   questionId - e.g. "title"
    // The answer can be read back with GetAnswer("challenge_3.title"), or shown in dialogue as {challenge_3.title}.
    public static void RecordValue(string group, string questionId, string type, string prompt, string answer, float secondsToAnswer)
    {
        string memoryKey = string.IsNullOrEmpty(group) ? questionId : group + "." + questionId;
        Save(group, questionId, memoryKey, type, prompt, answer, -1, secondsToAnswer, true);
    }

    private static void Save(string group, string questionId, string memoryKey, string type, string prompt,
                             string answer, int choiceIndex, float secondsToAnswer, bool allowedToSave)
    {
        var response = new DialogueResponse
        {
            sessionId = SessionId,
            timestampUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
            scene = SceneManager.GetActiveScene().name,
            conversation = group,
            questionId = questionId,
            type = type,
            prompt = prompt,
            answer = answer,
            choiceIndex = choiceIndex,
            secondsToAnswer = (float)Math.Round(secondsToAnswer, 2)
        };

        // Always kept in memory, so {id} in later dialogue and GetAnswer() work.
        if (!string.IsNullOrEmpty(memoryKey)) latestAnswers[memoryKey] = answer;

        if (!CollectionEnabled || !allowedToSave) return;

        responses.Add(response);
        AppendToSessionFile(response);
        Recorded?.Invoke(response);
    }

    // ---------- Reading answers back ----------

    public static string GetAnswer(string questionId, string fallback = "")
    {
        return TryGetAnswer(questionId, out string answer) ? answer : fallback;
    }

    public static bool TryGetAnswer(string questionId, out string answer)
    {
        return latestAnswers.TryGetValue(questionId ?? "", out answer);
    }

    // Swaps {some_id} in a piece of text for the player's answer to that line.
    // Unknown ids are left as they are, so typos are easy to spot.
    private static readonly Regex Token = new Regex(@"\{([A-Za-z0-9_\-\.]+)\}");

    public static string FillIn(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        return Token.Replace(text, m => TryGetAnswer(m.Groups[1].Value, out string a) ? a : m.Value);
    }

    // ---------- Saving ----------

    // Also saves everything from this session as one JSON file (handy for sending to a server).
    public static string SaveJson()
    {
        if (responses.Count == 0) return null;

        Directory.CreateDirectory(DataFolder);
        string path = Path.Combine(DataFolder, "session_" + SessionId + ".json");
        File.WriteAllText(path, JsonUtility.ToJson(new ResponseList { responses = responses }, true));
        return path;
    }

    [Serializable]
    private class ResponseList { public List<DialogueResponse> responses; }

    private static void AppendToSessionFile(DialogueResponse r)
    {
        try
        {
            Directory.CreateDirectory(DataFolder);
            bool newFile = !File.Exists(SessionFilePath);

            using (var writer = new StreamWriter(SessionFilePath, true, new UTF8Encoding(true)))
            {
                if (newFile) writer.WriteLine(string.Join(",", CsvColumns));

                writer.WriteLine(string.Join(",",
                    Csv(r.sessionId), Csv(r.timestampUtc), Csv(r.scene), Csv(r.conversation),
                    Csv(r.questionId), Csv(r.type), Csv(r.prompt), Csv(r.answer),
                    r.choiceIndex.ToString(CultureInfo.InvariantCulture),
                    r.secondsToAnswer.ToString(CultureInfo.InvariantCulture)));
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("DialogueResponseLog: couldn't save the answer to disk. " + e.Message);
        }
    }

    // Puts quotes around a value when needed, so commas, quotes and new lines
    // in what the player typed don't break the CSV columns.
    public static string Csv(string value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        bool needsQuotes = value.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0;
        return needsQuotes ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
    }

    // ---------- Reset ----------

    // A fresh session (new id, nothing remembered) every time Play is pressed.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay()
    {
        responses.Clear();
        latestAnswers.Clear();
        Recorded = null;
        CollectionEnabled = true;
        SessionId = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture)
                  + "_" + Guid.NewGuid().ToString("N").Substring(0, 6);

        Application.quitting -= OnQuit;
        Application.quitting += OnQuit;
    }

    private static void OnQuit()
    {
        if (CollectionEnabled) SaveJson();
    }
}
