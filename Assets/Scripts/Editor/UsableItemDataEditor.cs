using UnityEditor;
using UnityEngine;

/// <summary>
/// 사용 아이템 데이터 인스펙터를 타입별 관련 설정만 보이도록 정리합니다.
/// </summary>
[CustomEditor(typeof(UsableItemData), true)]
public class UsableItemDataEditor : Editor
{
    #region Unity Lifecycle

    /// <summary>
    /// 사용 아이템 데이터 인스펙터 GUI를 그립니다.
    /// </summary>
    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        DrawBaseItemSection();
        DrawCommonUsableSection();
        DrawTypeSpecificSection();
        DrawFeedbackSection();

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

    private void DrawCommonUsableSection()
    {
        DrawSectionTitle("Common Usable Settings");
        DrawProperty("_fixedTier", "Fixed Tier");
        DrawProperty("_animation", "Animation");
    }

    private void DrawTypeSpecificSection()
    {
        bool drewAnySection = false;

        if (DrawPropertyIfExists("_throwable", "Throwable Settings", "Throwable Data"))
        {
            drewAnySection = true;
        }

        if (DrawPropertyIfExists("_deployable", "Deployable Settings", "Deployable Data"))
        {
            drewAnySection = true;
        }

        if (DrawPropertyIfExists("_securityCamera", "Security Camera Settings", "Security Camera Data"))
        {
            drewAnySection = true;
        }

        if (DrawPropertyIfExists("_statusEffect", "Status Effect", "Status Effect Data"))
        {
            drewAnySection = true;
        }

        if (DrawMagneticGeneratorSection())
        {
            drewAnySection = true;
        }

        if (DrawNeuralReactionBoosterSection())
        {
            drewAnySection = true;
        }

        if (!drewAnySection)
        {
            EditorGUILayout.HelpBox("This usable item type has no additional type-specific settings.", MessageType.Info);
        }
    }

    private bool DrawMagneticGeneratorSection()
    {
        SerializedProperty radius = serializedObject.FindProperty("_radius");
        if (radius == null)
        {
            return false;
        }

        DrawSectionTitle("Magnetic Generator Settings");
        EditorGUILayout.PropertyField(radius, new GUIContent("Radius"));
        DrawProperty("_knockbackDistance", "Knockback Distance");
        DrawProperty("_stunDuration", "Stun Duration");
        DrawProperty("_targetLayers", "Target Layers");
        DrawProperty("_blockLayers", "Block Layers");
        return true;
    }

    private bool DrawNeuralReactionBoosterSection()
    {
        SerializedProperty attackSpeedBonus = serializedObject.FindProperty("_meleeAttackSpeedPercentBonus");
        if (attackSpeedBonus == null)
        {
            return false;
        }

        DrawSectionTitle("신경반응 가속 약 설정");
        EditorGUILayout.PropertyField(attackSpeedBonus, new GUIContent("근접 공격속도 보너스"));
        DrawProperty("_duration", "지속 시간");
        return true;
    }

    private void DrawFeedbackSection()
    {
        DrawSectionTitle("Use Feedback");
        DrawProperty("_useVfxPrefab", "Use VFX Prefab");
        DrawProperty("_useVfxLocalOffset", "Use VFX Local Offset");
        DrawProperty("_useVfxLifetime", "Use VFX Lifetime");
        DrawProperty("_useAudioCue", "Use Audio");
    }

    private bool DrawPropertyIfExists(string propertyName, string title, string label)
    {
        SerializedProperty property = serializedObject.FindProperty(propertyName);
        if (property == null)
        {
            return false;
        }

        DrawSectionTitle(title);
        EditorGUILayout.PropertyField(property, new GUIContent(label), true);
        return true;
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
