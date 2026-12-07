using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

// Put a script that implements this on a prefab (or one of its children) to change the
// object when its form is submitted, e.g. AsteroidAppearance makes harder challenges bigger.
public interface IFormDataReceiver
{
    void OnFormDataChanged(ObjectFormData data);
}

// Added to an object (e.g. an asteroid) when its form is submitted.
// Holds the answers, so other scripts can read them back:
//
//   var data = asteroid.GetComponent<ObjectFormData>();
//   string title = data.Get("title");
//   int difficulty = data.GetInt("difficulty", 3);
//
// You can also see the answers in the Inspector while playing.
public class ObjectFormData : MonoBehaviour
{
    [Serializable]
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

    // Fires after the form is submitted (first time and after every edit).
    public event Action<ObjectFormData> Changed;

    public string Get(string id, string fallback = "")
    {
        foreach (Entry e in values)
        {
            if (e.id == id) return e.value;
        }
        return fallback;
    }

    public float GetFloat(string id, float fallback = 0f)
    {
        return float.TryParse(Get(id), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : fallback;
    }

    public int GetInt(string id, int fallback = 0)
    {
        return Mathf.RoundToInt(GetFloat(id, fallback));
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

    // Called by ObjectForm after saving. Tells every IFormDataReceiver on this object
    // (and its children), and anything listening to Changed.
    public void NotifyChanged()
    {
        foreach (IFormDataReceiver receiver in GetComponentsInChildren<IFormDataReceiver>(true))
            receiver.OnFormDataChanged(this);

        Changed?.Invoke(this);
    }
}
