using System;
using System.Collections.Generic;

namespace MonopolyGame.Multiplayer.Gameplay
{
    public readonly struct TradeValidationResult
    {
        public TradeValidationResult(bool allowed, string reason)
        {
            Allowed = allowed;
            Reason = reason ?? string.Empty;
        }

        public bool Allowed { get; }
        public string Reason { get; }

        public static TradeValidationResult Ok()
        {
            return new TradeValidationResult(true, string.Empty);
        }

        public static TradeValidationResult Denied(string reason)
        {
            return new TradeValidationResult(false, reason);
        }
    }

    public readonly struct TradeParticipantSnapshot
    {
        public TradeParticipantSnapshot(int pawnSlot, int balance, bool isConnected, bool isEliminated)
        {
            PawnSlot = pawnSlot;
            Balance = balance;
            IsConnected = isConnected;
            IsEliminated = isEliminated;
        }

        public int PawnSlot { get; }
        public int Balance { get; }
        public bool IsConnected { get; }
        public bool IsEliminated { get; }

        public bool IsActiveConnected => IsConnected && !IsEliminated;
    }

    public readonly struct TradePropertySnapshot
    {
        public TradePropertySnapshot(int spaceIndex, int ownerPawnSlot, int colorGroup, int housesBuilt, bool isTradeableType)
        {
            SpaceIndex = spaceIndex;
            OwnerPawnSlot = ownerPawnSlot;
            ColorGroup = colorGroup;
            HousesBuilt = housesBuilt;
            IsTradeableType = isTradeableType;
        }

        public int SpaceIndex { get; }
        public int OwnerPawnSlot { get; }
        public int ColorGroup { get; }
        public int HousesBuilt { get; }
        public bool IsTradeableType { get; }
    }

    public readonly struct TradePropertyOption
    {
        public TradePropertyOption(
            int spaceIndex,
            string displayName,
            int price,
            int baseRent,
            int colorGroup,
            int housesBuilt,
            bool isTradeable,
            string blockedReason)
        {
            SpaceIndex = spaceIndex;
            DisplayName = displayName ?? string.Empty;
            Price = price;
            BaseRent = baseRent;
            ColorGroup = colorGroup;
            HousesBuilt = housesBuilt;
            IsTradeable = isTradeable;
            BlockedReason = blockedReason ?? string.Empty;
        }

        public int SpaceIndex { get; }
        public string DisplayName { get; }
        public int Price { get; }
        public int BaseRent { get; }
        public int ColorGroup { get; }
        public int HousesBuilt { get; }
        public bool IsTradeable { get; }
        public string BlockedReason { get; }
    }

    public readonly struct TradeOfferDraft
    {
        public TradeOfferDraft(
            int initiatorSlot,
            int recipientSlot,
            int initiatorCash,
            int recipientCash,
            IReadOnlyList<int> initiatorSpaces,
            IReadOnlyList<int> recipientSpaces)
        {
            InitiatorSlot = initiatorSlot;
            RecipientSlot = recipientSlot;
            InitiatorCash = initiatorCash;
            RecipientCash = recipientCash;
            InitiatorSpaces = initiatorSpaces ?? Array.Empty<int>();
            RecipientSpaces = recipientSpaces ?? Array.Empty<int>();
        }

        public int InitiatorSlot { get; }
        public int RecipientSlot { get; }
        public int InitiatorCash { get; }
        public int RecipientCash { get; }
        public IReadOnlyList<int> InitiatorSpaces { get; }
        public IReadOnlyList<int> RecipientSpaces { get; }
    }

    public static class TradeRules
    {
        public static TradeValidationResult CanOpenTradeWindow(
            bool isInitialized,
            bool isGameOver,
            bool isResolvingCard,
            bool hasPendingPayment,
            bool hasActiveTrade,
            TurnPhase phase,
            bool isActivePlayer)
        {
            if (!isInitialized)
            {
                return TradeValidationResult.Denied("The game has not started yet.");
            }

            if (isGameOver)
            {
                return TradeValidationResult.Denied("The match has already ended.");
            }

            if (isResolvingCard)
            {
                return TradeValidationResult.Denied("Wait for the current card action to finish.");
            }

            if (hasPendingPayment)
            {
                return TradeValidationResult.Denied("Settle the pending payment before trading.");
            }

            if (hasActiveTrade)
            {
                return TradeValidationResult.Denied("Another trade offer is already active.");
            }

            if (!isActivePlayer)
            {
                return TradeValidationResult.Denied("You can only initiate a trade on your turn.");
            }

            if (phase != TurnPhase.AwaitingRoll && phase != TurnPhase.WaitingForEndTurn)
            {
                return TradeValidationResult.Denied("Trading is only allowed before rolling or before ending your turn.");
            }

            return TradeValidationResult.Ok();
        }

        public static TradeValidationResult CheckPropertyTradeable(
            int spaceIndex,
            int expectedOwnerSlot,
            IReadOnlyList<TradePropertySnapshot> allProperties)
        {
            if (allProperties == null || !TryFindProperty(allProperties, spaceIndex, out TradePropertySnapshot target))
            {
                return TradeValidationResult.Denied("Property could not be found.");
            }

            if (!target.IsTradeableType)
            {
                return TradeValidationResult.Denied("Only property tiles can be traded.");
            }

            if (target.OwnerPawnSlot != expectedOwnerSlot)
            {
                return TradeValidationResult.Denied("The selected player no longer owns one of these properties.");
            }

            if (target.HousesBuilt > 0)
            {
                return TradeValidationResult.Denied("Sell all houses and hotels on a property before trading it.");
            }

            if (target.ColorGroup > 0)
            {
                for (int i = 0; i < allProperties.Count; i++)
                {
                    TradePropertySnapshot sibling = allProperties[i];
                    if (sibling.IsTradeableType &&
                        sibling.ColorGroup == target.ColorGroup &&
                        sibling.HousesBuilt > 0)
                    {
                        return TradeValidationResult.Denied("Sell all buildings in a color group before trading any property from it.");
                    }
                }
            }

            return TradeValidationResult.Ok();
        }

        public static TradeValidationResult ValidateOffer(
            TradeOfferDraft draft,
            IReadOnlyList<TradeParticipantSnapshot> participants,
            IReadOnlyList<TradePropertySnapshot> properties,
            bool isInitialized,
            bool isGameOver,
            bool isResolvingCard,
            bool hasPendingPayment,
            bool hasActiveTrade,
            TurnPhase phase,
            int activeTurnSlot,
            bool validateInitiationWindow = true)
        {
            if (validateInitiationWindow)
            {
                TradeValidationResult windowCheck = CanOpenTradeWindow(
                    isInitialized,
                    isGameOver,
                    isResolvingCard,
                    hasPendingPayment,
                    hasActiveTrade,
                    phase,
                    draft.InitiatorSlot >= 0 && draft.InitiatorSlot == activeTurnSlot);

                if (!windowCheck.Allowed)
                {
                    return windowCheck;
                }
            }
            else
            {
                if (!isInitialized || isGameOver)
                {
                    return TradeValidationResult.Denied("This match is no longer active.");
                }

                if (isResolvingCard || hasPendingPayment)
                {
                    return TradeValidationResult.Denied("Cannot complete trade while a card or payment is pending.");
                }

                if (draft.InitiatorSlot != activeTurnSlot ||
                    (phase != TurnPhase.AwaitingRoll && phase != TurnPhase.WaitingForEndTurn))
                {
                    return TradeValidationResult.Denied("The initiator's turn window has ended.");
                }
            }

            if (draft.InitiatorSlot < 0 || draft.RecipientSlot < 0)
            {
                return TradeValidationResult.Denied("Select a trade partner.");
            }

            if (draft.InitiatorSlot == draft.RecipientSlot)
            {
                return TradeValidationResult.Denied("You cannot trade with yourself.");
            }

            if (!TryFindParticipant(participants, draft.InitiatorSlot, out TradeParticipantSnapshot initiator) ||
                !initiator.IsActiveConnected)
            {
                return TradeValidationResult.Denied("The initiating player is not available.");
            }

            if (!TryFindParticipant(participants, draft.RecipientSlot, out TradeParticipantSnapshot recipient) ||
                !recipient.IsActiveConnected)
            {
                return TradeValidationResult.Denied("The selected trade partner is not available.");
            }

            if (draft.InitiatorCash < 0 || draft.RecipientCash < 0)
            {
                return TradeValidationResult.Denied("Trade cash amounts cannot be negative.");
            }

            if (draft.InitiatorCash > initiator.Balance)
            {
                return TradeValidationResult.Denied("You do not have enough cash for this offer.");
            }

            if (draft.RecipientCash > recipient.Balance)
            {
                return TradeValidationResult.Denied("The selected partner does not have enough cash for this request.");
            }

            IReadOnlyList<int> initiatorSpaces = draft.InitiatorSpaces ?? Array.Empty<int>();
            IReadOnlyList<int> recipientSpaces = draft.RecipientSpaces ?? Array.Empty<int>();

            bool hasProperties = initiatorSpaces.Count > 0 || recipientSpaces.Count > 0;
            if (!hasProperties && draft.InitiatorCash == draft.RecipientCash)
            {
                return TradeValidationResult.Denied("Select at least one property or net cash difference.");
            }

            var seenSpaces = new HashSet<int>();

            for (int i = 0; i < initiatorSpaces.Count; i++)
            {
                int spaceIndex = initiatorSpaces[i];
                if (!seenSpaces.Add(spaceIndex))
                {
                    return TradeValidationResult.Denied("Duplicate property selected in the trade offer.");
                }

                TradeValidationResult propCheck = CheckPropertyTradeable(spaceIndex, draft.InitiatorSlot, properties);
                if (!propCheck.Allowed)
                {
                    return propCheck;
                }
            }

            for (int i = 0; i < recipientSpaces.Count; i++)
            {
                int spaceIndex = recipientSpaces[i];
                if (!seenSpaces.Add(spaceIndex))
                {
                    return TradeValidationResult.Denied("A property cannot appear on both sides of a trade.");
                }

                TradeValidationResult propCheck = CheckPropertyTradeable(spaceIndex, draft.RecipientSlot, properties);
                if (!propCheck.Allowed)
                {
                    return propCheck;
                }
            }

            return TradeValidationResult.Ok();
        }

        private static bool TryFindParticipant(
            IReadOnlyList<TradeParticipantSnapshot> participants,
            int pawnSlot,
            out TradeParticipantSnapshot found)
        {
            if (participants != null)
            {
                for (int i = 0; i < participants.Count; i++)
                {
                    if (participants[i].PawnSlot == pawnSlot)
                    {
                        found = participants[i];
                        return true;
                    }
                }
            }

            found = default;
            return false;
        }

        private static bool TryFindProperty(
            IReadOnlyList<TradePropertySnapshot> properties,
            int spaceIndex,
            out TradePropertySnapshot found)
        {
            if (properties != null)
            {
                for (int i = 0; i < properties.Count; i++)
                {
                    if (properties[i].SpaceIndex == spaceIndex)
                    {
                        found = properties[i];
                        return true;
                    }
                }
            }

            found = default;
            return false;
        }
    }
}