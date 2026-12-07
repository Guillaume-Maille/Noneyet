using System;
using UnityEngine;
using UnityEngine.SceneManagement;

// What the game is doing right now, and therefore who gets the mouse and keyboard.
//
//   Exploring  - looking around: click to zoom, Escape to go home, C to place a planet.
//   Placing    - placing a planet or asteroid: clicks and Escape belong to Manager.
//   InDialogue - someone is talking: only DialogueManager reads input, the camera stays put.
//   InForm     - a form is open (e.g. "Identify the challenge"): the player is typing, so
//                keys like C, Z and X must not start placing or turn the camera.
//
// Change it with GameState.Set(...), check it with GameState.Is(...).
// Scripts that need to react to a change (e.g. Manager cancelling placing when a
// conversation starts) can listen to GameState.Changed.
public enum GameMode { Exploring, Placing, InDialogue, InForm }

public static class GameState
{
    public static GameMode Mode { get; private set; } = GameMode.Exploring;

    // Fired whenever the mode changes: (previous mode, new mode).
    public static event Action<GameMode, GameMode> Changed;

    private static int lastChangeFrame = -1;

    // True on the frame the mode changed. The click or key press that caused the change
    // (the click that placed a planet, the Space that closed a conversation) shouldn't
    // also count as input for the new mode. This replaces the old execution-order trick.
    public static bool ChangedThisFrame => lastChangeFrame == Time.frameCount;

    public static bool Is(GameMode mode) => Mode == mode;

    public static void Set(GameMode next)
    {
        if (next == Mode) return;

        GameMode previous = Mode;
        Mode = next;
        lastChangeFrame = Time.frameCount;
        Changed?.Invoke(previous, next);
    }

    // Start every Play session in Exploring, even if the last one ended mid-conversation
    // (static values can survive between Play sessions in the editor).
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay()
    {
        Mode = GameMode.Exploring;
        lastChangeFrame = -1;
        Changed = null;

        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    // Loading a new scene (e.g. with LoadSceneButton) also starts it in Exploring.
    private static void OnSceneLoaded(Scene scene, LoadSceneMode loadMode)
    {
        if (loadMode == LoadSceneMode.Single) Set(GameMode.Exploring);
    }
}
