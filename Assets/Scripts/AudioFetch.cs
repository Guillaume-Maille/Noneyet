using UnityEngine;

public class AudioFetch : MonoBehaviour
{


    public void PlaySound(string soundName)
    {
        AudioManager.instance.PlaySFX(soundName);
    }

}

