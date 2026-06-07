using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// GamePlayTest 전용 카드 강제 지급 확장입니다.
/// </summary>
public partial class PlayerCardSystem
{
    #region GamePlayTest Methods

    /// <summary>
    /// 테스트 UI에서 선택한 카드를 즉시 지급합니다.
    /// </summary>
    public bool EditorGrantTestCard(string cardId)
    {
        if (!IsServerInitialized)
        {
            Debug.LogWarning("[PlayerCardSystem] EditorGrantTestCard는 서버에서만 호출할 수 있습니다.");
            return false;
        }

        if (_cardConfig == null)
        {
            Debug.LogWarning("[PlayerCardSystem] CardConfig가 없어 테스트 카드 지급을 진행할 수 없습니다.");
            return false;
        }

        CardData selectedCard = _cardConfig.GetCardById(cardId);
        if (selectedCard == null)
        {
            Debug.LogWarning($"[PlayerCardSystem] 테스트 카드 지급 실패: CardID '{cardId}'를 찾을 수 없습니다.");
            return false;
        }

        List<string> previousCardIds = new List<string>(OwnedCardIds);
        List<string> rebuiltCardIds = EditorBuildCardGrantList(selectedCard, previousCardIds, out bool selectedAdded);

        OwnedCardIds.Clear();
        for (int i = 0; i < rebuiltCardIds.Count; i++)
        {
            OwnedCardIds.Add(rebuiltCardIds[i]);
        }

        RebuildStats();

        if (selectedAdded)
        {
            EditorInvokeOnAcquired(selectedCard);
        }

        Debug.Log($"[PlayerCardSystem] 테스트 카드 지급 완료: {selectedCard.CardName} ({selectedCard.CardID})");
        return true;
    }

    #endregion

    #region GamePlayTest Helpers

    private List<string> EditorBuildCardGrantList(CardData selectedCard, List<string> previousCardIds, out bool selectedAdded)
    {
        List<string> result = new List<string>();

        for (int i = 0; i < previousCardIds.Count; i++)
        {
            string existingCardId = previousCardIds[i];
            CardData existingCard = _cardConfig.GetCardById(existingCardId);
            if (existingCard == null)
            {
                continue;
            }

            if (EditorShouldRemoveForSelectedCard(selectedCard, existingCard))
            {
                continue;
            }

            result.Add(existingCard.CardID);
        }

        bool canDuplicate = EditorCanDuplicateCard(selectedCard);
        bool alreadyContainsSelected = result.Contains(selectedCard.CardID);
        selectedAdded = canDuplicate || !alreadyContainsSelected;

        if (selectedAdded)
        {
            result.Add(selectedCard.CardID);
        }

        return result;
    }

    private bool EditorShouldRemoveForSelectedCard(CardData selectedCard, CardData existingCard)
    {
        if (selectedCard == null || existingCard == null)
        {
            return false;
        }

        if (selectedCard.CardID == existingCard.CardID)
        {
            return false;
        }

        if (EditorIsMutuallyExclusive(selectedCard, existingCard))
        {
            return true;
        }

        if (EditorIsStatBoostCard(selectedCard))
        {
            return false;
        }

        if (EditorIsSpecialAbilityCard(existingCard) &&
            selectedCard.Category == existingCard.Category &&
            existingCard.AbilityID == selectedCard.AbilityID)
        {
            return true;
        }

        if (selectedCard.Category == AbilityCategory.Common)
        {
            return EditorIsSpecialAbilityCard(existingCard) &&
                   existingCard.Category == AbilityCategory.Common &&
                   existingCard.AbilityID != selectedCard.AbilityID;
        }

        return EditorIsSpecialAbilityCard(existingCard) &&
               existingCard.Category != AbilityCategory.Common &&
               existingCard.AbilityID != selectedCard.AbilityID;
    }

    private bool EditorCanDuplicateCard(CardData card)
    {
        return card != null &&
               !card.IsUnique &&
               EditorIsStatBoostCard(card);
    }

    private bool EditorIsMutuallyExclusive(CardData left, CardData right)
    {
        return EditorContainsMutualExclusiveCard(left, right.CardID) ||
               EditorContainsMutualExclusiveCard(right, left.CardID);
    }

    private static bool EditorContainsMutualExclusiveCard(CardData sourceCard, string targetCardId)
    {
        if (sourceCard == null || sourceCard.MutuallyExclusiveCards == null)
        {
            return false;
        }

        for (int i = 0; i < sourceCard.MutuallyExclusiveCards.Count; i++)
        {
            CardData excludedCard = sourceCard.MutuallyExclusiveCards[i];
            if (excludedCard != null && excludedCard.CardID == targetCardId)
            {
                return true;
            }
        }

        return false;
    }

    private bool EditorIsSpecialAbilityCard(CardData card)
    {
        return card != null && !EditorIsStatBoostCard(card);
    }

    private bool EditorIsStatBoostCard(CardData card)
    {
        if (card == null || string.IsNullOrEmpty(card.AbilityID))
        {
            return false;
        }

        ICardModifier modifier = CardModifierFactory.Create(card.AbilityID);
        return modifier is StatBoostModifierBase || modifier is FixedStatBoostModifierBase;
    }

    private void EditorInvokeOnAcquired(CardData card)
    {
        if (card == null || _playerCombat == null || string.IsNullOrEmpty(card.AbilityID))
        {
            return;
        }

        if (_modifierById.TryGetValue(card.AbilityID, out ICardModifier modifier) && modifier != null)
        {
            modifier.OnAcquired(_playerCombat);
        }
    }

    #endregion
}
