using UnityEditor;
using UnityEngine;

/// <summary>
/// DamageReactionConfig를 히트플래시/넉백 체크박스 중심으로 명확하게 표시합니다.
/// </summary>
[CustomPropertyDrawer(typeof(DamageReactionConfig))]
public class DamageReactionConfigDrawer : PropertyDrawer
{
    #region Constants

    private const int HIT_FLASH_MASK = 1 << 0;
    private const int KNOCKBACK_MASK = 1 << 1;

    #endregion

    #region Static Fields

    private static readonly string[] s_reactionLabels =
    {
        "HitFlash",
        "Knockback"
    };

    #endregion

    #region Unity GUI

    /// <summary>
    /// DamageReactionConfig 인스펙터 GUI를 그립니다.
    /// </summary>
    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        EditorGUI.BeginProperty(position, label, property);

        Rect currentRect = GetLineRect(position, 0);
        property.isExpanded = EditorGUI.Foldout(currentRect, property.isExpanded, label, true);

        if (property.isExpanded)
        {
            EditorGUI.indentLevel++;
            DrawExpandedProperties(position, property);
            EditorGUI.indentLevel--;
        }

        EditorGUI.EndProperty();
    }

    /// <summary>
    /// DamageReactionConfig가 차지할 인스펙터 높이를 반환합니다.
    /// </summary>
    public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
    {
        int lineCount = 1;
        if (property.isExpanded)
        {
            lineCount += 2;

            SerializedProperty useExplicitKnockbackProperty = property.FindPropertyRelative("_useExplicitKnockback");
            if (useExplicitKnockbackProperty != null && useExplicitKnockbackProperty.boolValue)
            {
                lineCount += 2;
            }
        }

        return (EditorGUIUtility.singleLineHeight * lineCount) +
               (EditorGUIUtility.standardVerticalSpacing * Mathf.Max(0, lineCount - 1));
    }

    #endregion

    #region Drawing

    private static void DrawExpandedProperties(Rect position, SerializedProperty property)
    {
        SerializedProperty flagsProperty = property.FindPropertyRelative("_flags");
        SerializedProperty useExplicitKnockbackProperty = property.FindPropertyRelative("_useExplicitKnockback");
        SerializedProperty knockbackDistanceProperty = property.FindPropertyRelative("_knockbackDistance");
        SerializedProperty knockbackDurationProperty = property.FindPropertyRelative("_knockbackDuration");

        int lineIndex = 1;
        DamageReactionFlags flags = DrawReactionFlags(GetLineRect(position, lineIndex++), flagsProperty);
        bool usesKnockback = (flags & DamageReactionFlags.Knockback) == DamageReactionFlags.Knockback;

        using (new EditorGUI.DisabledScope(!usesKnockback))
        {
            if (useExplicitKnockbackProperty != null)
            {
                EditorGUI.PropertyField(
                    GetLineRect(position, lineIndex),
                    useExplicitKnockbackProperty,
                    new GUIContent("명시적 넉백 사용", "대상 기본 넉백 대신 이 공격 패턴의 거리/시간을 사용합니다."));
            }

            lineIndex++;
        }

        bool shouldDrawExplicitKnockback = useExplicitKnockbackProperty != null && useExplicitKnockbackProperty.boolValue;
        if (!shouldDrawExplicitKnockback)
        {
            return;
        }

        using (new EditorGUI.DisabledScope(!usesKnockback))
        {
            if (knockbackDistanceProperty != null)
            {
                EditorGUI.PropertyField(
                    GetLineRect(position, lineIndex),
                    knockbackDistanceProperty,
                    new GUIContent("넉백 거리"));
            }

            lineIndex++;

            if (knockbackDurationProperty != null)
            {
                EditorGUI.PropertyField(
                    GetLineRect(position, lineIndex),
                    knockbackDurationProperty,
                    new GUIContent("넉백 지속 시간"));
            }
        }
    }

    private static DamageReactionFlags DrawReactionFlags(Rect rect, SerializedProperty flagsProperty)
    {
        DamageReactionFlags currentFlags = flagsProperty != null
            ? DamageReactionData.SanitizeFlags((DamageReactionFlags)flagsProperty.intValue)
            : DamageReactionFlags.None;

        int currentMask = ConvertFlagsToMask(currentFlags);
        int selectedMask = EditorGUI.MaskField(
            rect,
            new GUIContent("피격 반응", "이 공격이 대상에게 재생할 피격 반응입니다. 여러 항목을 동시에 선택할 수 있습니다."),
            currentMask,
            s_reactionLabels);

        DamageReactionFlags selectedFlags = ConvertMaskToFlags(selectedMask);
        if (flagsProperty != null)
        {
            flagsProperty.intValue = (int)selectedFlags;
        }

        return selectedFlags;
    }

    #endregion

    #region Helper Methods

    private static Rect GetLineRect(Rect position, int lineIndex)
    {
        float lineHeight = EditorGUIUtility.singleLineHeight;
        float lineSpacing = EditorGUIUtility.standardVerticalSpacing;
        return new Rect(
            position.x,
            position.y + ((lineHeight + lineSpacing) * lineIndex),
            position.width,
            lineHeight);
    }

    private static int ConvertFlagsToMask(DamageReactionFlags flags)
    {
        flags = DamageReactionData.SanitizeFlags(flags);
        int mask = 0;

        if ((flags & DamageReactionFlags.HitFlash) == DamageReactionFlags.HitFlash)
        {
            mask |= HIT_FLASH_MASK;
        }

        if ((flags & DamageReactionFlags.Knockback) == DamageReactionFlags.Knockback)
        {
            mask |= KNOCKBACK_MASK;
        }

        return mask;
    }

    private static DamageReactionFlags ConvertMaskToFlags(int mask)
    {
        DamageReactionFlags flags = DamageReactionFlags.None;

        if ((mask & HIT_FLASH_MASK) != 0)
        {
            flags |= DamageReactionFlags.HitFlash;
        }

        if ((mask & KNOCKBACK_MASK) != 0)
        {
            flags |= DamageReactionFlags.Knockback;
        }

        return flags;
    }

    #endregion
}
