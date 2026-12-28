using System;
using System.Collections.Generic;
using EconomyGame.Board;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace EconomyGame.Multiplayer.Gameplay
{
    public sealed partial class MultiplayerGameSessionController
    {
        [Header("Match Length")]
        [Tooltip("Full rounds before the match ends on length. 0 = play until one player is left.")]
        [SerializeField] private int roundLimit = 60;

        private readonly NetworkVariable<int> roundNumberNet = new NetworkVariable<int>(
            0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private readonly NetworkVariable<int> roundLimitNet = new NetworkVariable<int>(
            0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private readonly NetworkVariable<bool> gameOverNet = new NetworkVariable<bool>(
            false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private readonly NetworkVariable<FixedString64Bytes> gameWinnerNameNet = new NetworkVariable<FixedString64Bytes>(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private readonly NetworkVariable<FixedString128Bytes> gameOverMessageNet = new NetworkVariable<FixedString128Bytes>(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private const int MinRematchPlayers = 2;

        public event Action GameOverChanged;
        public event Action RoundChanged;

        public int RoundNumber => roundNumberNet.Value;
        public int RoundLimit => roundLimitNet.Value;
        public bool IsGameOver => gameOverNet.Value;
        public string GameWinnerName => gameWinnerNameNet.Value.ToString();
        public string GameOverMessage => gameOverMessageNet.Value.ToString();
        public bool CanRequestPlayAgain => IsGameOver && IsServer && CountConnectedParticipants() >= MinRematchPlayers;
        public bool IsLocalPlayerBankrupt => IsParticipantBankrupt(GetLocalPawnSlot());

        private int CountConnectedParticipants()
        {
            int count = 0;
            IReadOnlyList<TurnParticipant> participants = turnStateMachine.Participants;

            for (int i = 0; i < participants.Count; i++)
            {
                if (participants[i] != null && participants[i].IsConnected)
                {
                    count++;
                }
            }

            return count;
        }

        private void HandleGameOverChanged(bool previousValue, bool currentValue)
        {
            GameOverChanged?.Invoke();
        }

        private void HandleRoundNumberChanged(int previousValue, int currentValue)
        {
            RoundChanged?.Invoke();
        }

        public bool IsParticipantBankrupt(int pawnSlot)
        {
            if (pawnSlot < 0)
            {
                return false;
            }

            TurnParticipant participant = turnStateMachine.GetParticipant(pawnSlot);

            if (participant != null)
            {
                return participant.IsBankrupt;
            }

            // Clients keep no participant list; the replicated status is the source there.
            return GetParticipantStatus(pawnSlot) == ParticipantSessionStatus.Bankrupt;
        }

        public string GetRoundLabel()
        {
            int limit = MatchLengthRules.Normalize(roundLimitNet.Value);
            return limit > MatchLengthRules.Unlimited
                ? $"Round {roundNumberNet.Value}/{limit}"
                : $"Round {roundNumberNet.Value}";
        }

        public int GetPlayerNetWorth(int pawnSlot)
        {
            if (pawnSlot < 0 || _economyService == null)
            {
                return 0;
            }

            int total = _economyService.GetBalance(pawnSlot);

            if (boardManager == null)
            {
                return total;
            }

            IReadOnlyList<PropertyOwnershipState> ownerships = _economyService.GetAllPropertyOwnerships();
            for (int i = 0; i < ownerships.Count; i++)
            {
                PropertyOwnershipState ownership = ownerships[i];
                if (ownership.OwnerPawnSlot != pawnSlot)
                {
                    continue;
                }

                BoardSpaceView space = boardManager.GetSpace(ownership.SpaceIndex);
                if (space == null)
                {
                    continue;
                }

                total += space.price;

                int level = _economyService.GetPropertyHouses(ownership.SpaceIndex);
                if (level > 0)
                {
                    total += level * space.houseCost;
                }
            }

            return total;
        }

        public List<string> GetStandingsLines()
        {
            var standings = new List<string>();
            var rows = new List<(string Name, int NetWorth, bool Bankrupt, bool Eliminated)>();

            if (_economyService == null)
            {
                return standings;
            }

            // Seated players come from the replicated economy list, which exists on
            // every client; the server also has them there, so one path serves both.
            IReadOnlyList<PlayerEconomyState> states = _economyService.GetAllEconomyStates();
            for (int i = 0; i < states.Count; i++)
            {
                PlayerEconomyState state = states[i];
                ParticipantSessionStatus status = GetParticipantStatus(state.PawnSlot);
                if (status == ParticipantSessionStatus.Disconnected)
                {
                    status = ParticipantSessionStatus.Connected;
                }

                rows.Add((
                    state.DisplayName.ToString(),
                    GetPlayerNetWorth(state.PawnSlot),
                    status == ParticipantSessionStatus.Bankrupt,
                    status == ParticipantSessionStatus.Eliminated));
            }

            rows.Sort((a, b) => b.NetWorth.CompareTo(a.NetWorth));

            for (int i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                string suffix = row.Bankrupt ? " (bankrupt)" : row.Eliminated ? " (left)" : string.Empty;
                standings.Add($"{i + 1}. {row.Name}{suffix} — {row.NetWorth}");
            }

            return standings;
        }

        private void InitializeMatchLengthServer()
        {
            roundNumberNet.Value = 1;
            roundLimitNet.Value = MatchLengthRules.Normalize(roundLimit);
            gameOverNet.Value = false;
            gameWinnerNameNet.Value = default;
            gameOverMessageNet.Value = default;
        }

        private void HandleGamePhaseAdvanceServer(int previousTurnIndex)
        {
            if (!IsServer || IsGameOver)
            {
                return;
            }

            int newTurnIndex = turnStateMachine.State.TurnIndex;
            if (newTurnIndex > previousTurnIndex)
            {
                return;
            }

            if (MatchLengthRules.IsLimitReached(roundNumberNet.Value, roundLimitNet.Value))
            {
                EndGameByRoundLimitServer();
                return;
            }

            roundNumberNet.Value++;
        }

        private void EndGameByRoundLimitServer()
        {
            TurnParticipant best = FindHighestNetWorthParticipant();
            string winnerName = best != null ? best.DisplayName : "Nobody";
            EndGameServer(winnerName, $"Round limit reached ({MatchLengthRules.Normalize(roundLimitNet.Value)} rounds). Highest net worth wins.");
        }

        private TurnParticipant FindHighestNetWorthParticipant()
        {
            TurnParticipant best = null;
            int bestWorth = int.MinValue;

            IReadOnlyList<TurnParticipant> participants = turnStateMachine.Participants;
            for (int i = 0; i < participants.Count; i++)
            {
                TurnParticipant participant = participants[i];
                if (participant == null || participant.IsEliminated)
                {
                    continue;
                }

                int worth = GetPlayerNetWorth(participant.TurnIndex);
                if (worth > bestWorth)
                {
                    best = participant;
                    bestWorth = worth;
                }
            }

            return best;
        }

        private void EndGameServer(string winnerName, string message)
        {
            if (!IsServer || IsGameOver)
            {
                return;
            }

            StopActiveResolutionCoroutines();

            queuedPayments.Clear();
            pendingPaymentNet.Value = default;
            pendingPurchaseSpaceIndexNet.Value = -1;
            pendingCardMoves.Clear();
            pendingCardSwaps.Clear();
            ClearActiveTradeServer();

            gameWinnerNameNet.Value = new FixedString64Bytes(
                TurnResolutionService.TruncateUtf8(winnerName, TurnResolutionService.MaxNameBytes));
            gameOverMessageNet.Value = new FixedString128Bytes(TurnResolutionService.TruncateUtf8(message));
            gameOverNet.Value = true;

            SetPhaseServer(TurnPhase.GameOver);
            _turnResolution?.SetEconomyMessage(string.IsNullOrWhiteSpace(winnerName)
                ? message
                : $"Game over! Winner: {winnerName}. {message}");

            ParticipantsChanged?.Invoke();
            GameOverChanged?.Invoke();
        }

        private void SetPhaseServer(TurnPhase phase)
        {
            TurnState state = turnStateMachine.State;
            turnStateMachine.SetState(new TurnState(
                state.TurnIndex,
                phase,
                state.DiceRoll,
                state.ActivePlayerName,
                state.ActiveClientId,
                state.IsInitialized,
                state.DiceFirst,
                state.DiceSecond,
                false));
            SetServerState(turnStateMachine.State);
        }

        private void StopActiveResolutionCoroutines()
        {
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

        public void RequestPlayAgain()
        {
            if (!CanRequestPlayAgain)
            {
                return;
            }

            ResetMatchForRetryServer();
        }

        public void RequestReturnToMenu()
        {
            RequestLeaveGame();
        }

        private void ResetMatchForRetryServer()
        {
            if (!IsServer || !IsGameOver)
            {
                return;
            }

            StopActiveResolutionCoroutines();

            queuedPayments.Clear();
            pendingPaymentNet.Value = default;
            pendingPurchaseSpaceIndexNet.Value = -1;
            pendingCardMoves.Clear();
            pendingCardSwaps.Clear();
            ClearActiveTradeServer();
            ClearActiveAuctionServer();

            _actionCardService?.ResetDeck();
            _eventCardService?.ResetDeck();

            IReadOnlyList<TurnParticipant> participants = turnStateMachine.Participants;
            for (int i = 0; i < participants.Count; i++)
            {
                TurnParticipant participant = participants[i];
                if (participant == null)
                {
                    continue;
                }

                if (participant.IsConnected)
                {
                    turnStateMachine.ReviveParticipant(participant.TurnIndex);
                    _economyService.SetBalance(participant.TurnIndex, startingBalance);
                    _economyService.SetHousesBuiltThisLap(participant.TurnIndex, 0);
                }
                else
                {
                    _economyService.SetBalance(participant.TurnIndex, 0);

                    bool leftAfterSurviving = !participant.IsEliminated;

                    if (leftAfterSurviving)
                    {
                        turnStateMachine.MarkParticipantEliminated(participant.TurnIndex);
                    }
                }

                SyncParticipantNetState(participant.TurnIndex);
            }

            if (propertyOwnershipNet != null)
            {
                for (int i = 0; i < propertyOwnershipNet.Count; i++)
                {
                    PropertyOwnershipState ownership = propertyOwnershipNet[i];
                    propertyOwnershipNet[i] = new PropertyOwnershipState(
                        ownership.SpaceIndex, -1, string.Empty, string.Empty);
                }

                ApplyPropertyOwnersToBoard();
            }

            for (int i = 0; i < participants.Count; i++)
            {
                TurnParticipant participant = participants[i];
                if (participant == null)
                {
                    continue;
                }

                PlayerPawnNetworkSync pawnSync = Registry.FindBySlot(participant.TurnIndex);
                if (pawnSync == null)
                {
                    continue;
                }

                pawnSync.SetEliminated(!participant.IsConnected);
                if (participant.IsConnected)
                {
                    pawnSync.ForceSpaceIndex(startSpaceIndex);
                }
            }

            roundNumberNet.Value = 1;
            gameOverNet.Value = false;
            gameWinnerNameNet.Value = default;
            gameOverMessageNet.Value = default;

            turnStateMachine.StartGame(0);
            lastResolvedSpaceIndexNet.Value = startSpaceIndex;
            lastEconomyMessageNet.Value = new FixedString128Bytes("Rematch started.");
            SetServerState(turnStateMachine.State);

            SendInitialActionCardHands();

            ParticipantsChanged?.Invoke();
            EconomyChanged?.Invoke();
            GameOverChanged?.Invoke();
        }
    }
}
