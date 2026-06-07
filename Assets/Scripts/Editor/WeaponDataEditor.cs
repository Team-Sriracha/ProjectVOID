using UnityEditor;
using UnityEngine;

/// <summary>
/// 무기 데이터 인스펙터를 의미 단위 config 섹션으로 정리합니다.
/// </summary>
[CustomEditor(typeof(WeaponData), true)]
public class WeaponDataEditor : Editor
{
    #region Unity Lifecycle

    /// <summary>
    /// 무기 데이터 인스펙터 GUI를 그립니다.
    /// </summary>
    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        DrawBaseItemSection();
        DrawCommonWeaponSection();
        DrawTypeSpecificSection();

        serializedObject.ApplyModifiedProperties();
    }

    #endregion

    #region Drawing

    private void DrawBaseItemSection()
    {
        DrawSectionTitle("Basic Info");
        DrawProperty("_itemID", "Item ID");
        DrawProperty("_itemName", "Item Name");
        DrawProperty("_description", "Description");
        DrawProperty("_detailDescription", "Detail Description");
        DrawProperty("_icon", "Icon");
        DrawProperty("_modelPrefab", "Model Prefab");
        DrawProperty("_pickupAudioCue", "Pickup Audio");
    }

    private void DrawCommonWeaponSection()
    {
        DrawSectionTitle("Common Weapon Settings");
        DrawProperty("_combat", "Combat");
        DrawProperty("_presentation", "Presentation");
    }

    private void DrawTypeSpecificSection()
    {
        DrawGunSection();
        DrawMeleeSection();
    }

    private void DrawGunSection()
    {
        bool hasGunSection = serializedObject.FindProperty("_ammo") != null;
        if (!hasGunSection)
        {
            return;
        }

        DrawSectionTitle("Gun Settings");
        DrawProperty("_ammo", "Ammo");
        DrawProperty("_projectile", "Projectile");
        DrawProperty("_ballistic", "Ballistic");
        DrawProperty("_firePattern", "Fire Pattern");
        DrawProperty("_fov", "FOV");
        DrawProperty("_muzzleFlashPrefab", "Muzzle Flash Prefab");
        DrawProperty("_recoil", "Recoil");
        DrawProperty("_audio", "Audio");
    }

    private void DrawMeleeSection()
    {
        bool hasMeleeSection = serializedObject.FindProperty("_attack") != null;
        if (!hasMeleeSection)
        {
            return;
        }

        DrawSectionTitle("Melee Settings");
        DrawProperty("_attack", "Attack");
        DrawProperty("_fov", "FOV");
        DrawProperty("_feedback", "Feedback");
        DrawProperty("_animation", "Animation");
        DrawProperty("_skill", "Skill");
    }

    private void DrawSectionTitle(string title)
    {
        EditorGUILayout.Space(8f);
        EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
    }

    private void DrawProperty(string propertyName, string label)
    {
        SerializedProperty property = serializedObject.FindProperty(propertyName);
        if (property == null)
        {
            EditorGUILayout.HelpBox($"Missing serialized field: {propertyName}", MessageType.Warning);
            return;
        }

        EditorGUILayout.PropertyField(property, new GUIContent(label), true);
    }

    #endregion
}
