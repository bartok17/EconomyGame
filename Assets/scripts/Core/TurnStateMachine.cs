using System;
using System.Collections.Generic;
using System.Linq;

namespace EconomyGame.Multiplayer.Gameplay
{
    public sealed class TurnStateMachine
    {
        private readonly List<TurnParticipant> participants = new List<TurnParticipant>();

        public TurnStateMachine()
        {
            State = new TurnState(0, TurnPhase.WaitingForSetup, 0, string.Empty, 0, false);
        }

        public TurnState State { get; private set; }
        public int ParticipantCount => participants.Count;
        public int ActiveParticipantCount => participants.Count(p => !p.IsEliminated);
        public IReadOnlyList<TurnParticipant> Participants => participants;

        public void SetParticipants(IEnumerable<TurnParticipant> turnParticipants)
        {
            participants.Clear();

            if (turnParticipants != null)
            {
                participants.AddRange(turnParticipants.Where(p => p != null));
            }
        }

        public void SetState(TurnState state)
        {
            if (state != null)
            {
                State = state;
            }
        }

        public void StartGame(int startingTurnIndex = 0)
        {
            int resolvedIndex = startingTurnIndex;
            TurnParticipant target = participants.Count > 0 ? GetParticipant(startingTurnIndex) : null;

            if (participants.Count > 0 && (target == null || target.IsEliminated))
            {
                TurnParticipant firstActive = GetFirstActiveParticipant();
                if (firstActive != null)
                {
                    resolvedIndex = firstActive.TurnIndex;
                    target = firstActive;
                }
            }

            State = new TurnState(
                resolvedIndex,
                ResolveStartPhase(target),
                0,
                GetParticipantName(resolvedIndex),
                GetParticipantClientId(resolvedIndex),
                true);
        }

        public void BeginRoll(int diceRoll, int diceFirst = 0, int diceSecond = 0)
        {
            State = new TurnState(
                State.TurnIndex,
                TurnPhase.MovingPawn,
                diceRoll,
                State.ActivePlayerName,
                State.ActiveClientId,
                true,
                diceFirst,
                diceSecond,
                false);
        }

        public void BeginResolve()
        {
            State = new TurnState(
                State.TurnIndex,
                TurnPhase.ResolvingSpace,
                State.DiceRoll,
                State.ActivePlayerName,
                State.ActiveClientId,
                true,
                State.DiceFirst,
                State.DiceSecond,
                false);
        }

        public void BeginWaitingForEndTurn(bool extraRollPending = false)
        {
            State = new TurnState(
                State.TurnIndex,
                TurnPhase.WaitingForEndTurn,
                State.DiceRoll,
                State.ActivePlayerName,
                State.ActiveClientId,
                true,
                State.DiceFirst,
                State.DiceSecond,
                extraRollPending);
        }

        public IReadOnlyList<TurnParticipant> AdvanceTurn()
        {
            var skipped = new List<TurnParticipant>();

            if (participants.Count == 0)
            {
                StartGame(State.TurnIndex);
                return skipped;
            }

            int currentListIndex = participants.FindIndex(p => p.TurnIndex == State.TurnIndex);
            if (currentListIndex < 0)
            {
                currentListIndex = Normalize(State.TurnIndex);
            }

            TurnParticipant nextParticipant = null;

            for (int step = 1; step <= participants.Count; step++)
            {
                TurnParticipant candidate = participants[(currentListIndex + step) % participants.Count];

                if (candidate.IsEliminated)
                {
                    continue;
                }

                if (candidate.SkipTurnsRemaining > 0)
                {
                    candidate.SkipTurnsRemaining--;
                    skipped.Add(candidate);
                    continue;
                }

                nextParticipant = candidate;
                break;
            }

            if (nextParticipant == null)
            {
                nextParticipant = GetNextActiveParticipant(currentListIndex);
            }

            if (nextParticipant == null)
            {
                return skipped;
            }

            State = new TurnState(
                nextParticipant.TurnIndex,
                ResolveStartPhase(nextParticipant),
                0,
                GetParticipantName(nextParticipant.TurnIndex),
                nextParticipant.ClientId,
                true);

            return skipped;
        }

        public void SkipNextTurn(int slotIndex)
        {
            TurnParticipant participant = GetParticipant(slotIndex);

            if (participant == null || participant.IsEliminated)
            {
                return;
            }

            participant.SkipTurnsRemaining++;
        }

        public void SetSkipTurns(int slotIndex, int turns)
        {
            TurnParticipant participant = GetParticipant(slotIndex);

            if (participant == null || participant.IsEliminated)
            {
                return;
            }

            participant.SkipTurnsRemaining = turns < 0 ? 0 : turns;
        }

        public int GetSkipTurnsRemaining(int slotIndex)
        {
            TurnParticipant participant = GetParticipant(slotIndex);
            return participant != null ? participant.SkipTurnsRemaining : 0;
        }

        public void ClearSkipTurns()
        {
            for (int i = 0; i < participants.Count; i++)
            {
                participants[i].SkipTurnsRemaining = 0;
            }
        }
        
        public TurnParticipant GetParticipant(int slotIndex)
        {
            for (int i = 0; i < participants.Count; i++)
            {
                if (participants[i].TurnIndex == slotIndex)
                {
                    return participants[i];
                }
            }

            return null;
        }

        public TurnParticipant GetFirstActiveParticipant()
        {
            for (int i = 0; i < participants.Count; i++)
            {
                if (!participants[i].IsEliminated)
                {
                    return participants[i];
                }
            }

            return null;
        }

        private TurnParticipant GetNextActiveParticipant(int currentListIndex)
        {
            for (int step = 1; step <= participants.Count; step++)
            {
                TurnParticipant candidate = participants[(currentListIndex + step) % participants.Count];

                if (!candidate.IsEliminated)
                {
                    return candidate;
                }
            }

            return null;
        }

        public void SetParticipantConnected(int slotIndex, bool isConnected)
        {
            TurnParticipant participant = GetParticipant(slotIndex);
            if (participant != null && (!participant.IsEliminated || participant.IsBankrupt))
            {
                participant.IsConnected = isConnected;
            }
        }

        public bool IsParticipantConnected(int slotIndex)
        {
            if (participants.Count == 0)
            {
                return true;
            }

            TurnParticipant participant = GetParticipant(slotIndex);
            return participant != null && !participant.IsEliminated && participant.IsConnected;
        }

        public bool IsParticipantEliminated(int slotIndex)
        {
            TurnParticipant participant = GetParticipant(slotIndex);
            return participant != null && participant.IsEliminated;
        }

        public void MarkParticipantEliminated(int slotIndex)
        {
            TurnParticipant participant = GetParticipant(slotIndex);
            if (participant == null)
            {
                return;
            }
            
            participant.IsEliminated = true;
            participant.IsConnected = false;
            participant.JailTurnsRemaining = 0;
            participant.SkipTurnsRemaining = 0;
        }

        public void MarkParticipantBankrupt(int slotIndex)
        {
            TurnParticipant participant = GetParticipant(slotIndex);
            if (participant == null)
            {
                return;
            }

            participant.IsBankrupt = true;
            participant.IsEliminated = true;
            participant.JailTurnsRemaining = 0;
            participant.SkipTurnsRemaining = 0;
            // IsConnected stays true: bankrupt players keep spectating the rest of the match.
        }
        public void ReviveParticipant(int slotIndex)
        {
            TurnParticipant participant = GetParticipant(slotIndex);
            if (participant == null)
            {
                return;
            }

            participant.IsEliminated = false;
            participant.IsBankrupt = false;
            participant.JailTurnsRemaining = 0;
            participant.SkipTurnsRemaining = 0;
        }
        
        public void SendToJail(int slotIndex, int turns)
        {
            TurnParticipant participant = GetParticipant(slotIndex);
            if (participant == null || participant.IsEliminated)
            {
                return;
            }
            
            participant.JailTurnsRemaining = turns < 0 ? 0 : turns;
        }
        
        public int ConsumeJailTurn(int slotIndex)
        {
            TurnParticipant participant = GetParticipant(slotIndex);
            if (participant == null || participant.JailTurnsRemaining <= 0)
            {
                return 0;
            }
            
            participant.JailTurnsRemaining--;
            return participant.JailTurnsRemaining;
        }
        
        public void ReleaseFromJail(int slotIndex)
        {
            TurnParticipant participant = GetParticipant(slotIndex);
            if (participant == null)
            {
                return;
            }
            
            participant.JailTurnsRemaining = 0;
            if (State != null && State.TurnIndex == slotIndex && State.Phase == TurnPhase.InJail)
            {
                State = new TurnState(
                    State.TurnIndex,
                    TurnPhase.AwaitingRoll,
                    State.DiceRoll,
                    State.ActivePlayerName,
                    State.ActiveClientId,
                    State.IsInitialized,
                    State.DiceFirst,
                    State.DiceSecond,
                    false);
            }
        }
        
        public int GetJailTurnsRemaining(int slotIndex)
        {
            TurnParticipant participant = GetParticipant(slotIndex);
            return participant != null ? participant.JailTurnsRemaining : 0;
        }
        
        private static TurnPhase ResolveStartPhase(TurnParticipant participant)
        {
            return participant != null && participant.IsInJail
                ? TurnPhase.InJail
                : TurnPhase.AwaitingRoll;
        }

        public bool UpdateParticipantClientId(int slotIndex, ulong newClientId)
        {
            TurnParticipant participant = GetParticipant(slotIndex);
            if (participant == null || (participant.IsEliminated && !participant.IsBankrupt))
            {
                return false;
            }

            participant.ClientId = newClientId;
            participant.IsConnected = true;

            if (State != null && State.TurnIndex == slotIndex)
            {
                State = new TurnState(
                    State.TurnIndex,
                    State.Phase,
                    State.DiceRoll,
                    State.ActivePlayerName,
                    newClientId,
                    State.IsInitialized,
                    State.DiceFirst,
                    State.DiceSecond,
                    State.ExtraRollPending);
            }

            return true;
        }

        public TurnParticipant FindConnectedParticipantByClientId(ulong clientId)
        {
            for (int i = 0; i < participants.Count; i++)
            {
                TurnParticipant p = participants[i];
                if (!p.IsEliminated && p.IsConnected && p.ClientId == clientId)
                {
                    return p;
                }
            }

            return null;
        }

        public TurnParticipant FindConnectedSpectatorOrParticipantByClientId(ulong clientId)
        {
            for (int i = 0; i < participants.Count; i++)
            {
                TurnParticipant p = participants[i];
                if (p.IsBankrupt && p.IsConnected && p.ClientId == clientId)
                {
                    return p;
                }
            }

            return FindConnectedParticipantByClientId(clientId);
        }

        public TurnParticipant FindReconnectCandidate(string authPlayerId, string displayName)
        {
            bool anyAuthIds = participants.Any(p => !string.IsNullOrWhiteSpace(p.AuthPlayerId));

            if (anyAuthIds)
            {
                if (string.IsNullOrWhiteSpace(authPlayerId))
                {
                    return null;
                }

                for (int i = 0; i < participants.Count; i++)
                {
                    TurnParticipant p = participants[i];
                    if (IsReconnectable(p) && string.Equals(p.AuthPlayerId, authPlayerId, StringComparison.Ordinal))
                    {
                        return p;
                    }
                }

                return null;
            }

            if (string.IsNullOrWhiteSpace(displayName))
            {
                return null;
            }

            for (int i = 0; i < participants.Count; i++)
            {
                TurnParticipant p = participants[i];
                if (IsReconnectable(p) &&
                    !p.IsConnected &&
                    string.Equals(p.DisplayName, displayName, StringComparison.OrdinalIgnoreCase))
                {
                    return p;
                }
            }

            return null;
        }

        // Bankrupt players are out of the turn rotation but may still reconnect as spectators.
        private static bool IsReconnectable(TurnParticipant participant)
        {
            return !participant.IsEliminated || participant.IsBankrupt;
        }

        public bool IsAuthorizedTurnRequest(ulong senderClientId)
        {
            if (participants.Count == 0)
            {
                return true;
            }
            
            TurnParticipant active = GetParticipant(State.TurnIndex);
            return active != null && !active.IsEliminated && active.IsConnected && active.ClientId == senderClientId;
        }

        public string GetParticipantName(int turnIndex)
        {
            if (participants.Count == 0)
            {
                return $"Player {turnIndex + 1}";
            }

            TurnParticipant p = GetParticipant(turnIndex) ?? participants[Normalize(turnIndex)];
            return p != null && !string.IsNullOrWhiteSpace(p.DisplayName) ? p.DisplayName : $"Player {turnIndex + 1}";
        }

        public ulong GetParticipantClientId(int turnIndex)
        {
            if (participants.Count == 0)
            {
                return 0;
            }

            TurnParticipant p = GetParticipant(turnIndex) ?? participants[Normalize(turnIndex)];
            return p != null ? p.ClientId : 0;
        }

        private int Normalize(int turnIndex)
        {
            if (participants.Count == 0)
            {
                return 0;
            }
            
            int n = turnIndex % participants.Count;
            return n < 0 ? n + participants.Count : n;
        }
    }
}
