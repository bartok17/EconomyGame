using System;
using System.Collections;
using System.Collections.Generic;
using MonopolyGame.Board;
using Unity.Netcode;
using UnityEngine;

namespace MonopolyGame.Multiplayer.Gameplay
{
    public sealed partial class MultiplayerGameSessionController
    {
        private readonly NetworkVariable<AuctionState> activeAuctionNet = new NetworkVariable<AuctionState>(
            default,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private int nextAuctionId = 1;
        private bool auctionCallbacksRegistered;
        private bool isCompletingAuction;
        private Coroutine auctionTimerCoroutine;
        private float serverAuctionRemainingSeconds;

        public event Action AuctionChanged;
        public event Action<string> AuctionRejected;

        public AuctionState ActiveAuction => activeAuctionNet.Value;
        public bool HasActiveAuction => activeAuctionNet.Value.HasActiveAuction;

        public bool CanAuctionCurrentProperty
        {
            get
            {
                int spaceIndex = pendingPurchaseSpaceIndexNet.Value;
                if (spaceIndex < 0 || boardManager == null || _economyService == null)
                {
                    return false;
                }

                BoardSpaceView space = boardManager.GetSpace(spaceIndex);
                int price = space != null && space.type == BoardSpaceType.Property ? space.price : 0;
                bool isOwned = _economyService.IsPropertyOwned(spaceIndex);

                AuctionValidationResult check = AuctionRules.CanStartAuction(
                    IsInitialized,
                    IsGameOver,
                    IsResolvingCardAction,
                    HasPendingPayment,
                    HasActiveTradeOffer,
                    HasActiveAuction,
                    CurrentPhase,
                    IsLocalPlayersTurn,
                    spaceIndex,
                    price,
                    isOwned);

                return check.Allowed;
            }
        }

        public void RequestStartPropertyAuction()
        {
            if (IsServer)
            {
                int localSlot = GetLocalPawnSlot();
                if (!TryStartAuctionOnServer(localSlot, out string error) && !string.IsNullOrEmpty(error))
                {
                    AuctionRejected?.Invoke(error);
                }

                return;
            }

            RequestStartPropertyAuctionServerRpc();
        }

        public void RequestPlaceAuctionBid(int amount)
        {
            if (IsServer)
            {
                int localSlot = GetLocalPawnSlot();
                if (!TryPlaceBidOnServer(localSlot, amount, out string error) && !string.IsNullOrEmpty(error))
                {
                    AuctionRejected?.Invoke(error);
                }

                return;
            }

            PlaceAuctionBidServerRpc(amount);
        }

        public void RequestPassAuction()
        {
            if (IsServer)
            {
                int localSlot = GetLocalPawnSlot();
                if (!TryPassAuctionOnServer(localSlot, out string error) && !string.IsNullOrEmpty(error))
                {
                    AuctionRejected?.Invoke(error);
                }

                return;
            }

            PassAuctionServerRpc();
        }

        public bool TryStartAuctionOnServer(int initiatorSlot, out string error)
        {
            if (!IsServer)
            {
                error = "Only the server can start property auctions.";
                return false;
            }

            int spaceIndex = pendingPurchaseSpaceIndexNet.Value;
            BoardSpaceView space = boardManager != null && spaceIndex >= 0
                ? boardManager.GetSpace(spaceIndex)
                : null;
            int price = space != null && space.type == BoardSpaceType.Property ? space.price : 0;
            bool isOwned = _economyService != null && spaceIndex >= 0 && _economyService.IsPropertyOwned(spaceIndex);

            AuctionValidationResult check = AuctionRules.CanStartAuction(
                IsInitialized,
                IsGameOver,
                IsResolvingCardAction,
                HasPendingPayment,
                HasActiveTradeOffer,
                HasActiveAuction,
                CurrentPhase,
                initiatorSlot >= 0 && initiatorSlot == CurrentTurnIndex,
                spaceIndex,
                price,
                isOwned);

            if (!check.Allowed)
            {
                error = check.Reason;
                return false;
            }

            ClearActiveTradeServer();

            int startingBid = AuctionRules.CalculateStartingBid(price);
            List<AuctionParticipantSnapshot> participants = BuildAuctionParticipantSnapshots();
            string spaceName = string.IsNullOrWhiteSpace(space.displayName) ? $"Space {spaceIndex}" : space.displayName;

            if (!AuctionRules.HasAnyAffordableBidder(startingBid, participants))
            {
                pendingPurchaseSpaceIndexNet.Value = -1;
                SetAuctionEconomyMessage($"No player can afford the {startingBid} opening bid for {spaceName}. It stays with the bank.");
                EconomyChanged?.Invoke();
                error = string.Empty;
                return true;
            }

            int auctionId = nextAuctionId++;
            int disconnectedSlot = FindFirstDisconnectedActiveBidder(passedMask: 0UL);
            bool paused = disconnectedSlot >= 0;
            serverAuctionRemainingSeconds = AuctionRules.DefaultInitialDurationSeconds;

            activeAuctionNet.Value = new AuctionState(
                isActive: true,
                auctionId: auctionId,
                initiatorPawnSlot: initiatorSlot,
                spaceIndex: spaceIndex,
                nominalPrice: price,
                startingBid: startingBid,
                currentHighestBid: 0,
                highestBidderPawnSlot: -1,
                passedMask: 0UL,
                remainingSeconds: serverAuctionRemainingSeconds,
                isPaused: paused,
                pausedForPawnSlot: disconnectedSlot);

            if (auctionTimerCoroutine != null)
            {
                StopCoroutine(auctionTimerCoroutine);
            }

            auctionTimerCoroutine = StartCoroutine(AuctionTimerRoutine(auctionId));
            SetAuctionEconomyMessage($"Auction started for {spaceName} (starting bid: {startingBid}).");
            AuctionChanged?.Invoke();

            error = string.Empty;
            return true;
        }

        public bool TryPlaceBidOnServer(int bidderSlot, int amount, out string error)
        {
            if (!IsServer)
            {
                error = "Only the server can resolve auction bids.";
                return false;
            }

            AuctionState state = activeAuctionNet.Value;
            if (!state.HasActiveAuction)
            {
                error = "There is no active auction.";
                return false;
            }

            List<AuctionParticipantSnapshot> participants = BuildAuctionParticipantSnapshots();
            AuctionValidationResult check = AuctionRules.ValidateBid(
                bidderSlot,
                amount,
                state.StartingBid,
                state.CurrentHighestBid,
                state.HighestBidderPawnSlot,
                state.PassedMask,
                participants,
                state.IsPaused);

            if (!check.Allowed)
            {
                error = check.Reason;
                return false;
            }

            serverAuctionRemainingSeconds = Mathf.Max(serverAuctionRemainingSeconds, AuctionRules.DefaultBidResetSeconds);
            state.CurrentHighestBid = amount;
            state.HighestBidderPawnSlot = bidderSlot;
            state.RemainingSeconds = serverAuctionRemainingSeconds;
            activeAuctionNet.Value = state;

            AuctionChanged?.Invoke();
            EvaluateAndCompleteAuctionIfReadyServer();

            error = string.Empty;
            return true;
        }

        public bool TryPassAuctionOnServer(int pawnSlot, out string error)
        {
            if (!IsServer)
            {
                error = "Only the server can resolve auction actions.";
                return false;
            }

            AuctionState state = activeAuctionNet.Value;
            if (!state.HasActiveAuction)
            {
                error = "There is no active auction.";
                return false;
            }

            List<AuctionParticipantSnapshot> participants = BuildAuctionParticipantSnapshots();
            AuctionValidationResult check = AuctionRules.ValidatePass(
                pawnSlot,
                state.HighestBidderPawnSlot,
                state.CurrentHighestBid,
                state.PassedMask,
                participants,
                state.IsPaused);

            if (!check.Allowed)
            {
                error = check.Reason;
                return false;
            }

            state.PassedMask |= 1UL << pawnSlot;
            activeAuctionNet.Value = state;

            AuctionChanged?.Invoke();
            EvaluateAndCompleteAuctionIfReadyServer();

            error = string.Empty;
            return true;
        }

        [ServerRpc(RequireOwnership = false)]
        private void RequestStartPropertyAuctionServerRpc(ServerRpcParams serverRpcParams = default)
        {
            if (!IsServer)
            {
                return;
            }

            ulong senderClientId = serverRpcParams.Receive.SenderClientId;
            TurnParticipant sender = turnStateMachine.FindConnectedParticipantByClientId(senderClientId);
            if (sender == null || !turnStateMachine.IsAuthorizedTurnRequest(senderClientId))
            {
                SendAuctionRejectedToClient(senderClientId, "Only the active connected player can start an auction.");
                return;
            }

            if (!TryStartAuctionOnServer(sender.TurnIndex, out string error) && !string.IsNullOrEmpty(error))
            {
                SendAuctionRejectedToClient(senderClientId, error);
            }
        }

        [ServerRpc(RequireOwnership = false)]
        private void PlaceAuctionBidServerRpc(int amount, ServerRpcParams serverRpcParams = default)
        {
            if (!IsServer)
            {
                return;
            }

            ulong senderClientId = serverRpcParams.Receive.SenderClientId;
            TurnParticipant sender = turnStateMachine.FindConnectedParticipantByClientId(senderClientId);
            if (sender == null)
            {
                SendAuctionRejectedToClient(senderClientId, "Only active connected players can bid.");
                return;
            }

            if (!TryPlaceBidOnServer(sender.TurnIndex, amount, out string error) && !string.IsNullOrEmpty(error))
            {
                SendAuctionRejectedToClient(senderClientId, error);
            }
        }

        [ServerRpc(RequireOwnership = false)]
        private void PassAuctionServerRpc(ServerRpcParams serverRpcParams = default)
        {
            if (!IsServer)
            {
                return;
            }

            ulong senderClientId = serverRpcParams.Receive.SenderClientId;
            TurnParticipant sender = turnStateMachine.FindConnectedParticipantByClientId(senderClientId);
            if (sender == null)
            {
                SendAuctionRejectedToClient(senderClientId, "Only active connected players can pass.");
                return;
            }

            if (!TryPassAuctionOnServer(sender.TurnIndex, out string error) && !string.IsNullOrEmpty(error))
            {
                SendAuctionRejectedToClient(senderClientId, error);
            }
        }

        [ClientRpc]
        private void NotifyAuctionRejectedClientRpc(string reason, ClientRpcParams clientRpcParams = default)
        {
            AuctionRejected?.Invoke(reason ?? string.Empty);
        }

        private void SendAuctionRejectedToClient(ulong targetClientId, string reason)
        {
            if (string.IsNullOrEmpty(reason))
            {
                return;
            }

            if (NetworkManager.Singleton != null && targetClientId == NetworkManager.Singleton.LocalClientId)
            {
                AuctionRejected?.Invoke(reason);
                return;
            }

            NotifyAuctionRejectedClientRpc(reason, BuildSingleClientParams(targetClientId));
        }

        private void InitializeAuctionCallbacks()
        {
            CleanupAuctionCallbacks();

            activeAuctionNet.OnValueChanged += HandleActiveAuctionChanged;
            ParticipantsChanged += HandleAuctionParticipantsChanged;
            GameOverChanged += HandleAuctionGameOverChanged;
            auctionCallbacksRegistered = true;
        }

        private void CleanupAuctionCallbacks()
        {
            if (!auctionCallbacksRegistered)
            {
                return;
            }

            activeAuctionNet.OnValueChanged -= HandleActiveAuctionChanged;
            ParticipantsChanged -= HandleAuctionParticipantsChanged;
            GameOverChanged -= HandleAuctionGameOverChanged;
            auctionCallbacksRegistered = false;

            if (auctionTimerCoroutine != null)
            {
                StopCoroutine(auctionTimerCoroutine);
                auctionTimerCoroutine = null;
            }
        }

        private void HandleActiveAuctionChanged(AuctionState previousValue, AuctionState newValue)
        {
            AuctionChanged?.Invoke();
        }

        private void HandleAuctionGameOverChanged()
        {
            if (IsServer && HasActiveAuction && IsGameOver && !isCompletingAuction)
            {
                ClearActiveAuctionServer();
            }
        }

        private void HandleAuctionParticipantsChanged()
        {
            if (!IsServer || !HasActiveAuction || isCompletingAuction)
            {
                return;
            }

            AuctionState state = activeAuctionNet.Value;
            ParticipantSessionStatus turnOwnerStatus = GetParticipantStatus(state.InitiatorPawnSlot);
            if (turnOwnerStatus == ParticipantSessionStatus.Eliminated ||
                turnOwnerStatus == ParticipantSessionStatus.Bankrupt)
            {
                CancelActiveAuctionServer($"Auction cancelled: {GetPlayerDisplayName(state.InitiatorPawnSlot)} left the match.");
                return;
            }

            if (state.HasHighestBid)
            {
                ParticipantSessionStatus leaderStatus = GetParticipantStatus(state.HighestBidderPawnSlot);
                if (leaderStatus == ParticipantSessionStatus.Eliminated ||
                    leaderStatus == ParticipantSessionStatus.Bankrupt)
                {
                    state.CurrentHighestBid = 0;
                    state.HighestBidderPawnSlot = -1;
                    serverAuctionRemainingSeconds = AuctionRules.DefaultInitialDurationSeconds;
                    state.RemainingSeconds = serverAuctionRemainingSeconds;
                }
            }

            int disconnectedSlot = FindFirstDisconnectedActiveBidder(state.PassedMask);
            bool shouldPause = disconnectedSlot >= 0;

            if (state.IsPaused != shouldPause || state.PausedForPawnSlot != disconnectedSlot || !state.HasHighestBid)
            {
                state.IsPaused = shouldPause;
                state.PausedForPawnSlot = disconnectedSlot;
                activeAuctionNet.Value = state;
                AuctionChanged?.Invoke();
            }

            EvaluateAndCompleteAuctionIfReadyServer();
        }

        private IEnumerator AuctionTimerRoutine(int auctionId)
        {
            while (IsServer && HasActiveAuction && activeAuctionNet.Value.AuctionId == auctionId && !IsGameOver)
            {
                yield return null;

                if (!IsServer || !HasActiveAuction || activeAuctionNet.Value.AuctionId != auctionId || isCompletingAuction)
                {
                    break;
                }

                AuctionState state = activeAuctionNet.Value;
                int disconnectedSlot = FindFirstDisconnectedActiveBidder(state.PassedMask);
                bool shouldPause = disconnectedSlot >= 0;

                if (shouldPause)
                {
                    if (!state.IsPaused || state.PausedForPawnSlot != disconnectedSlot)
                    {
                        state.IsPaused = true;
                        state.PausedForPawnSlot = disconnectedSlot;
                        activeAuctionNet.Value = state;
                        AuctionChanged?.Invoke();
                    }

                    continue;
                }

                int previousWholeSecond = Mathf.CeilToInt(serverAuctionRemainingSeconds);
                serverAuctionRemainingSeconds = Mathf.Max(0f, serverAuctionRemainingSeconds - Time.unscaledDeltaTime);
                int currentWholeSecond = Mathf.CeilToInt(serverAuctionRemainingSeconds);

                if (state.IsPaused || currentWholeSecond != previousWholeSecond || serverAuctionRemainingSeconds <= 0f)
                {
                    state.IsPaused = false;
                    state.PausedForPawnSlot = -1;
                    state.RemainingSeconds = serverAuctionRemainingSeconds;
                    activeAuctionNet.Value = state;
                }

                if (serverAuctionRemainingSeconds <= 0f)
                {
                    EvaluateAndCompleteAuctionIfReadyServer();
                    break;
                }
            }

            auctionTimerCoroutine = null;
        }

        private void EvaluateAndCompleteAuctionIfReadyServer()
        {
            if (!IsServer || !HasActiveAuction || isCompletingAuction)
            {
                return;
            }

            AuctionState state = activeAuctionNet.Value;
            List<AuctionParticipantSnapshot> participants = BuildAuctionParticipantSnapshots();
            AuctionResolution resolution = AuctionRules.EvaluateResolution(
                state.CurrentHighestBid,
                state.HighestBidderPawnSlot,
                state.PassedMask,
                participants,
                serverAuctionRemainingSeconds);

            if (!resolution.ShouldFinish)
            {
                return;
            }

            CompleteAuctionServer(state, resolution);
        }

        private void CompleteAuctionServer(AuctionState state, AuctionResolution resolution)
        {
            if (!IsServer || _economyService == null)
            {
                return;
            }

            isCompletingAuction = true;
            try
            {
                ClearActiveAuctionServer();
                pendingPurchaseSpaceIndexNet.Value = -1;

                string spaceName = GetBoardSpaceName(state.SpaceIndex);
                if (string.IsNullOrWhiteSpace(spaceName))
                {
                    spaceName = $"Space {state.SpaceIndex}";
                }

                if (resolution.Outcome == AuctionOutcomeKind.Sold)
                {
                    PlayerEconomyState winnerEconomy = _economyService.GetPlayerState(resolution.WinnerPawnSlot);
                    string winnerName = GetPlayerDisplayName(resolution.WinnerPawnSlot);
                    string winnerId = ResolveOwnerPlayerId(resolution.WinnerPawnSlot, winnerEconomy);

                    if (!_economyService.IsPropertyOwned(state.SpaceIndex) && winnerEconomy.Balance >= resolution.WinningBid)
                    {
                        _economyService.SetBalance(resolution.WinnerPawnSlot, winnerEconomy.Balance - resolution.WinningBid);
                        _economyService.SetPropertyOwner(state.SpaceIndex, resolution.WinnerPawnSlot, winnerId, winnerName);
                        ApplyPropertyOwnersToBoard();
                        SetAuctionEconomyMessage($"{winnerName} won {spaceName} at auction for {resolution.WinningBid}.");
                    }
                    else
                    {
                        SetAuctionEconomyMessage($"Auction for {spaceName} could not be completed.");
                    }
                }
                else
                {
                    SetAuctionEconomyMessage($"Auction for {spaceName} ended with no bids.");
                }
            }
            finally
            {
                isCompletingAuction = false;
            }

            EconomyChanged?.Invoke();
            AuctionChanged?.Invoke();
        }

        private void CancelActiveAuctionServer(string economyMessage)
        {
            if (!IsServer || !HasActiveAuction)
            {
                return;
            }

            ClearActiveAuctionServer();

            if (!string.IsNullOrWhiteSpace(economyMessage))
            {
                SetAuctionEconomyMessage(economyMessage);
            }
        }

        private void ClearActiveAuctionServer()
        {
            if (!IsServer)
            {
                return;
            }

            if (auctionTimerCoroutine != null)
            {
                StopCoroutine(auctionTimerCoroutine);
                auctionTimerCoroutine = null;
            }

            serverAuctionRemainingSeconds = 0f;

            if (activeAuctionNet.Value.IsActive || activeAuctionNet.Value.AuctionId != 0)
            {
                activeAuctionNet.Value = default;
                AuctionChanged?.Invoke();
            }
        }

        private int FindFirstDisconnectedActiveBidder(ulong passedMask)
        {
            if (_economyService == null)
            {
                return -1;
            }

            IReadOnlyList<PlayerEconomyState> states = _economyService.GetAllEconomyStates();
            for (int i = 0; i < states.Count; i++)
            {
                int slot = states[i].PawnSlot;
                if (slot < 0 || slot >= 64 || (passedMask & (1UL << slot)) != 0UL)
                {
                    continue;
                }

                if (GetParticipantStatus(slot) == ParticipantSessionStatus.Disconnected)
                {
                    return slot;
                }
            }

            return -1;
        }

        private List<AuctionParticipantSnapshot> BuildAuctionParticipantSnapshots()
        {
            var snapshots = new List<AuctionParticipantSnapshot>();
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

                snapshots.Add(new AuctionParticipantSnapshot(
                    state.PawnSlot,
                    state.Balance,
                    isConnected,
                    isEliminated));
            }

            return snapshots;
        }

        private void SetAuctionEconomyMessage(string message)
        {
            if (_turnResolution == null)
            {
                return;
            }

            _turnResolution.SetEconomyMessage(TruncateForFixedString128(message));
        }
    }
}