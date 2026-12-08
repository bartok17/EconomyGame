using System;
using System.Collections.Generic;
using MonopolyGame.Board;
using MonopolyGame.Cards;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace MonopolyGame.Multiplayer.Gameplay
{
    public sealed partial class MultiplayerGameSessionController
    {
        private static readonly Color[] FallbackPropertyGroupColors =
        {
            new Color(0.54f, 0.35f, 0.22f),
            new Color(0.48f, 0.74f, 0.90f),
            new Color(0.85f, 0.42f, 0.68f),
            new Color(0.92f, 0.58f, 0.22f),
            new Color(0.84f, 0.18f, 0.20f),
            new Color(0.94f, 0.80f, 0.18f),
            new Color(0.22f, 0.68f, 0.32f),
            new Color(0.14f, 0.24f, 0.62f)
        };

        private readonly NetworkVariable<TradeOfferState> activeTradeOfferNet = new NetworkVariable<TradeOfferState>(
            default,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private NetworkList<ActionCardHandEntry> allActionCardHandsNet;
        private int nextTradeOfferId = 1;
        private bool tradeCallbacksRegistered;
        private bool isExecutingTradeTransfer;
        private bool isSyncingActionCardHandsNet;
        private BoardTileTemplate cachedBoardTemplate;

        public event Action TradeChanged;
        public event Action<string> TradeRejected;

        public TradeOfferState ActiveTradeOffer => activeTradeOfferNet.Value;
        public bool HasActiveTradeOffer => activeTradeOfferNet.Value.HasActiveOffer;

        public bool IsLocalPlayerTradeInitiator =>
            HasActiveTradeOffer && ActiveTradeOffer.InitiatorPawnSlot == GetLocalPawnSlot();

        public bool IsLocalPlayerTradeRecipient =>
            HasActiveTradeOffer && ActiveTradeOffer.RecipientPawnSlot == GetLocalPawnSlot();

        public bool CanInitiateTrade
        {
            get
            {
                int localSlot = GetLocalPawnSlot();
                if (localSlot < 0)
                {
                    return false;
                }

                TradeValidationResult check = TradeRules.CanOpenTradeWindow(
                    IsInitialized,
                    IsGameOver,
                    IsResolvingCardAction,
                    HasPendingPayment,
                    HasActiveTradeOffer,
                    CurrentPhase,
                    IsLocalPlayersTurn);

                if (!check.Allowed)
                {
                    return false;
                }

                return GetTradePartnersForSlot(localSlot).Count > 0;
            }
        }
        
        public IReadOnlyList<ActionCardHandEntry> GetPlayerActionCards(int pawnSlot)
        {
            if (pawnSlot < 0)
            {
                return Array.Empty<ActionCardHandEntry>();
            }

            if (IsServer && _actionCardService != null && _actionCardService.IsInitialized)
            {
                return _actionCardService.GetHandEntries(pawnSlot);
            }

            var result = new List<ActionCardHandEntry>();
            if (allActionCardHandsNet == null)
            {
                return result;
            }

            for (int i = 0; i < allActionCardHandsNet.Count; i++)
            {
                ActionCardHandEntry entry = allActionCardHandsNet[i];
                if (entry.PawnSlot == pawnSlot)
                {
                    result.Add(entry);
                }
            }

            result.Sort((a, b) => a.InstanceId.CompareTo(b.InstanceId));
            return result;
        }

        public IReadOnlyList<CardPlayerState> GetTradePartnerCandidates()
        {
            int localSlot = GetLocalPawnSlot();
            return localSlot >= 0
                ? GetTradePartnersForSlot(localSlot)
                : Array.Empty<CardPlayerState>();
        }

        public IReadOnlyList<CardPlayerState> GetTradePartnersForSlot(int initiatorSlot)
        {
            var partners = new List<CardPlayerState>();
            if (_economyService == null || initiatorSlot < 0)
            {
                return partners;
            }

            IReadOnlyList<PlayerEconomyState> states = _economyService.GetAllEconomyStates();
            for (int i = 0; i < states.Count; i++)
            {
                PlayerEconomyState state = states[i];
                if (state.PawnSlot == initiatorSlot)
                {
                    continue;
                }

                if (GetParticipantStatus(state.PawnSlot) != ParticipantSessionStatus.Connected)
                {
                    continue;
                }

                partners.Add(new CardPlayerState(
                    state.PawnSlot,
                    state.PawnSlot,
                    state.PlayerId.ToString(),
                    state.DisplayName.ToString(),
                    state.Balance));
            }

            return partners;
        }

        public IReadOnlyList<TradePropertyOption> GetTradeablePropertiesForSlot(int pawnSlot)
        {
            var result = new List<TradePropertyOption>();
            if (_economyService == null || boardManager == null || pawnSlot < 0)
            {
                return result;
            }

            List<TradePropertySnapshot> propertySnapshots = BuildTradePropertySnapshots();
            IReadOnlyList<PropertyOwnershipState> ownerships = _economyService.GetAllPropertyOwnerships();

            for (int i = 0; i < ownerships.Count; i++)
            {
                PropertyOwnershipState ownership = ownerships[i];
                if (ownership.OwnerPawnSlot != pawnSlot ||
                    ownership.SpaceIndex < 0 ||
                    ownership.SpaceIndex >= boardManager.SpaceCount)
                {
                    continue;
                }

                BoardSpaceView space = boardManager.GetSpace(ownership.SpaceIndex);
                if (space == null || space.type != BoardSpaceType.Property)
                {
                    continue;
                }

                TradeValidationResult check = TradeRules.CheckPropertyTradeable(
                    ownership.SpaceIndex,
                    pawnSlot,
                    propertySnapshots);

                result.Add(new TradePropertyOption(
                    space.index,
                    space.displayName,
                    space.price,
                    GetPropertyRent(space.index),
                    space.colorGroup,
                    ownership.HousesBuilt,
                    check.Allowed,
                    check.Reason));
            }

            result.Sort((a, b) => a.SpaceIndex.CompareTo(b.SpaceIndex));
            return result;
        }
        
        public IReadOnlyList<TradeCardOption> GetTradeableActionCardsForSlot(int pawnSlot)
        {
            var result = new List<TradeCardOption>();
            if (pawnSlot < 0)
            {
                return result;
            }

            IReadOnlyList<ActionCardHandEntry> entries = GetPlayerActionCards(pawnSlot);
            for (int i = 0; i < entries.Count; i++)
            {
                ActionCardHandEntry entry = entries[i];
                string cardId = entry.CardId.ToString();
                bool hasDef = ActionCardCatalog.TryGetDefinition(cardId, out ActionCardDefinition definition);
                bool isPassive = hasDef && definition.Timing == CardTiming.Passive;

                string displayName = entry.DisplayName.ToString();
                if (string.IsNullOrWhiteSpace(displayName))
                {
                    displayName = hasDef ? definition.DisplayName : cardId;
                }

                string shortLabel = entry.ShortLabel.ToString();
                if (string.IsNullOrWhiteSpace(shortLabel) && hasDef)
                {
                    shortLabel = definition.ShortLabel;
                }

                string description = entry.Description.ToString();
                if (string.IsNullOrWhiteSpace(description) && hasDef)
                {
                    description = definition.Description;
                }

                result.Add(new TradeCardOption(
                    entry.InstanceId,
                    cardId,
                    displayName,
                    shortLabel,
                    description,
                    isPassive));
            }

            result.Sort((a, b) => a.InstanceId.CompareTo(b.InstanceId));
            return result;
        }

        public string GetPlayerDisplayName(int pawnSlot)
        {
            if (pawnSlot < 0)
            {
                return string.Empty;
            }

            if (_economyService != null)
            {
                PlayerEconomyState state = _economyService.GetPlayerState(pawnSlot);
                string name = state.DisplayName.ToString();
                if (!string.IsNullOrWhiteSpace(name))
                {
                    return name;
                }
            }

            string machineName = turnStateMachine.GetParticipantName(pawnSlot);
            return string.IsNullOrWhiteSpace(machineName) ? $"Player {pawnSlot + 1}" : machineName;
        }

        public Color GetPropertyGroupColor(int spaceIndex)
        {
            if (boardManager == null || spaceIndex < 0 || spaceIndex >= boardManager.SpaceCount)
            {
                return Color.white;
            }

            BoardSpaceView space = boardManager.GetSpace(spaceIndex);
            if (space == null || space.colorGroup <= 0)
            {
                return Color.white;
            }

            if (cachedBoardTemplate == null)
            {
                BoardGenerator generator = boardManager.GetComponent<BoardGenerator>() ?? FindAnyObjectByType<BoardGenerator>();
                cachedBoardTemplate = generator != null && generator.Definition != null
                    ? generator.Definition.Template
                    : null;
            }

            if (cachedBoardTemplate != null)
            {
                return cachedBoardTemplate.GetGroupColor(space.colorGroup);
            }

            int index = (space.colorGroup - 1) % FallbackPropertyGroupColors.Length;
            return FallbackPropertyGroupColors[index];
        }

        public bool RequestProposeTrade(
            int recipientPawnSlot,
            int initiatorCash,
            int recipientCash,
            IReadOnlyList<int> initiatorSpaceIndices,
            IReadOnlyList<int> recipientSpaceIndices,
            out string error)
        {
            return RequestProposeTrade(
                recipientPawnSlot,
                initiatorCash,
                recipientCash,
                initiatorSpaceIndices,
                recipientSpaceIndices,
                null,
                null,
                out error);
        }

        public bool RequestProposeTrade(
            int recipientPawnSlot,
            int initiatorCash,
            int recipientCash,
            IReadOnlyList<int> initiatorSpaceIndices,
            IReadOnlyList<int> recipientSpaceIndices,
            IReadOnlyList<int> initiatorCardInstanceIds,
            IReadOnlyList<int> recipientCardInstanceIds,
            out string error)
        {
            int localSlot = GetLocalPawnSlot();
            if (localSlot < 0)
            {
                error = "You are not seated in this match.";
                return false;
            }

            if (!TradeOfferState.TryEncodePropertyMask(initiatorSpaceIndices, out ulong initiatorMask) ||
                !TradeOfferState.TryEncodePropertyMask(recipientSpaceIndices, out ulong recipientMask))
            {
                error = "Invalid property selection.";
                return false;
            }

            if (!TradeOfferState.TryEncodeCardIds(initiatorCardInstanceIds, out FixedString64Bytes initiatorCards) ||
                !TradeOfferState.TryEncodeCardIds(recipientCardInstanceIds, out FixedString64Bytes recipientCards))
            {
                error = "Invalid action card selection.";
                return false;
            }

            TradeValidationResult check = ValidateTradeProposalData(
                localSlot,
                recipientPawnSlot,
                initiatorCash,
                recipientCash,
                initiatorSpaceIndices,
                recipientSpaceIndices,
                initiatorCardInstanceIds,
                recipientCardInstanceIds,
                validateInitiationWindow: true);

            if (!check.Allowed)
            {
                error = check.Reason;
                return false;
            }

            if (IsServer)
            {
                return TryProposeTradeOnServer(
                    localSlot,
                    recipientPawnSlot,
                    initiatorCash,
                    recipientCash,
                    initiatorSpaceIndices,
                    recipientSpaceIndices,
                    initiatorCardInstanceIds,
                    recipientCardInstanceIds,
                    out error);
            }

            ProposeTradeServerRpc(
                recipientPawnSlot,
                initiatorCash,
                recipientCash,
                initiatorMask,
                recipientMask,
                initiatorCards,
                recipientCards);
            error = string.Empty;
            return true;
        }

        public void RequestAcceptTrade(int offerId)
        {
            if (IsServer)
            {
                int localSlot = GetLocalPawnSlot();
                if (!TryRespondToTradeOnServer(localSlot, offerId, accept: true, out string error) &&
                    !string.IsNullOrEmpty(error))
                {
                    TradeRejected?.Invoke(error);
                }

                return;
            }

            RespondToTradeServerRpc(offerId, accept: true);
        }

        public void RequestDeclineTrade(int offerId)
        {
            if (IsServer)
            {
                int localSlot = GetLocalPawnSlot();
                TryRespondToTradeOnServer(localSlot, offerId, accept: false, out _);
                return;
            }

            RespondToTradeServerRpc(offerId, accept: false);
        }

        public void RequestCancelTrade(int offerId)
        {
            if (IsServer)
            {
                int localSlot = GetLocalPawnSlot();
                TryCancelTradeOnServer(localSlot, offerId, out _);
                return;
            }

            CancelTradeServerRpc(offerId);
        }

        public bool TryProposeTradeOnServer(
            int initiatorSlot,
            int recipientSlot,
            int initiatorCash,
            int recipientCash,
            IReadOnlyList<int> initiatorSpaceIndices,
            IReadOnlyList<int> recipientSpaceIndices,
            out string error)
        {
            return TryProposeTradeOnServer(
                initiatorSlot,
                recipientSlot,
                initiatorCash,
                recipientCash,
                initiatorSpaceIndices,
                recipientSpaceIndices,
                null,
                null,
                out error);
        }

        public bool TryProposeTradeOnServer(
            int initiatorSlot,
            int recipientSlot,
            int initiatorCash,
            int recipientCash,
            IReadOnlyList<int> initiatorSpaceIndices,
            IReadOnlyList<int> recipientSpaceIndices,
            IReadOnlyList<int> initiatorCardInstanceIds,
            IReadOnlyList<int> recipientCardInstanceIds,
            out string error)
        {
            if (!IsServer)
            {
                error = "Only the server can create trade offers.";
                return false;
            }

            TradeValidationResult check = ValidateTradeProposalData(
                initiatorSlot,
                recipientSlot,
                initiatorCash,
                recipientCash,
                initiatorSpaceIndices,
                recipientSpaceIndices,
                initiatorCardInstanceIds,
                recipientCardInstanceIds,
                validateInitiationWindow: true);

            if (!check.Allowed)
            {
                error = check.Reason;
                return false;
            }

            if (!TradeOfferState.TryEncodePropertyMask(initiatorSpaceIndices, out ulong initiatorMask) ||
                !TradeOfferState.TryEncodePropertyMask(recipientSpaceIndices, out ulong recipientMask))
            {
                error = "Selected properties could not be encoded.";
                return false;
            }
            
            if (!TradeOfferState.TryEncodeCardIds(initiatorCardInstanceIds, out FixedString64Bytes initiatorCards) ||
                !TradeOfferState.TryEncodeCardIds(recipientCardInstanceIds, out FixedString64Bytes recipientCards))
            {
                error = "Selected action cards could not be encoded.";
                return false;
            }

            int offerId = nextTradeOfferId++;
            activeTradeOfferNet.Value = new TradeOfferState(
                isActive: true,
                offerId: offerId,
                initiatorPawnSlot: initiatorSlot,
                recipientPawnSlot: recipientSlot,
                initiatorCash: initiatorCash,
                recipientCash: recipientCash,
                initiatorPropertyMask: initiatorMask,
                recipientPropertyMask: recipientMask,
                initiatorCardIds: initiatorCards,
                recipientCardIds: recipientCards);

            string initiatorName = GetPlayerDisplayName(initiatorSlot);
            string recipientName = GetPlayerDisplayName(recipientSlot);
            SetTradeEconomyMessage($"{initiatorName} sent a trade offer to {recipientName}.");
            TradeChanged?.Invoke();

            error = string.Empty;
            return true;
        }

        public bool TryRespondToTradeOnServer(int responderSlot, int offerId, bool accept, out string error)
        {
            if (!IsServer)
            {
                error = "Only the server can resolve trade offers.";
                return false;
            }

            TradeOfferState offer = activeTradeOfferNet.Value;
            if (!offer.HasActiveOffer || offer.OfferId != offerId)
            {
                error = "This trade offer is no longer active.";
                return false;
            }

            if (responderSlot != offer.RecipientPawnSlot)
            {
                error = "Only the receiving player can respond to this offer.";
                return false;
            }

            string initiatorName = GetPlayerDisplayName(offer.InitiatorPawnSlot);
            string recipientName = GetPlayerDisplayName(offer.RecipientPawnSlot);

            if (!accept)
            {
                ClearActiveTradeServer();
                SetTradeEconomyMessage($"{recipientName} declined {initiatorName}'s trade offer.");
                error = string.Empty;
                return true;
            }

            TradeValidationResult validation = ValidateExistingOfferOnServer(offer);
            if (!validation.Allowed)
            {
                ClearActiveTradeServer();
                SetTradeEconomyMessage($"Trade cancelled: {validation.Reason}");
                error = validation.Reason;
                return false;
            }

            ExecuteTradeTransferServer(offer);
            error = string.Empty;
            return true;
        }

        public bool TryCancelTradeOnServer(int requesterSlot, int offerId, out string error)
        {
            if (!IsServer)
            {
                error = "Only the server can cancel trade offers.";
                return false;
            }

            TradeOfferState offer = activeTradeOfferNet.Value;
            if (!offer.HasActiveOffer || offer.OfferId != offerId)
            {
                error = "This trade offer is no longer active.";
                return false;
            }

            if (requesterSlot != offer.InitiatorPawnSlot)
            {
                error = "Only the offer sender can cancel this trade.";
                return false;
            }

            string initiatorName = GetPlayerDisplayName(offer.InitiatorPawnSlot);
            ClearActiveTradeServer();
            SetTradeEconomyMessage($"{initiatorName} cancelled the trade offer.");
            error = string.Empty;
            return true;
        }

        [ServerRpc(RequireOwnership = false)]
        private void ProposeTradeServerRpc(
            int recipientSlot,
            int initiatorCash,
            int recipientCash,
            ulong initiatorPropertyMask,
            ulong recipientPropertyMask,
            FixedString64Bytes initiatorCardIds,
            FixedString64Bytes recipientCardIds,
            ServerRpcParams serverRpcParams = default)
        {
            if (!IsServer)
            {
                return;
            }

            ulong senderClientId = serverRpcParams.Receive.SenderClientId;
            TurnParticipant sender = turnStateMachine.FindConnectedParticipantByClientId(senderClientId);
            if (sender == null || !turnStateMachine.IsAuthorizedTurnRequest(senderClientId))
            {
                SendTradeRejectedToClient(senderClientId, "Only the active connected player can propose a trade.");
                return;
            }

            int spaceCount = boardManager != null ? boardManager.SpaceCount : 0;
            if (TradeOfferState.HasOutOfRangeBits(initiatorPropertyMask, spaceCount) ||
                TradeOfferState.HasOutOfRangeBits(recipientPropertyMask, spaceCount))
            {
                SendTradeRejectedToClient(senderClientId, "Invalid board property in trade proposal.");
                return;
            }

            var initiatorSpaces = new List<int>();
            var recipientSpaces = new List<int>();
            TradeOfferState.DecodePropertyMask(initiatorPropertyMask, spaceCount, initiatorSpaces);
            TradeOfferState.DecodePropertyMask(recipientPropertyMask, spaceCount, recipientSpaces);
            
            var initiatorCards = new List<int>();
            var recipientCards = new List<int>();
            if (!TradeOfferState.TryDecodeCardIds(initiatorCardIds, initiatorCards) ||
                !TradeOfferState.TryDecodeCardIds(recipientCardIds, recipientCards))
            {
                SendTradeRejectedToClient(senderClientId, "Invalid action card in trade proposal.");
                return;
            }

            if (!TryProposeTradeOnServer(
                    sender.TurnIndex,
                    recipientSlot,
                    initiatorCash,
                    recipientCash,
                    initiatorSpaces,
                    recipientSpaces,
                    initiatorCards,
                    recipientCards,
                    out string error))
            {
                SendTradeRejectedToClient(senderClientId, error);
            }
        }

        [ServerRpc(RequireOwnership = false)]
        private void RespondToTradeServerRpc(int offerId, bool accept, ServerRpcParams serverRpcParams = default)
        {
            if (!IsServer)
            {
                return;
            }

            ulong senderClientId = serverRpcParams.Receive.SenderClientId;
            TurnParticipant sender = turnStateMachine.FindConnectedParticipantByClientId(senderClientId);
            if (sender == null)
            {
                SendTradeRejectedToClient(senderClientId, "Only active connected players can respond to a trade.");
                return;
            }

            if (!TryRespondToTradeOnServer(sender.TurnIndex, offerId, accept, out string error))
            {
                SendTradeRejectedToClient(senderClientId, error);
            }
        }

        [ServerRpc(RequireOwnership = false)]
        private void CancelTradeServerRpc(int offerId, ServerRpcParams serverRpcParams = default)
        {
            if (!IsServer)
            {
                return;
            }

            ulong senderClientId = serverRpcParams.Receive.SenderClientId;
            TurnParticipant sender = turnStateMachine.FindConnectedParticipantByClientId(senderClientId);
            if (sender == null)
            {
                return;
            }

            if (!TryCancelTradeOnServer(sender.TurnIndex, offerId, out string error) &&
                !string.IsNullOrEmpty(error))
            {
                SendTradeRejectedToClient(senderClientId, error);
            }
        }

        [ClientRpc]
        private void NotifyTradeRejectedClientRpc(string reason, ClientRpcParams clientRpcParams = default)
        {
            TradeRejected?.Invoke(reason ?? string.Empty);
        }

        private void SendTradeRejectedToClient(ulong targetClientId, string reason)
        {
            if (string.IsNullOrEmpty(reason))
            {
                return;
            }

            if (NetworkManager.Singleton != null && targetClientId == NetworkManager.Singleton.LocalClientId)
            {
                TradeRejected?.Invoke(reason);
                return;
            }

            NotifyTradeRejectedClientRpc(reason, BuildSingleClientParams(targetClientId));
        }

        private void InitializeTradeCallbacks()
        {
            CleanupTradeCallbacks();

            activeTradeOfferNet.OnValueChanged += HandleActiveTradeOfferChanged;
            if (allActionCardHandsNet != null)
            {
                allActionCardHandsNet.OnListChanged += HandleAllActionCardHandsChanged;
            }
            
            PhaseChanged += HandleTradePhaseChanged;
            TurnChanged += HandleTradeTurnChanged;
            EconomyChanged += HandleTradeEconomyChanged;
            PaymentsChanged += HandleTradePaymentsChanged;
            CardResolutionChanged += HandleTradeCardResolutionChanged;
            GameOverChanged += HandleTradeGameOverChanged;
            ParticipantsChanged += HandleTradeParticipantsChanged;
            tradeCallbacksRegistered = true;
            
            if (IsServer && _actionCardService != null && _actionCardService.IsInitialized)
            {
                SyncAllActionCardHandsToNet();
            }
        }

        private void CleanupTradeCallbacks()
        {
            if (!tradeCallbacksRegistered)
            {
                return;
            }

            activeTradeOfferNet.OnValueChanged -= HandleActiveTradeOfferChanged;
            
            if (allActionCardHandsNet != null)
            {
                allActionCardHandsNet.OnListChanged -= HandleAllActionCardHandsChanged;
            }
            
            PhaseChanged -= HandleTradePhaseChanged;
            TurnChanged -= HandleTradeTurnChanged;
            EconomyChanged -= HandleTradeEconomyChanged;
            PaymentsChanged -= HandleTradePaymentsChanged;
            CardResolutionChanged -= HandleTradeCardResolutionChanged;
            GameOverChanged -= HandleTradeGameOverChanged;
            ParticipantsChanged -= HandleTradeParticipantsChanged;
            tradeCallbacksRegistered = false;
        }
        
        private void SyncAllActionCardHandsToNet()
        {
            if (!IsServer || _actionCardService == null || !_actionCardService.IsInitialized || allActionCardHandsNet == null)
            {
                return;
            }

            isSyncingActionCardHandsNet = true;
            try
            {
                allActionCardHandsNet.Clear();
                for (int slot = 0; slot < ActionCardSessionService.MaxPlayers; slot++)
                {
                    IReadOnlyList<ActionCardHandEntry> entries = _actionCardService.GetHandEntries(slot);
                    for (int i = 0; i < entries.Count; i++)
                    {
                        allActionCardHandsNet.Add(entries[i]);
                    }
                }
            }
            finally
            {
                isSyncingActionCardHandsNet = false;
            }

            HandleActionCardHandsUpdated();
        }

        private void SyncPlayerActionCardHandToNet(int pawnSlot, IReadOnlyList<ActionCardHandEntry> entries)
        {
            if (!IsServer || allActionCardHandsNet == null || !IsSpawned)
            {
                return;
            }

            isSyncingActionCardHandsNet = true;
            try
            {
                for (int i = allActionCardHandsNet.Count - 1; i >= 0; i--)
                {
                    if (allActionCardHandsNet[i].PawnSlot == pawnSlot)
                    {
                        allActionCardHandsNet.RemoveAt(i);
                    }
                }

                if (entries != null)
                {
                    for (int i = 0; i < entries.Count; i++)
                    {
                        allActionCardHandsNet.Add(entries[i]);
                    }
                }
            }
            finally
            {
                isSyncingActionCardHandsNet = false;
            }

            HandleActionCardHandsUpdated();
        }

        private void HandleAllActionCardHandsChanged(NetworkListEvent<ActionCardHandEntry> _)
        {
            if (isSyncingActionCardHandsNet)
            {
                return;
            }

            HandleActionCardHandsUpdated();
        }

        private void HandleActionCardHandsUpdated()
        {
            if (IsServer && HasActiveTradeOffer && !isExecutingTradeTransfer)
            {
                TradeValidationResult check = ValidateExistingOfferOnServer(activeTradeOfferNet.Value);
                if (!check.Allowed)
                {
                    CancelActiveTradeOnServer($"Trade cancelled: {check.Reason}");
                }
            }

            ActionCardsChanged?.Invoke();
        }

        private void HandleActiveTradeOfferChanged(TradeOfferState previousValue, TradeOfferState newValue)
        {
            TradeChanged?.Invoke();
        }

        private void HandleTradePhaseChanged(TurnPhase newPhase)
        {
            if (!IsServer || !HasActiveTradeOffer || isExecutingTradeTransfer)
            {
                return;
            }

            if (newPhase != TurnPhase.AwaitingRoll && newPhase != TurnPhase.WaitingForEndTurn)
            {
                CancelActiveTradeOnServer("Trade offer cancelled because the turn phase changed.");
            }
        }

        private void HandleTradeTurnChanged(int newTurnIndex, string _)
        {
            if (!IsServer || !HasActiveTradeOffer || isExecutingTradeTransfer)
            {
                return;
            }

            if (newTurnIndex != activeTradeOfferNet.Value.InitiatorPawnSlot)
            {
                CancelActiveTradeOnServer("Trade offer cancelled because the turn ended.");
            }
        }

        private void HandleTradeCardResolutionChanged()
        {
            if (!IsServer || !HasActiveTradeOffer || isExecutingTradeTransfer)
            {
                return;
            }

            if (IsResolvingCardAction)
            {
                CancelActiveTradeOnServer("Trade offer cancelled while resolving a card.");
            }
        }

        private void HandleTradePaymentsChanged()
        {
            if (!IsServer || !HasActiveTradeOffer || isExecutingTradeTransfer)
            {
                return;
            }

            if (HasPendingPayment)
            {
                CancelActiveTradeOnServer("Trade offer cancelled because a payment is due.");
            }
        }

        private void HandleTradeGameOverChanged()
        {
            if (!IsServer || !HasActiveTradeOffer || isExecutingTradeTransfer)
            {
                return;
            }

            if (IsGameOver)
            {
                ClearActiveTradeServer();
            }
        }

        private void HandleTradeParticipantsChanged()
        {
            if (!IsServer || !HasActiveTradeOffer || isExecutingTradeTransfer)
            {
                return;
            }

            TradeOfferState offer = activeTradeOfferNet.Value;
            ParticipantSessionStatus initiatorStatus = GetParticipantStatus(offer.InitiatorPawnSlot);
            if (initiatorStatus != ParticipantSessionStatus.Connected)
            {
                CancelActiveTradeOnServer($"Trade cancelled: {GetPlayerDisplayName(offer.InitiatorPawnSlot)} is no longer available.");
                return;
            }

            ParticipantSessionStatus recipientStatus = GetParticipantStatus(offer.RecipientPawnSlot);
            if (recipientStatus != ParticipantSessionStatus.Connected)
            {
                CancelActiveTradeOnServer($"Trade cancelled: {GetPlayerDisplayName(offer.RecipientPawnSlot)} is no longer available.");
            }
        }

        private void HandleTradeEconomyChanged()
        {
            if (!IsServer || !HasActiveTradeOffer || isExecutingTradeTransfer)
            {
                return;
            }

            TradeValidationResult check = ValidateExistingOfferOnServer(activeTradeOfferNet.Value);
            if (!check.Allowed)
            {
                CancelActiveTradeOnServer($"Trade cancelled: {check.Reason}");
            }
        }

        private void CancelActiveTradeOnServer(string economyMessage)
        {
            if (!IsServer || !HasActiveTradeOffer)
            {
                return;
            }

            ClearActiveTradeServer();

            if (!string.IsNullOrWhiteSpace(economyMessage))
            {
                SetTradeEconomyMessage(economyMessage);
            }
        }

        private void ClearActiveTradeServer()
        {
            if (!IsServer)
            {
                return;
            }

            if (activeTradeOfferNet.Value.IsActive || activeTradeOfferNet.Value.OfferId != 0)
            {
                activeTradeOfferNet.Value = default;
                TradeChanged?.Invoke();
            }
        }

        private void ExecuteTradeTransferServer(TradeOfferState offer)
        {
            if (!IsServer || _economyService == null)
            {
                return;
            }

            int spaceCount = boardManager != null ? boardManager.SpaceCount : 0;
            var initiatorSpaces = new List<int>();
            var recipientSpaces = new List<int>();
            offer.GetInitiatorSpaceIndices(spaceCount, initiatorSpaces);
            offer.GetRecipientSpaceIndices(spaceCount, recipientSpaces);
            
            var initiatorCards = new List<int>();
            var recipientCards = new List<int>();
            if (!TradeOfferState.TryDecodeCardIds(offer.InitiatorCardIds, initiatorCards) ||
                !TradeOfferState.TryDecodeCardIds(offer.RecipientCardIds, recipientCards))
            {
                ClearActiveTradeServer();
                SetTradeEconomyMessage("Trade cancelled: invalid action cards in offer.");
                return;
            }

            PlayerEconomyState initiatorEconomy = _economyService.GetPlayerState(offer.InitiatorPawnSlot);
            PlayerEconomyState recipientEconomy = _economyService.GetPlayerState(offer.RecipientPawnSlot);

            string initiatorName = GetPlayerDisplayName(offer.InitiatorPawnSlot);
            string recipientName = GetPlayerDisplayName(offer.RecipientPawnSlot);
            string initiatorId = ResolveOwnerPlayerId(offer.InitiatorPawnSlot, initiatorEconomy);
            string recipientId = ResolveOwnerPlayerId(offer.RecipientPawnSlot, recipientEconomy);

            isExecutingTradeTransfer = true;
            try
            {
                ClearActiveTradeServer();
                
                if ((initiatorCards.Count > 0 || recipientCards.Count > 0) &&
                    (_actionCardService == null || !_actionCardService.TryTransferCards(
                        offer.InitiatorPawnSlot,
                        offer.RecipientPawnSlot,
                        initiatorCards,
                        recipientCards)))
                {
                    SetTradeEconomyMessage("Trade cancelled: selected action cards could not be transferred.");
                    return;
                }

                long initiatorNext = (long)initiatorEconomy.Balance - offer.InitiatorCash + offer.RecipientCash;
                long recipientNext = (long)recipientEconomy.Balance - offer.RecipientCash + offer.InitiatorCash;
                _economyService.SetBalance(offer.InitiatorPawnSlot, (int)initiatorNext);
                _economyService.SetBalance(offer.RecipientPawnSlot, (int)recipientNext);

                for (int i = 0; i < initiatorSpaces.Count; i++)
                {
                    _economyService.SetPropertyOwner(initiatorSpaces[i], offer.RecipientPawnSlot, recipientId, recipientName);
                }

                for (int i = 0; i < recipientSpaces.Count; i++)
                {
                    _economyService.SetPropertyOwner(recipientSpaces[i], offer.InitiatorPawnSlot, initiatorId, initiatorName);
                }

                ApplyPropertyOwnersToBoard();
                SetTradeEconomyMessage(BuildCompletedTradeMessage(
                    initiatorName,
                    recipientName,
                    offer.InitiatorCash,
                    offer.RecipientCash,
                    initiatorSpaces.Count,
                    recipientSpaces.Count,
                    initiatorCards.Count,
                    recipientCards.Count));
            }
            finally
            {
                isExecutingTradeTransfer = false;
            }

            EconomyChanged?.Invoke();
            TradeChanged?.Invoke();
        }

        private string ResolveOwnerPlayerId(int pawnSlot, PlayerEconomyState economyState)
        {
            string id = economyState.PlayerId.ToString();
            if (!string.IsNullOrWhiteSpace(id))
            {
                return id;
            }

            PlayerPawnNetworkSync pawn = Registry.FindBySlot(pawnSlot);
            if (pawn != null && !string.IsNullOrWhiteSpace(pawn.PlayerId))
            {
                return pawn.PlayerId;
            }

            return $"player-{pawnSlot + 1}";
        }

        private TradeValidationResult ValidateExistingOfferOnServer(TradeOfferState offer)
        {
            int spaceCount = boardManager != null ? boardManager.SpaceCount : 0;
            var initiatorSpaces = new List<int>();
            var recipientSpaces = new List<int>();
            offer.GetInitiatorSpaceIndices(spaceCount, initiatorSpaces);
            offer.GetRecipientSpaceIndices(spaceCount, recipientSpaces);
            
            var initiatorCards = new List<int>();
            var recipientCards = new List<int>();
            if (!TradeOfferState.TryDecodeCardIds(offer.InitiatorCardIds, initiatorCards) ||
                !TradeOfferState.TryDecodeCardIds(offer.RecipientCardIds, recipientCards))
            {
                return TradeValidationResult.Denied("Invalid action card in trade offer.");
            }

            return ValidateTradeProposalData(
                offer.InitiatorPawnSlot,
                offer.RecipientPawnSlot,
                offer.InitiatorCash,
                offer.RecipientCash,
                initiatorSpaces,
                recipientSpaces,
                initiatorCards,
                recipientCards,
                validateInitiationWindow: false);
        }

        private TradeValidationResult ValidateTradeProposalData(
            int initiatorSlot,
            int recipientSlot,
            int initiatorCash,
            int recipientCash,
            IReadOnlyList<int> initiatorSpaces,
            IReadOnlyList<int> recipientSpaces,
            IReadOnlyList<int> initiatorCardIds,
            IReadOnlyList<int> recipientCardIds,
            bool validateInitiationWindow)
        {
            var draft = new TradeOfferDraft(
                initiatorSlot,
                recipientSlot,
                initiatorCash,
                recipientCash,
                initiatorSpaces,
                recipientSpaces,
                initiatorCardIds,
                recipientCardIds);

            return TradeRules.ValidateOffer(
                draft,
                BuildTradeParticipantSnapshots(),
                BuildTradePropertySnapshots(),
                IsInitialized,
                IsGameOver,
                IsResolvingCardAction,
                HasPendingPayment,
                HasActiveTradeOffer,
                CurrentPhase,
                CurrentTurnIndex,
                validateInitiationWindow,
                BuildTradeCardSnapshots());
        }

        private List<TradeParticipantSnapshot> BuildTradeParticipantSnapshots()
        {
            var snapshots = new List<TradeParticipantSnapshot>();
            if (_economyService == null)
            {
                return snapshots;
            }

            IReadOnlyList<PlayerEconomyState> states = _economyService.GetAllEconomyStates();
            for (int i = 0; i < states.Count; i++)
            {
                PlayerEconomyState state = states[i];
                ParticipantSessionStatus status = GetParticipantStatus(state.PawnSlot);
                bool isConnected = status == ParticipantSessionStatus.Connected;
                bool isEliminated = status == ParticipantSessionStatus.Eliminated ||
                                    status == ParticipantSessionStatus.Bankrupt;

                snapshots.Add(new TradeParticipantSnapshot(
                    state.PawnSlot,
                    state.Balance,
                    isConnected,
                    isEliminated,
                    GetPlayerActionCards(state.PawnSlot).Count,
                    ActionCardHandCapacity));
            }

            return snapshots;
        }

        private List<TradePropertySnapshot> BuildTradePropertySnapshots()
        {
            var snapshots = new List<TradePropertySnapshot>();
            if (boardManager == null || _economyService == null)
            {
                return snapshots;
            }

            int count = boardManager.SpaceCount;
            for (int i = 0; i < count; i++)
            {
                BoardSpaceView space = boardManager.GetSpace(i);
                if (space == null)
                {
                    continue;
                }

                snapshots.Add(new TradePropertySnapshot(
                    space.index,
                    _economyService.GetPropertyOwnerPawnSlot(space.index),
                    space.colorGroup,
                    _economyService.GetPropertyHouses(space.index),
                    space.type == BoardSpaceType.Property));
            }

            return snapshots;
        }
        
        private List<TradeCardSnapshot> BuildTradeCardSnapshots()
        {
            var snapshots = new List<TradeCardSnapshot>();
            if (_economyService == null)
            {
                return snapshots;
            }

            IReadOnlyList<PlayerEconomyState> states = _economyService.GetAllEconomyStates();
            for (int i = 0; i < states.Count; i++)
            {
                int pawnSlot = states[i].PawnSlot;
                IReadOnlyList<ActionCardHandEntry> handEntries = GetPlayerActionCards(pawnSlot);
                for (int j = 0; j < handEntries.Count; j++)
                {
                    snapshots.Add(new TradeCardSnapshot(handEntries[j].InstanceId, pawnSlot));
                }
            }

            return snapshots;
        }

        private static string BuildCompletedTradeMessage(
            string initiatorName,
            string recipientName,
            int initiatorCash,
            int recipientCash,
            int initiatorPropertyCount,
            int recipientPropertyCount,
            int initiatorCardCount,
            int recipientCardCount)
        {
            string left = FormatCompletedSide(initiatorPropertyCount, initiatorCardCount, initiatorCash);
            string right = FormatCompletedSide(recipientPropertyCount, recipientCardCount, recipientCash);
            return $"{initiatorName} & {recipientName} traded ({left} <-> {right}).";
        }
        
        private static string FormatCompletedSide(int propertyCount, int cardCount, int cash)
        {
            var parts = new List<string>(3);
            if (propertyCount > 0)
            {
                parts.Add(propertyCount == 1 ? "1 prop" : $"{propertyCount} props");
            }

            if (cardCount > 0)
            {
                parts.Add(cardCount == 1 ? "1 card" : $"{cardCount} cards");
            }

            if (cash > 0)
            {
                parts.Add($"${cash}");
            }

            return parts.Count > 0 ? string.Join(", ", parts) : "nothing";
        }

        private void SetTradeEconomyMessage(string message)
        {
            if (_turnResolution == null)
            {
                return;
            }

            _turnResolution.SetEconomyMessage(TruncateForFixedString128(message));
        }

        private static string TruncateForFixedString128(string message, int maxBytes = 120)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return string.Empty;
            }

            if (System.Text.Encoding.UTF8.GetByteCount(message) <= maxBytes)
            {
                return message;
            }

            int length = message.Length;
            while (length > 0 && System.Text.Encoding.UTF8.GetByteCount(message.Substring(0, length)) + 3 > maxBytes)
            {
                length--;
            }

            return length > 0 ? message.Substring(0, length) + "..." : string.Empty;
        }
    }
}