using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace EconomyGame.Multiplayer.Gameplay
{
    public enum ParticipantSessionStatus : byte
    {
        Connected = 0,
        Disconnected = 1,
        Eliminated = 2,
        Bankrupt = 3
    }

    public struct ParticipantNetState : INetworkSerializable, IEquatable<ParticipantNetState>
    {
        public int PawnSlot;
        public ulong ClientId;
        public byte Status;
        public int JailTurnsRemaining;
        public int SkipTurnsRemaining;

        public ParticipantNetState(
            int pawnSlot,
            ulong clientId,
            ParticipantSessionStatus status,
            int jailTurnsRemaining = 0,
            int skipTurnsRemaining = 0)
        {
            PawnSlot = pawnSlot;
            ClientId = clientId;
            Status = (byte)status;
            JailTurnsRemaining = jailTurnsRemaining;
            SkipTurnsRemaining = skipTurnsRemaining;
        }

        public ParticipantSessionStatus SessionStatus => (ParticipantSessionStatus)Status;
        public bool IsInJail => JailTurnsRemaining > 0;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref PawnSlot);
            serializer.SerializeValue(ref ClientId);
            serializer.SerializeValue(ref Status);
            serializer.SerializeValue(ref JailTurnsRemaining);
            serializer.SerializeValue(ref SkipTurnsRemaining);
        }

        public bool Equals(ParticipantNetState other)
        {
            return PawnSlot == other.PawnSlot &&
                   ClientId == other.ClientId &&
                   Status == other.Status &&
                   JailTurnsRemaining == other.JailTurnsRemaining &&
                   SkipTurnsRemaining == other.SkipTurnsRemaining;
        }
    }

    public sealed partial class MultiplayerGameSessionController
    {
        [Header("Disconnect & Reconnect")]
        [SerializeField] private float disconnectTimeoutSeconds = 60f;

        private readonly Dictionary<int, Coroutine> disconnectCoroutines = new Dictionary<int, Coroutine>();
        private readonly HashSet<int> confirmedSeats = new HashSet<int>();
        private bool isEndingGame;
        private bool isReturningToMenu;
        private string localStatusOverrideMessage = string.Empty;

        public event Action ParticipantsChanged;

        // ── Lifecycle wiring ────────────────────────────────────────────────────────

        private void InitializeReconnectCallbacks()
        {
            isEndingGame = false;
            isReturningToMenu = false;
            localStatusOverrideMessage = string.Empty;
            confirmedSeats.Clear();

            if (participantStatesNet != null)
            {
                participantStatesNet.OnListChanged += HandleParticipantStatesChanged;
            }

            if (NetworkManager.Singleton != null)
            {
                NetworkManager.Singleton.OnClientDisconnectCallback += HandleClientDisconnected;
            }

            PlayerPawnNetworkSync.OwnershipChanged += HandlePawnOwnershipChanged;

            if (!IsServer)
            {
                StartCoroutine(ClientIdentityAnnouncementRoutine());
            }
        }

        private void CleanupReconnectCallbacks()
        {
            if (participantStatesNet != null)
            {
                participantStatesNet.OnListChanged -= HandleParticipantStatesChanged;
            }

            if (NetworkManager.Singleton != null)
            {
                NetworkManager.Singleton.OnClientDisconnectCallback -= HandleClientDisconnected;
            }

            PlayerPawnNetworkSync.OwnershipChanged -= HandlePawnOwnershipChanged;

            foreach (Coroutine routine in disconnectCoroutines.Values)
            {
                if (routine != null)
                {
                    StopCoroutine(routine);
                }
            }

            disconnectCoroutines.Clear();
        }

        // ── Public queries & leave API ──────────────────────────────────────────────

        public ParticipantSessionStatus GetParticipantStatus(int pawnSlot)
        {
            if (IsServer && turnStateMachine.ParticipantCount > 0)
            {
                TurnParticipant participant = turnStateMachine.GetParticipant(pawnSlot);
                if (participant != null)
                {
                    return ToSessionStatus(participant);
                }
            }

            if (participantStatesNet != null)
            {
                for (int i = 0; i < participantStatesNet.Count; i++)
                {
                    if (participantStatesNet[i].PawnSlot == pawnSlot)
                    {
                        return participantStatesNet[i].SessionStatus;
                    }
                }
            }

            return ParticipantSessionStatus.Connected;
        }

        public bool IsParticipantEliminated(int pawnSlot)
        {
            ParticipantSessionStatus status = GetParticipantStatus(pawnSlot);
            return status == ParticipantSessionStatus.Eliminated || status == ParticipantSessionStatus.Bankrupt;
        }
        
        public int GetParticipantJailTurnsRemaining(int pawnSlot)
        {
            if (IsServer && turnStateMachine.ParticipantCount > 0)
            {
                return turnStateMachine.GetJailTurnsRemaining(pawnSlot);
            }

            if (participantStatesNet != null)
            {
                for (int i = 0; i < participantStatesNet.Count; i++)
                {
                    if (participantStatesNet[i].PawnSlot == pawnSlot)
                    {
                        return participantStatesNet[i].JailTurnsRemaining;
                    }
                }
            }

            return 0;
        }

        public int GetParticipantSkipTurnsRemaining(int pawnSlot)
        {
            if (IsServer && turnStateMachine.ParticipantCount > 0)
            {
                return turnStateMachine.GetSkipTurnsRemaining(pawnSlot);
            }

            if (participantStatesNet != null)
            {
                for (int i = 0; i < participantStatesNet.Count; i++)
                {
                    if (participantStatesNet[i].PawnSlot == pawnSlot)
                    {
                        return participantStatesNet[i].SkipTurnsRemaining;
                    }
                }
            }

            return 0;
        }

        public string GetRoomCode()
        {
            MultiplayerFlowCoordinator activeCoordinator = coordinator != null ? coordinator : MultiplayerFlowCoordinator.Instance;

            if (activeCoordinator != null &&
                activeCoordinator.CurrentLobbySnapshot != null &&
                !string.IsNullOrWhiteSpace(activeCoordinator.CurrentLobbySnapshot.LobbyCode))
            {
                return activeCoordinator.CurrentLobbySnapshot.LobbyCode;
            }

            return activeCoordinator != null ? activeCoordinator.LastActiveLobbyCode : string.Empty;
        }

        public void RequestLeaveGame()
        {
            if (isReturningToMenu)
            {
                return;
            }

            if (IsServer)
            {
                isEndingGame = true;
                _turnResolution?.SetEconomyMessage("Host ended the match.");
                StartCoroutine(EndGameDelayedRoutine(1.5f, "None (Host left)"));
            }
            else
            {
                isReturningToMenu = true;
                StartCoroutine(ClientLeaveRoutine());
            }
        }

        // ── Synced participant states ───────────────────────────────────────────────

        private void InitializeParticipantStatesNet()
        {
            if (!IsServer || participantStatesNet == null)
            {
                return;
            }

            participantStatesNet.Clear();

            for (int i = 0; i < turnStateMachine.Participants.Count; i++)
            {
                TurnParticipant p = turnStateMachine.Participants[i];
                ParticipantSessionStatus status = ToSessionStatus(p);

                participantStatesNet.Add(new ParticipantNetState(p.TurnIndex, p.ClientId, status, p.JailTurnsRemaining, p.SkipTurnsRemaining));
            }
        }

        private static ParticipantSessionStatus ToSessionStatus(TurnParticipant participant)
        {
            if (participant.IsBankrupt) return ParticipantSessionStatus.Bankrupt;
            if (participant.IsEliminated) return ParticipantSessionStatus.Eliminated;
            return participant.IsConnected ? ParticipantSessionStatus.Connected : ParticipantSessionStatus.Disconnected;
        }

        private void SyncParticipantNetState(int slotIndex)
        {
            if (!IsServer || participantStatesNet == null)
            {
                return;
            }

            TurnParticipant p = turnStateMachine.GetParticipant(slotIndex);
            if (p == null)
            {
                return;
            }

            ParticipantSessionStatus status = ToSessionStatus(p);
            ParticipantNetState updated = new ParticipantNetState(p.TurnIndex, p.ClientId, status, p.JailTurnsRemaining, p.SkipTurnsRemaining);

            for (int i = 0; i < participantStatesNet.Count; i++)
            {
                if (participantStatesNet[i].PawnSlot == slotIndex)
                {
                    participantStatesNet[i] = updated;
                    return;
                }
            }

            participantStatesNet.Add(updated);
        }

        private bool TryGetSlotFromParticipantStatesNet(ulong clientId, out int pawnSlot)
        {
            if (participantStatesNet != null)
            {
                for (int i = 0; i < participantStatesNet.Count; i++)
                {
                    ParticipantNetState state = participantStatesNet[i];
                    if ((state.SessionStatus == ParticipantSessionStatus.Connected ||
                         state.SessionStatus == ParticipantSessionStatus.Bankrupt) &&
                        state.ClientId == clientId)
                    {
                        pawnSlot = state.PawnSlot;
                        return true;
                    }
                }
            }

            pawnSlot = -1;
            return false;
        }

        private void HandleParticipantStatesChanged(NetworkListEvent<ParticipantNetState> _)
        {
            ParticipantsChanged?.Invoke();
            EconomyChanged?.Invoke();
        }

        private void HandlePawnOwnershipChanged(PlayerPawnNetworkSync _)
        {
            ParticipantsChanged?.Invoke();
            EconomyChanged?.Invoke();
            ActionCardsChanged?.Invoke();
        }

        // ── Client announcement & Reconnect on Server ───────────────────────────────

        private IEnumerator ClientIdentityAnnouncementRoutine()
        {
            while (!IsSpawned ||
                   !IsInitialized ||
                   NetworkManager.Singleton == null ||
                   !NetworkManager.Singleton.IsConnectedClient)
            {
                if (isEndingGame || isReturningToMenu)
                {
                    yield break;
                }

                yield return null;
            }

            float waitDeadline = Time.unscaledTime + 1f;
            while (Time.unscaledTime < waitDeadline)
            {
                if (coordinator == null)
                {
                    coordinator = MultiplayerFlowCoordinator.Instance ?? FindAnyObjectByType<MultiplayerFlowCoordinator>();
                }

                if (coordinator != null && !string.IsNullOrWhiteSpace(coordinator.LocalPlayerId))
                {
                    break;
                }

                yield return null;
            }

            string authPlayerId = coordinator != null ? coordinator.LocalPlayerId : string.Empty;
            string displayName = coordinator != null ? coordinator.LocalDisplayName : string.Empty;

            if (!isEndingGame && !isReturningToMenu && IsSpawned)
            {
                AnnouncePlayerIdentityServerRpc(authPlayerId, displayName);
            }
        }

        [ServerRpc(RequireOwnership = false)]
        private void AnnouncePlayerIdentityServerRpc(
            string authPlayerId,
            string displayName,
            ServerRpcParams serverRpcParams = default)
        {
            if (!IsServer || !IsInitialized || isEndingGame)
            {
                return;
            }

            ulong senderClientId = serverRpcParams.Receive.SenderClientId;

            TurnParticipant seated = turnStateMachine.FindConnectedParticipantByClientId(senderClientId);

            if (seated != null)
            {
                CorrectSeatOnServer(seated, senderClientId, authPlayerId);
                return;
            }

            HandlePlayerReconnectedOnServer(senderClientId, authPlayerId, displayName);
        }

        private void CorrectSeatOnServer(TurnParticipant current, ulong clientId, string authPlayerId)
        {
            if (string.IsNullOrWhiteSpace(authPlayerId))
            {
                return;
            }

            if (string.Equals(current.AuthPlayerId, authPlayerId, StringComparison.Ordinal))
            {
                confirmedSeats.Add(current.TurnIndex);
                return;
            }

            TurnParticipant expected = turnStateMachine.FindReconnectCandidate(authPlayerId, string.Empty);

            if (expected == null || expected == current || expected.IsEliminated || !expected.IsConnected)
            {
                return;
            }

            bool claimerAlreadyHasSeat = confirmedSeats.Contains(current.TurnIndex);
            bool seatBelongsToOther = confirmedSeats.Contains(expected.TurnIndex) || IsHostSeat(expected);

            if (claimerAlreadyHasSeat || seatBelongsToOther)
            {
                Debug.LogWarning($"[Reconnect] Client {clientId} claimed seat {expected.TurnIndex}, which is already taken.");
                return;
            }

            ulong displacedClientId = expected.ClientId;
            SeatClientOnServer(expected.TurnIndex, clientId);
            SeatClientOnServer(current.TurnIndex, displacedClientId);
            confirmedSeats.Add(expected.TurnIndex);
            SetServerState(turnStateMachine.State);

            HandleActionCardHandChanged(expected.TurnIndex, _actionCardService.GetHandEntries(expected.TurnIndex));
            HandleActionCardHandChanged(current.TurnIndex, _actionCardService.GetHandEntries(current.TurnIndex));
            ParticipantsChanged?.Invoke();
        }

        private bool IsHostSeat(TurnParticipant participant)
        {
            return participant.ClientId == NetworkManager.ServerClientId &&
                   coordinator != null &&
                   string.Equals(participant.AuthPlayerId, coordinator.LocalPlayerId, StringComparison.Ordinal);
        }

        private void SeatClientOnServer(int slot, ulong clientId)
        {
            turnStateMachine.UpdateParticipantClientId(slot, clientId);
            SyncParticipantNetState(slot);

            NetworkObject pawnObject = Registry.FindBySlot(slot)?.NetworkObject;

            if (pawnObject != null && pawnObject.IsSpawned && pawnObject.OwnerClientId != clientId)
            {
                pawnObject.ChangeOwnership(clientId);
            }
        }

        private void HandlePlayerReconnectedOnServer(ulong newClientId, string authPlayerId, string displayName)
        {
            TurnParticipant participant = turnStateMachine.FindReconnectCandidate(authPlayerId, displayName);

            if (participant == null || (participant.IsEliminated && !participant.IsBankrupt))
            {
                Debug.LogWarning($"[Reconnect] Rejected client {newClientId} ('{displayName}', auth='{authPlayerId}').");
                RejectReconnectClientRpc(
                    "Unable to rejoin this match.",
                    BuildSingleClientParams(newClientId));
                return;
            }

            int slot = participant.TurnIndex;
            bool wasOfflineOrDifferentClient = !participant.IsConnected || participant.ClientId != newClientId;

            if (disconnectCoroutines.TryGetValue(slot, out Coroutine timer) && timer != null)
            {
                StopCoroutine(timer);
                disconnectCoroutines.Remove(slot);
            }

            turnStateMachine.UpdateParticipantClientId(slot, newClientId);
            SyncParticipantNetState(slot);

            PlayerPawnNetworkSync pawnSync = Registry.FindBySlot(slot);
            if (pawnSync != null)
            {
                pawnSync.SetEliminated(participant.IsBankrupt);

                if (pawnSync.NetworkObject != null && pawnSync.NetworkObject.IsSpawned)
                {
                    pawnSync.NetworkObject.DontDestroyWithOwner = true;

                    if (pawnSync.NetworkObject.OwnerClientId != newClientId)
                    {
                        pawnSync.NetworkObject.ChangeOwnership(newClientId);
                    }
                }

                if (!participant.IsBankrupt)
                {
                    pawnSync.ForceSpaceIndex(pawnSync.CurrentSpaceIndex);
                }
            }

            if (CurrentTurnIndex == slot)
            {
                SetServerState(turnStateMachine.State);
            }
            else
            {
                PublishTurnState();
            }

            SendActionCardHandToClient(slot, _actionCardService.GetHandEntries(slot), newClientId);
            ConfirmReconnectClientRpc(slot, BuildSingleClientParams(newClientId));

            if (wasOfflineOrDifferentClient)
            {
                _turnResolution?.SetEconomyMessage($"{participant.DisplayName} reconnected to the game!");
            }

            ParticipantsChanged?.Invoke();
        }

        [ClientRpc]
        private void ConfirmReconnectClientRpc(int slotIndex, ClientRpcParams clientRpcParams = default)
        {
            Registry.Refresh();
            ApplyPropertyOwnersToBoard();
            SyncLocalStateFromNetwork();
            ParticipantsChanged?.Invoke();
            EconomyChanged?.Invoke();
            ActionCardsChanged?.Invoke();
            Debug.Log($"[Reconnect] Confirmed reconnection to pawn slot {slotIndex}.");
        }

        [ClientRpc]
        private void RejectReconnectClientRpc(string reason, ClientRpcParams clientRpcParams = default)
        {
            isEndingGame = true;
            localStatusOverrideMessage = string.IsNullOrWhiteSpace(reason)
                ? "Cannot rejoin this match. Returning to menu..."
                : $"{reason} Returning to menu...";
            EconomyChanged?.Invoke();
            StartCoroutine(ReturnToMenuDelayedRoutine(2.5f));
        }

        // ── Disconnect handling & elimination ───────────────────────────────────────

        private void HandleClientDisconnected(ulong disconnectedClientId)
        {
            if (isEndingGame || isReturningToMenu)
            {
                return;
            }

            if (IsServer)
            {
                if (disconnectedClientId == NetworkManager.ServerClientId)
                {
                    return;
                }

                TurnParticipant participant = turnStateMachine.FindConnectedSpectatorOrParticipantByClientId(disconnectedClientId);
                if (participant != null)
                {
                    HandlePlayerDisconnectedOnServer(participant.TurnIndex);
                }
            }
            else
            {
                ulong localClientId = NetworkManager.Singleton != null
                    ? NetworkManager.Singleton.LocalClientId
                    : ulong.MaxValue;

                if (disconnectedClientId == localClientId || disconnectedClientId == NetworkManager.ServerClientId)
                {
                    isEndingGame = true;
                    localStatusOverrideMessage = "Host disconnected. Returning to menu...";
                    EconomyChanged?.Invoke();
                    StartCoroutine(ReturnToMenuDelayedRoutine(2.5f));
                }
            }
        }

        private void HandlePlayerDisconnectedOnServer(int slotIndex)
        {
            if (isEndingGame)
            {
                return;
            }

            TurnParticipant participant = turnStateMachine.GetParticipant(slotIndex);

            if (participant == null || (participant.IsEliminated && !participant.IsBankrupt))
            {
                return;
            }

            if (IsGameOver || participant.IsBankrupt)
            {
                // Nothing left to forfeit once the match is decided.
                if (participant.IsConnected)
                {
                    turnStateMachine.SetParticipantConnected(slotIndex, false);
                    SyncParticipantNetState(slotIndex);
                    ParticipantsChanged?.Invoke();
                }

                return;
            }

            if (!turnStateMachine.IsParticipantConnected(slotIndex) && disconnectCoroutines.ContainsKey(slotIndex))
            {
                return;
            }

            turnStateMachine.SetParticipantConnected(slotIndex, false);
            SyncParticipantNetState(slotIndex);

            string playerName = turnStateMachine.GetParticipantName(slotIndex);
            _turnResolution?.SetEconomyMessage($"{playerName} disconnected! Reconnect time: {disconnectTimeoutSeconds:0}s...");

            if (disconnectCoroutines.TryGetValue(slotIndex, out Coroutine existing) && existing != null)
            {
                StopCoroutine(existing);
            }

            disconnectCoroutines[slotIndex] = StartCoroutine(DisconnectedPlayerCountdownRoutine(slotIndex, disconnectTimeoutSeconds));
            ParticipantsChanged?.Invoke();
        }

        private IEnumerator DisconnectedPlayerCountdownRoutine(int slotIndex, float duration)
        {
            float remaining = duration;
            string playerName = turnStateMachine.GetParticipantName(slotIndex);

            while (remaining > 0f)
            {
                yield return new WaitForSeconds(1f);

                if (isEndingGame || turnStateMachine.IsParticipantConnected(slotIndex) || turnStateMachine.IsParticipantEliminated(slotIndex))
                {
                    disconnectCoroutines.Remove(slotIndex);
                    yield break;
                }

                remaining -= 1f;
                if (remaining == 45f || remaining == 30f || remaining == 20f || remaining == 15f || (remaining <= 10f && remaining > 0f))
                {
                    _turnResolution?.SetEconomyMessage($"{playerName} offline. Time remaining: {remaining:0}s");
                }
            }

            EliminatePlayerOnServer(slotIndex, "timeout expired");
        }

        private void EliminatePlayerOnServer(int slotIndex, string reason)
        {
            EliminatePlayerInternal(slotIndex, reason, bankrupt: false);
        }

        private void BankruptPlayerOnServer(int slotIndex, string reason)
        {
            EliminatePlayerInternal(slotIndex, reason, bankrupt: true);
        }

        private void EliminatePlayerInternal(int slotIndex, string reason, bool bankrupt)
        {
            if (!IsServer || isEndingGame || IsGameOver || turnStateMachine.IsParticipantEliminated(slotIndex))
            {
                return;
            }

            if (disconnectCoroutines.TryGetValue(slotIndex, out Coroutine timer) && timer != null)
            {
                StopCoroutine(timer);
                disconnectCoroutines.Remove(slotIndex);
            }

            string playerName = turnStateMachine.GetParticipantName(slotIndex);

            if (bankrupt)
            {
                turnStateMachine.MarkParticipantBankrupt(slotIndex);
            }
            else
            {
                turnStateMachine.MarkParticipantEliminated(slotIndex);
            }

            SyncParticipantNetState(slotIndex);

            CleanupPaymentsForEliminatedPlayer(slotIndex);
            _actionCardService?.ClearHand(slotIndex);
            ReleaseEliminatedPlayerAssets(slotIndex);

            PlayerPawnNetworkSync pawnSync = Registry.FindBySlot(slotIndex);
            if (pawnSync != null)
            {
                pawnSync.SetEliminated(true);
            }

            if (CurrentTurnIndex == slotIndex)
            {
                pendingPurchaseSpaceIndexNet.Value = -1;
                pendingCardMoves.Clear();
                pendingCardSwaps.Clear();

                if (turnCoroutine != null)
                {
                    StopCoroutine(turnCoroutine);
                    turnCoroutine = null;
                }

                if (cardResolutionCoroutine != null)
                {
                    StopCoroutine(cardResolutionCoroutine);
                    cardResolutionCoroutine = null;
                }

                if (isResolvingCard || cardResolutionNet.Value)
                {
                    EndCardResolution();
                }
            }

            string outcome = bankrupt ? "went bankrupt" : "eliminated";
            _turnResolution?.SetEconomyMessage($"{playerName} {outcome} ({reason}).");
            ParticipantsChanged?.Invoke();

            if (turnStateMachine.ActiveParticipantCount <= 1)
            {
                TurnParticipant winner = turnStateMachine.GetFirstActiveParticipant();
                string winnerName = winner != null ? winner.DisplayName : "Nobody";
                EndGameServer(winnerName, "Last player standing.");
                return;
            }

            if (CurrentTurnIndex == slotIndex)
            {
                AdvanceTurnServer();
            }
        }

        private void CleanupPaymentsForEliminatedPlayer(int slotIndex)
        {
            queuedPayments.RemoveAll(p => p.PayerPawnSlot == slotIndex || p.RecipientPawnSlot == slotIndex);

            PendingPaymentState activePayment = pendingPaymentNet.Value;
            if (activePayment.HasPayment &&
                (activePayment.PayerPawnSlot == slotIndex || activePayment.RecipientPawnSlot == slotIndex))
            {
                PromoteNextPayment();
            }
        }

        private void ReleaseEliminatedPlayerAssets(int slotIndex)
        {
            _economyService?.SetBalance(slotIndex, 0);

            if (propertyOwnershipNet != null)
            {
                for (int i = 0; i < propertyOwnershipNet.Count; i++)
                {
                    if (propertyOwnershipNet[i].OwnerPawnSlot == slotIndex)
                    {
                        propertyOwnershipNet[i] = new PropertyOwnershipState(
                            propertyOwnershipNet[i].SpaceIndex,
                            -1,
                            string.Empty,
                            string.Empty);
                    }
                }

                ApplyPropertyOwnersToBoard();
            }

            EconomyChanged?.Invoke();
        }

        // ── Forfeit & Match Shutdown ────────────────────────────────────────────────

        private IEnumerator ClientLeaveRoutine()
        {
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsConnectedClient)
            {
                NotifyPlayerForfeitServerRpc();
                yield return new WaitForSeconds(0.15f);
            }

            yield return ReturnToMenuRoutine();
        }

        [ServerRpc(RequireOwnership = false)]
        private void NotifyPlayerForfeitServerRpc(ServerRpcParams serverRpcParams = default)
        {
            if (!IsServer || isEndingGame)
            {
                return;
            }

            TurnParticipant participant = turnStateMachine.FindConnectedSpectatorOrParticipantByClientId(serverRpcParams.Receive.SenderClientId);
            if (participant == null)
            {
                return;
            }

            if (IsGameOver || participant.IsBankrupt)
            {
                turnStateMachine.SetParticipantConnected(participant.TurnIndex, false);
                SyncParticipantNetState(participant.TurnIndex);
                ParticipantsChanged?.Invoke();
                return;
            }

            EliminatePlayerOnServer(participant.TurnIndex, "left the game");
        }

        private IEnumerator EndGameDelayedRoutine(float delay, string winnerName)
        {
            isEndingGame = true;

            foreach (Coroutine routine in disconnectCoroutines.Values)
            {
                if (routine != null)
                {
                    StopCoroutine(routine);
                }
            }
            disconnectCoroutines.Clear();

            NotifyGameEndedClientRpc(winnerName);
            yield return new WaitForSeconds(delay);
            ReturnToMenu();
        }

        [ClientRpc]
        private void NotifyGameEndedClientRpc(string winnerName)
        {
            isEndingGame = true;

            if (!IsServer)
            {
                localStatusOverrideMessage = $"Game Over! Winner: {winnerName}";
                EconomyChanged?.Invoke();

                if (!isReturningToMenu)
                {
                    StartCoroutine(ReturnToMenuDelayedRoutine(3.5f));
                }
            }
        }

        private IEnumerator ReturnToMenuDelayedRoutine(float delay)
        {
            yield return new WaitForSeconds(delay);
            ReturnToMenu();
        }

        public void ReturnToMenu()
        {
            if (isReturningToMenu && !IsServer)
            {
                // Avoid starting multiple load routines if already leaving
            }

            StartCoroutine(ReturnToMenuRoutine());
        }

        private IEnumerator ReturnToMenuRoutine()
        {
            isReturningToMenu = true;

            if (NetworkManager.Singleton != null &&
                (NetworkManager.Singleton.IsClient || NetworkManager.Singleton.IsServer))
            {
                NetworkManager.Singleton.Shutdown();
            }

            MultiplayerFlowCoordinator activeCoordinator = coordinator != null ? coordinator : MultiplayerFlowCoordinator.Instance;
            if (activeCoordinator != null)
            {
                System.Threading.Tasks.Task leaveTask = activeCoordinator.LeaveLobbyAsync();
                while (!leaveTask.IsCompleted)
                {
                    yield return null;
                }
            }

            SceneManager.LoadScene("Menu", LoadSceneMode.Single);
        }

        private static ClientRpcParams BuildSingleClientParams(ulong targetClientId)
        {
            return new ClientRpcParams
            {
                Send = new ClientRpcSendParams
                {
                    TargetClientIds = new[] { targetClientId }
                }
            };
        }
    }
}