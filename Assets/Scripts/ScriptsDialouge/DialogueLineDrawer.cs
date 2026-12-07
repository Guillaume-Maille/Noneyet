#if UNITY_EDITOR
// Editor tool: makes each dialogue line in the Inspector show only the fields its type uses,
// with a one-line summary when folded, e.g.  "#3  [Question] org_name — What is your organisation called?"
// Put this file anywhere under Assets/ (the #if keeps it out of builds).
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

[CustomPropertyDrawer(typeof(DialogueLine))]
public class DialogueLineDrawer : PropertyDrawer
{
    static readonly string[] Common   = { "type", "id", "speakerName", "portrait", "side", "text" };
    static readonly string[] SayOnly  = { "goTo", "endAfter", "action" };
    static readonly string[] Choice   = { "choices" };
    static readonly string[] Question = { "answerType", "placeholder", "required", "minLength", "goTo", "endAfter", "action" };

    static IEnumerable<SerializedProperty> VisibleFields(SerializedProperty line)
    {
        foreach (string name in Common) yield return line.FindPropertyRelative(name);

        var type = (DialogueLineType)line.FindPropertyRelative("type").enumValueIndex;
        string[] extra = type == DialogueLineType.Choice ? Choice
                       : type == DialogueLineType.Question ? Question
                       : SayOnly;

        foreach (string name in extra) yield return line.FindPropertyRelative(name);
    }

    public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
    {
        float height = EditorGUIUtility.singleLineHeight;
        if (!property.isExpanded) return height;

        foreach (SerializedProperty field in VisibleFields(property))
        {
            height += EditorGUI.GetPropertyHeight(field, true) + EditorGUIUtility.standardVerticalSpacing;
        }
        return height;
    }

    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        EditorGUI.BeginProperty(position, label, property);

        Rect row = new Rect(position.x, position.y, position.width, EditorGUIUtility.singleLineHeight);
        property.isExpanded = EditorGUI.Foldout(row, property.isExpanded, Summary(property), true);

        if (property.isExpanded)
        {
            EditorGUI.indentLevel++;
            float y = row.yMax + EditorGUIUtility.standardVerticalSpacing;

            foreach (SerializedProperty field in VisibleFields(property))
            {
                float h = EditorGUI.GetPropertyHeight(field, true);
                EditorGUI.PropertyField(new Rect(position.x, y, position.width, h), field, true);
                y += h + EditorGUIUtility.standardVerticalSpacing;
            }
            EditorGUI.indentLevel--;
        }

        EditorGUI.EndProperty();
    }

    static string Summary(SerializedProperty line)
    {
        Match m = Regex.Match(line.propertyPath, @"\[(\d+)\]$");
        string number = m.Success ? "#" + m.Groups[1].Value + "  " : "";

        var type = (DialogueLineType)line.FindPropertyRelative("type").enumValueIndex;
        string id = line.FindPropertyRelative("id").stringValue;
        string text = line.FindPropertyRelative("text").stringValue ?? "";
        text = text.Replace("\n", " ");
        if (text.Length > 50) text = text.Substring(0, 50) + "...";

        return number + "[" + type + "] " + (string.IsNullOrEmpty(id) ? "" : id + " — ") + text;
    }
}
#endif
