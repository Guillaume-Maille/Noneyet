using UnityEngine;
using System.Collections;
using TMPro;
using UnityEngine.UI;
using System.Collections.Generic;

public class MenuChallenge : MonoBehaviour {

    public Manager mouseClick;

    public GameObject uiPanel;
    public TMP_Text textPanel;
    public TMP_InputField inputField;
    public Button button;

    public List<ChallengeData> challenges;

    private int currentIndex;

    void Start(){
        uiPanel.SetActive(false);
    }

    /*public void EnableQuestionPanel(int index){

        if (index > questions.Count || index < 0)
            return;

        mouseClick.DisableClick();

        uiPanel.SetActive(true);
        textPanel.SetText(questions[index].question);

        currentIndex = index;
    }

    public void DisableQuestionPanel(){
        uiPanel.SetActive(false);

        questions[currentIndex].answer = inputField.text;
        mouseClick.EnableClick();
        inputField.text = "";
    }*/
}