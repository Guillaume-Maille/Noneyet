using System.Collections.Generic;
using UnityEngine;

// Added to an object (e.g. an asteroid) when its form is submitted.
// Holds the answers, so other scripts can read them back:
//
//   var data = asteroid.GetComponent<ObjectFormData>();
//   string title = data.Get("title");
//
// You can also see the answers in the Inspector while playing.
public class ObjectFormData : MonoBehaviour
{
    [System.Serializable]
    public class Entry
    {
        public string id;
        public string value;
    }

    [Tooltip("Which form filled this in, e.g. 'challenge'.")]
    public string formId;

    [Tooltip("This object's name in the saved data, e.g. 'challenge_3'.")]
    public string entryId;

    public List<Entry> values = new List<Entry>();

    public string Get(string id, string fallback = "")
    {
        foreach (Entry e in values)
        {
            if (e.id == id) return e.value;
        }
        return fallback;
    }

    public bool Has(string id)
    {
        foreach (Entry e in values)
        {
            if (e.id == id) return true;
        }
        return false;
    }

    public void Set(string id, string value)
    {
        foreach (Entry e in values)
        {
            if (e.id == id)
            {
                e.value = value;
                return;
            }
        }
        values.Add(new Entry { id = id, value = value });
    }
}
