using UnityEngine;

[System.Serializable]
public class Challenge
{
    public enum PortraitSide { Left, Right }

    [Header("Speaker")]
    public string speakerName;
    public Sprite portrait;
    public PortraitSide side = PortraitSide.Left;

    [Header("Text")]
    [TextArea(3, 6)]
    public string text;
}

[CreateAssetMenu(fileName = "New Challenge", menuName = "Challenge")]
public class ChallengeData : ScriptableObject
{
    // data we need
    public string ChallengeTitle;
    public string DifficultyScale;
    public string ChallengeDesrcription;

    // game elements
    public GameObject model;


}