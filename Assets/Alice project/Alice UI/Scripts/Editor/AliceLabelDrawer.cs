using UnityEditor;
using UnityEngine;

namespace AliceUISystem.EditorTools
{
    [CustomPropertyDrawer(typeof(AliceLabelAttribute))]
    public class AliceLabelDrawer : PropertyDrawer
    {
        const float LineH = 15f;
        public override float GetPropertyHeight(SerializedProperty p, GUIContent c)
        {
            var a = (AliceLabelAttribute)attribute;
            if (a.lines > 1 && p.propertyType == SerializedPropertyType.String) return EditorGUIUtility.singleLineHeight + a.lines * LineH + 8f;
            return EditorGUI.GetPropertyHeight(p, c, true);
        }
        public override void OnGUI(Rect r, SerializedProperty p, GUIContent c)
        {
            var a = (AliceLabelAttribute)attribute; var label = new GUIContent(a.label, c.tooltip);
            if (a.lines > 1 && p.propertyType == SerializedPropertyType.String)
            {
                var head = new Rect(r.x, r.y, r.width, EditorGUIUtility.singleLineHeight); EditorGUI.LabelField(head, label);
                var body = new Rect(r.x, head.yMax + 1f, r.width, r.height - head.height - 4f);
                EditorGUI.BeginChangeCheck(); var st = new GUIStyle(EditorStyles.textArea) { wordWrap = true };
                string v = EditorGUI.TextArea(body, p.stringValue, st); if (EditorGUI.EndChangeCheck()) p.stringValue = v;
            }
            else EditorGUI.PropertyField(r, p, label, true);
        }
    }
}
