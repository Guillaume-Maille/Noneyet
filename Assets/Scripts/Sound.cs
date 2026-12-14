using UnityEngine;


[System.Serializable]

public class Sound
{

    public string name;

    public AudioClip clip;
    [Range(0f, 1f)]

    public float volume;

    [Range (0f, 1f)]

    public float pitch;

    [Range(0.1f, 4f)]

    public bool loop;

    public bool playOnAwake;

    [HideInInspector]

    public AudioSource source;

}
