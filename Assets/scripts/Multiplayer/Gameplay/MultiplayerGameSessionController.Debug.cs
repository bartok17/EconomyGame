using System;
using System.Collections.Generic;
using System.Text;
using EconomyGame.Board;
using EconomyGame.Cards;
using EconomyGame.Debugging;
using EconomyGame.Multiplayer.Debugging;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace EconomyGame.Multiplayer.Gameplay
{
    /// <summary>Host-only console operations that answer with output lines or a failure message.</summary>
    public sealed partial class MultiplayerGameSessionController
    {
        [Header("Debugging")]
        [SerializeField] private bool enableDebugConsole = true;

        private DebugConsoleBridge debugConsoleBridge;
        private Coroutine debugLandCoroutine;
        private int debugForcedDieFirst;
        private int debugForcedDieSecond;
        private int debugForcedCardDie;

        public event Action<string, DebugCommandResult> DebugConsoleResponded;

        public DebugConsoleBridge DebugConsole => debugConsoleBridge ??= new DebugConsoleBridge(this);

        public bool DebugConsoleEnabled => enableDebugConsole;

        public int BoardSpaceCount => boardManager != null ? boardManager.SpaceCount : 0;

        public int JailSpaceIndex => jailSpaceIndex;

        public int PlayerCount => Registry.Count;

        public int GetPlayerBalance(int pawnSlot)
        {
            return _economyService != null ? _economyService.GetBalance(pawnSlot) : 0;
        }

        public void SendDebugCommandToServer(string line)
        {
            if (IsServer || string.IsNullOrWhiteSpace(line))
            {
                return;
            }

            DebugConsoleRequestServerRpc(line);
        }

        [ServerRpc(RequireOwnership = false)]
        private void DebugConsoleRequestServerRpc(string line, ServerRpcParams serverRpcParams = default)
        {
            if (!IsServer)
            {
                return;
            }

            DebugCommandResult result;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            result = enableDebugConsole
                ? DebugConsole.ExecuteOnServer(line)
                : DebugCommandResult.Fail("The debug console is disabled on the host.");
#else
            result = DebugCommandResult.Fail("Debug commands are not available in this build.");
#endif

            DebugConsoleResultClientRpc(
                line,
                result.IsSuccess,
                string.Join("\n", result.Lines),
                new ClientRpcParams
                {
                    Send = new ClientRpcSendParams
                    {
                        TargetClientIds = new[] { serverRpcParams.Receive.SenderClientId }
                    }
                });
        }

        // The payload travels as one newline-joined string: Netcode's ILPP cannot
        // serialize string arrays, but plain strings are supported.
        [ClientRpc]
        private void DebugConsoleResultClientRpc(
            string line,
            bool success,
            string payload,
            ClientRpcParams clientRpcParams = default)
        {
            string[] lines = string.IsNullOrEmpty(payload)
                ? Array.Empty<string>()
                : payload.Split('\n');

            DebugCommandResult result = success
                ? DebugCommandResult.OkLines(lines)
                : DebugCommandResult.Fail(payload);

            DebugConsoleResponded?.Invoke(line, result);
        }

        public DebugCommandResult DebugSetBalance(int pawnSlot, int amount)
        {
            if (!TryPrepareDebug(out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            if (!IsSeated(pawnSlot))
            {
                return DebugCommandResult.Fail($"Player slot {pawnSlot} is not in the game.");
            }

            _economyService.SetBalance(pawnSlot, amount);
            EconomyChanged?.Invoke();
            return DebugCommandResult.Ok($"{DebugPlayerName(pawnSlot)}: {amount}.");
        }

        public DebugCommandResult DebugAddBalance(int pawnSlot, int amount)
        {
            if (!TryPrepareDebug(out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            if (!IsSeated(pawnSlot))
            {
                return DebugCommandResult.Fail($"Player slot {pawnSlot} is not in the game.");
            }

            _economyService.AddBalance(pawnSlot, amount);
            EconomyChanged?.Invoke();
            return DebugCommandResult.Ok($"{DebugPlayerName(pawnSlot)}: {GetPlayerBalance(pawnSlot)}.");
        }

        public DebugCommandResult DebugResetEconomy()
        {
            if (!TryPrepareDebug(out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            var pawns = new List<PlayerPawnNetworkSync>();

            for (int i = 0; i < Registry.Count; i++)
            {
                pawns.Add(Registry.GetAtTurnIndex(i));
            }

            _turnResolution.InitializeEconomyState(pawns, BoardSpaceCount, startingBalance);
            ApplyPropertyOwnersToBoard();
            EconomyChanged?.Invoke();
            return DebugCommandResult.Ok($"Every balance is back to {startingBalance}.");
        }

        public DebugCommandResult DebugGrantCard(int pawnSlot, string cardId)
        {
            if (!TryPrepareDebug(out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            if (!IsSeated(pawnSlot))
            {
                return DebugCommandResult.Fail($"Player slot {pawnSlot} is not in the game.");
            }

            ActionCardGrantResult grant = _actionCardService.GrantSpecificCard(pawnSlot, cardId);
            string playerName = DebugPlayerName(pawnSlot);

            switch (grant.Outcome)
            {
                case ActionCardGrantOutcome.Added:
                    return DebugCommandResult.Ok($"{playerName} received {DescribeCard(grant.Card)}.");

                case ActionCardGrantOutcome.HandFullDiscarded:
                    return DebugCommandResult.Ok(
                        $"{playerName}'s hand is full - {DescribeCard(grant.Card)} was discarded.");

                case ActionCardGrantOutcome.DeckEmpty:
                    return DebugCommandResult.Fail(string.IsNullOrWhiteSpace(cardId)
                        ? "No action cards are left in the deck."
                        : $"No '{cardId}' is left in the draw pile.");

                default:
                    return DebugCommandResult.Fail("That player has no hand.");
            }
        }

        public DebugCommandResult DebugClearHand(int pawnSlot)
        {
            if (!TryPrepareDebug(out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            if (!_actionCardService.ClearHand(pawnSlot))
            {
                return DebugCommandResult.Fail($"Player slot {pawnSlot} has no hand.");
            }

            return DebugCommandResult.Ok($"{DebugPlayerName(pawnSlot)}'s hand was emptied.");
        }

        public DebugCommandResult DebugTriggerEvent(int pawnSlot)
        {
            if (!TryPrepareDebug(out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            if (!IsSeated(pawnSlot))
            {
                return DebugCommandResult.Fail($"Player slot {pawnSlot} is not in the game.");
            }

            PlayerPawnNetworkSync pawn = Registry.FindBySlot(pawnSlot);
            EventCardDrawResult draw = TriggerEventCard(pawnSlot);

            if (draw.Outcome == EventCardOutcome.DeckEmpty)
            {
                return DebugCommandResult.Fail("The event deck is empty.");
            }

            string message = BuildEventCardMessage(pawn, draw);

            if (!string.IsNullOrEmpty(message))
            {
                _turnResolution.SetEconomyMessage(message);
            }

            return DebugCommandResult.Ok(message);
        }

        public DebugCommandResult DebugForceCardDie(int forcedDie)
        {
            if (!TryPrepareDebug(out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            if (forcedDie < 0 || forcedDie > 6)
            {
                return DebugCommandResult.Fail("The die value must be between 1 and 6 (0 clears the force).");
            }

            debugForcedCardDie = forcedDie;
            return DebugCommandResult.Ok(forcedDie > 0
                ? $"The next card roll is forced to {forcedDie}."
                : "Card rolls are random again.");
        }

        public DebugCommandResult DebugPlayCard(
            int pawnSlot,
            string cardId,
            int targetPawnSlot = ActionCardParameters.NoTarget,
            int amount = 0)
        {
            if (!TryPrepareDebug(out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            if (!IsSeated(pawnSlot))
            {
                return DebugCommandResult.Fail($"Player slot {pawnSlot} is not in the game.");
            }

            if (isResolvingCard)
            {
                return DebugCommandResult.Fail("A card is already resolving.");
            }

            if (HasPendingPayment)
            {
                return DebugCommandResult.Fail("Finish the pending payment first.");
            }

            if (!ActionCardCatalog.TryGetDefinition(cardId, out ActionCardDefinition definition))
            {
                return DebugCommandResult.Fail($"Unknown card id '{cardId}'.");
            }

            IReadOnlyList<ActionCardHandEntry> entries = _actionCardService.GetHandEntries(pawnSlot);
            int instanceId = -1;

            for (int i = 0; i < entries.Count; i++)
            {
                if (string.Equals(entries[i].CardId.ToString(), cardId, StringComparison.OrdinalIgnoreCase))
                {
                    instanceId = entries[i].InstanceId;
                    break;
                }
            }

            if (instanceId < 0)
            {
                return DebugCommandResult.Fail($"{DebugPlayerName(pawnSlot)} has no '{cardId}' in hand.");
            }

            if (definition.Timing != CardTiming.Active)
            {
                return DebugCommandResult.Fail("Passive cards activate by themselves.");
            }

            bool beforeRoll = CurrentPhase == TurnPhase.AwaitingRoll;
            bool afterRoll = CurrentPhase == TurnPhase.WaitingForEndTurn;

            if (!beforeRoll && !afterRoll)
            {
                return DebugCommandResult.Fail("Cards can only be played during a turn (AwaitingRoll or WaitingForEndTurn).");
            }

            if (!CardActivationWindows.IsOpen(definition.ActivationWindow, beforeRoll, afterRoll))
            {
                return DebugCommandResult.Fail("This card cannot be played in the current window.");
            }

            PlayerPawnNetworkSync actingPawn = Registry.FindBySlot(pawnSlot);

            if (actingPawn == null || actingPawn.NetworkObject == null ||
                !turnStateMachine.IsAuthorizedTurnRequest(actingPawn.NetworkObject.OwnerClientId))
            {
                return DebugCommandResult.Fail($"It is not {DebugPlayerName(pawnSlot)}'s turn.");
            }

            var parameters = new ActionCardParameters(targetPawnSlot, amount);

            if (!definition.TryValidate(pawnSlot, parameters, BuildCardPlayerStates(), out string validationError))
            {
                return DebugCommandResult.Fail(validationError);
            }

            HandlePlayActionCardServer(pawnSlot, instanceId, parameters);
            return DebugCommandResult.Ok($"{DebugPlayerName(pawnSlot)} plays {definition.DisplayName}.");
        }

        public DebugCommandResult DebugSetSkipTurns(int pawnSlot, int turns)
        {
            if (!TryPrepareDebug(out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            if (!IsSeated(pawnSlot))
            {
                return DebugCommandResult.Fail($"Player slot {pawnSlot} is not in the game.");
            }

            if (turns < 0)
            {
                return DebugCommandResult.Fail("Skip turns cannot be negative.");
            }

            turnStateMachine.SetSkipTurns(pawnSlot, turns);
            SyncParticipantNetState(pawnSlot);
            ParticipantsChanged?.Invoke();

            return DebugCommandResult.Ok(turns == 0
                ? $"{DebugPlayerName(pawnSlot)} no longer skips a turn."
                : $"{DebugPlayerName(pawnSlot)} will skip {turns} {(turns == 1 ? "turn" : "turns")}.");
        }

        public DebugCommandResult DebugResetDecks()
        {
            if (!TryPrepareDebug(out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            _actionCardService.ResetDeck();
            _eventCardService.ResetDeck();
            return DebugCommandResult.Ok("Both decks were rebuilt and every hand was emptied.");
        }

        public DebugCommandResult DebugTeleport(int pawnSlot, int spaceIndex)
        {
            if (!TryPrepareDebug(out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            PlayerPawnNetworkSync pawn = Registry.FindBySlot(pawnSlot);

            if (pawn == null)
            {
                return DebugCommandResult.Fail($"Player slot {pawnSlot} has no pawn.");
            }

            if (BoardSpaceCount <= 0)
            {
                return DebugCommandResult.Fail("The board has no spaces yet.");
            }

            pawn.ForceSpaceIndex(spaceIndex);
            return DebugCommandResult.Ok($"{DebugPlayerName(pawnSlot)} moved to {DescribeSpace(spaceIndex)}.");
        }
        
        public DebugCommandResult DebugSendToJail(int pawnSlot)
        {
            if (!TryPrepareDebug(out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            PlayerPawnNetworkSync pawn = Registry.FindBySlot(pawnSlot);
            if (pawn == null)
            {
                return DebugCommandResult.Fail($"Player slot {pawnSlot} has no pawn.");
            }

            if (BoardSpaceCount <= 0)
            {
                return DebugCommandResult.Fail("The board has no spaces yet.");
            }

            int targetJailIndex = _turnResolution != null
                ? _turnResolution.FindFirstSpaceIndexByType(boardManager, BoardSpaceType.Jail, jailSpaceIndex)
                : boardManager.NormalizeIndex(jailSpaceIndex);

            pawn.ForceSpaceIndex(targetJailIndex);
            lastResolvedSpaceIndexNet.Value = targetJailIndex;
            ApplyJailPenaltyOnServer(pawnSlot, pawn.DisplayName, endPreRollWindow: false);

            if (CurrentTurnIndex == pawnSlot && CurrentPhase == TurnPhase.AwaitingRoll)
            {
                turnStateMachine.SetState(new TurnState(
                    CurrentTurnIndex,
                    TurnPhase.InJail,
                    LastDiceRoll,
                    ActivePlayerName,
                    ActiveClientId,
                    true,
                    LastDiceFirst,
                    LastDiceSecond,
                    false));
                SetServerState(turnStateMachine.State);
            }

            return DebugCommandResult.Ok(
                $"{DebugPlayerName(pawnSlot)} sent to {DescribeSpace(targetJailIndex)} for {Mathf.Max(1, jailPenaltyTurns)} turns.");
        }

        public DebugCommandResult DebugMove(int pawnSlot, int spaces)
        {
            if (!TryPrepareDebug(out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            if (spaces == 0)
            {
                return DebugCommandResult.Fail("Spaces must not be zero.");
            }

            if (isResolvingCard)
            {
                return DebugCommandResult.Fail("A card is already resolving.");
            }

            if (HasPendingPayment)
            {
                return DebugCommandResult.Fail("Finish the pending payment first.");
            }

            if (Registry.FindBySlot(pawnSlot) == null)
            {
                return DebugCommandResult.Fail($"Player slot {pawnSlot} has no pawn.");
            }

            BeginCardResolution();
            pendingCardMoves.Add(new CardMoveRequest(pawnSlot, spaces));
            cardResolutionCoroutine = StartCoroutine(ResolveCardMovesRoutine());
            return DebugCommandResult.Ok(
                $"{DebugPlayerName(pawnSlot)} moves {spaces} {(Mathf.Abs(spaces) == 1 ? "space" : "spaces")}.");
        }

        public DebugCommandResult DebugLand(int pawnSlot, int spaceIndex)
        {
            if (!TryPrepareDebug(out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            if (isResolvingCard)
            {
                return DebugCommandResult.Fail("A card is already resolving.");
            }

            if (HasPendingPayment)
            {
                return DebugCommandResult.Fail("Finish the pending payment first.");
            }

            if (Registry.FindBySlot(pawnSlot) == null)
            {
                return DebugCommandResult.Fail($"Player slot {pawnSlot} has no pawn.");
            }

            if (BoardSpaceCount <= 0)
            {
                return DebugCommandResult.Fail("The board has no spaces yet.");
            }

            BeginCardResolution();

            if (debugLandCoroutine != null)
            {
                StopCoroutine(debugLandCoroutine);
            }

            debugLandCoroutine = StartCoroutine(DebugLandRoutine(pawnSlot, spaceIndex));
            return DebugCommandResult.Ok($"{DebugPlayerName(pawnSlot)} lands on {DescribeSpace(spaceIndex)}.");
        }

        private System.Collections.IEnumerator DebugLandRoutine(int pawnSlot, int spaceIndex)
        {
            try
            {
                PlayerPawnNetworkSync pawn = Registry.FindBySlot(pawnSlot);

                if (pawn == null)
                {
                    yield break;
                }

                MovePawnClientRpc(pawnSlot, spaceIndex, pawnMoveDuration);
                yield return ResolveLandingEffectsRoutine(pawn, spaceIndex, passedStart: false, changeTurnPhase: false);
            }
            finally
            {
                EndCardResolution();
                debugLandCoroutine = null;
            }
        }

        public DebugCommandResult DebugSetPropertyOwner(int spaceIndex, int ownerPawnSlot)
        {
            if (!TryPrepareDebug(out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            if (!IsPropertySpace(spaceIndex))
            {
                return DebugCommandResult.Fail($"Space {spaceIndex} is not a property.");
            }

            if (!IsSeated(ownerPawnSlot))
            {
                return DebugCommandResult.Fail($"Player slot {ownerPawnSlot} is not in the game.");
            }

            PlayerEconomyState owner = _economyService.GetPlayerState(ownerPawnSlot);
            string ownerName = DebugPlayerName(ownerPawnSlot);
            _economyService.SetPropertyOwner(spaceIndex, ownerPawnSlot, owner.PlayerId.ToString(), ownerName);
            return DebugCommandResult.Ok($"{DescribeSpace(spaceIndex)} now belongs to {ownerName}.");
        }

        public DebugCommandResult DebugClearProperty(int spaceIndex)
        {
            if (!TryPrepareDebug(out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            bool removed = false;

            for (int i = 0; i < propertyOwnershipNet.Count; i++)
            {
                if (propertyOwnershipNet[i].SpaceIndex != spaceIndex)
                {
                    continue;
                }

                propertyOwnershipNet.RemoveAt(i);
                removed = true;
                break;
            }

            boardManager?.SetSpaceOwner(spaceIndex, string.Empty, -1);
            boardManager?.SetSpaceBuildings(spaceIndex, 0);

            return removed
                ? DebugCommandResult.Ok($"{DescribeSpace(spaceIndex)} is back with the bank.")
                : DebugCommandResult.Fail($"{DescribeSpace(spaceIndex)} is not owned.");
        }

        public DebugCommandResult DebugGrantAllProperties(int ownerPawnSlot)
        {
            if (!TryPrepareDebug(out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            if (!IsSeated(ownerPawnSlot))
            {
                return DebugCommandResult.Fail($"Player slot {ownerPawnSlot} is not in the game.");
            }

            PlayerEconomyState owner = _economyService.GetPlayerState(ownerPawnSlot);
            string ownerName = DebugPlayerName(ownerPawnSlot);
            int granted = 0;

            for (int i = 0; i < BoardSpaceCount; i++)
            {
                if (!IsPropertySpace(i))
                {
                    continue;
                }

                _economyService.SetPropertyOwner(i, ownerPawnSlot, owner.PlayerId.ToString(), ownerName);
                granted++;
            }

            return DebugCommandResult.Ok($"{ownerName} now owns all {granted} properties.");
        }

        public DebugCommandResult DebugSetPropertyHouses(int spaceIndex, int level)
        {
            if (!TryPrepareDebug(out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            if (!IsPropertySpace(spaceIndex))
            {
                return DebugCommandResult.Fail($"Space {spaceIndex} is not a property.");
            }

            if (!_economyService.IsPropertyOwned(spaceIndex))
            {
                return DebugCommandResult.Fail($"{DescribeSpace(spaceIndex)} has no owner. Use 'own <space> <player>' first.");
            }

            int clamped = PropertyBuildingRules.ClampLevel(level);
            _economyService.SetPropertyHouses(spaceIndex, clamped);
            return DebugCommandResult.Ok($"{DescribeSpace(spaceIndex)} now has {DescribeLevel(clamped)}.");
        }

        public DebugCommandResult DebugBuildHouse(int spaceIndex, int count)
        {
            if (!TryPrepareDebug(out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            if (!IsPropertySpace(spaceIndex))
            {
                return DebugCommandResult.Fail($"Space {spaceIndex} is not a property.");
            }

            PlayerPawnNetworkSync pawn = Registry.GetAtTurnIndex(CurrentTurnIndex);

            if (pawn == null)
            {
                return DebugCommandResult.Fail("The active player has no pawn.");
            }

            int built = 0;
            string message = string.Empty;

            for (int i = 0; i < count; i++)
            {
                if (!BuildingService.TryBuild(spaceIndex, pawn, out message))
                {
                    break;
                }

                built++;
            }

            if (built == 0)
            {
                return DebugCommandResult.Fail(message);
            }

            _turnResolution.SetEconomyMessage(message);
            return DebugCommandResult.Ok($"{message} ({built} build(s))");
        }

        public DebugCommandResult DebugSellHouse(int spaceIndex, int count)
        {
            if (!TryPrepareDebug(out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            if (!IsPropertySpace(spaceIndex))
            {
                return DebugCommandResult.Fail($"Space {spaceIndex} is not a property.");
            }

            PlayerPawnNetworkSync pawn = Registry.GetAtTurnIndex(CurrentTurnIndex);

            if (pawn == null)
            {
                return DebugCommandResult.Fail("The active player has no pawn.");
            }

            int sold = 0;
            string message = string.Empty;

            for (int i = 0; i < count; i++)
            {
                if (!BuildingService.TrySell(spaceIndex, pawn, out message))
                {
                    break;
                }

                sold++;
            }

            if (sold == 0)
            {
                return DebugCommandResult.Fail(message);
            }

            _turnResolution.SetEconomyMessage(message);
            return DebugCommandResult.Ok($"{message} ({sold} sale(s))");
        }

        public DebugCommandResult DebugSetActiveTurn(int pawnSlot)
        {
            if (!TryPrepareDebug(out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            if (!IsSeated(pawnSlot))
            {
                return DebugCommandResult.Fail($"Player slot {pawnSlot} is not in the game.");
            }

            if (IsParticipantEliminated(pawnSlot))
            {
                return DebugCommandResult.Fail($"Player slot {pawnSlot} has been eliminated.");
            }

            ResetTransientTurnState();
            if (turnStateMachine.ParticipantCount == 0)
            {
                turnStateMachine.SetParticipants(Registry.BuildParticipants());
            }
            turnStateMachine.StartGame(pawnSlot);
            SetServerState(turnStateMachine.State);
            TryAutoReleaseFromJailOnServer(pawnSlot);
            return DebugCommandResult.Ok($"Turn forced to {DebugPlayerName(pawnSlot)}.");
        }

        public DebugCommandResult DebugSetPhase(TurnPhase phase)
        {
            if (!TryPrepareDebug(out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            if (phase != TurnPhase.AwaitingRoll && phase != TurnPhase.WaitingForEndTurn)
            {
                return DebugCommandResult.Fail("Only 'awaitingroll' and 'waitingforendturn' can be forced.");
            }

            turnStateMachine.SetState(new TurnState(
                CurrentTurnIndex,
                phase,
                LastDiceRoll,
                ActivePlayerName,
                ActiveClientId,
                true,
                LastDiceFirst,
                LastDiceSecond,
                false));
            SetServerState(turnStateMachine.State);
            return DebugCommandResult.Ok($"Phase forced to {phase}.");
        }

        public DebugCommandResult DebugRoll(int forcedTotal, int forcedSecond = 0)
        {
            if (!TryPrepareDebug(out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            if (isResolvingCard)
            {
                return DebugCommandResult.Fail("A card is resolving.");
            }

            if (HasPendingPayment)
            {
                return DebugCommandResult.Fail("Finish the pending payment first.");
            }

            bool extraRollPending = CurrentPhase == TurnPhase.WaitingForEndTurn && turnStateMachine.State.ExtraRollPending;
            if (extraRollPending && HasPendingPurchase)
            {
                return DebugCommandResult.Fail("Resolve the property purchase first.");
            }

            if (CurrentPhase != TurnPhase.AwaitingRoll && !extraRollPending)
            {
                return DebugCommandResult.Fail("The turn has already rolled. Use 'turn <slot>' or 'phase awaitingroll' first.");
            }

            int dieA = 0;
            int dieB = 0;

            if (forcedSecond > 0)
            {
                if (forcedTotal < 1 || forcedTotal > 6 || forcedSecond < 1 || forcedSecond > 6)
                {
                    return DebugCommandResult.Fail("Both dice values must be between 1 and 6.");
                }

                dieA = forcedTotal;
                dieB = forcedSecond;
            }
            else if (forcedTotal > 0)
            {
                if (forcedTotal < 2 || forcedTotal > 12)
                {
                    return DebugCommandResult.Fail("The dice total must be between 2 and 12.");
                }

                if (forcedTotal <= 7)
                {
                    dieA = 1;
                    dieB = forcedTotal - 1;
                }
                else
                {
                    dieA = forcedTotal - 6;
                    dieB = 6;
                }
            }

            debugForcedDieFirst = dieA;
            debugForcedDieSecond = dieB;
            HandleRollOnServer(turnStateMachine.GetParticipantClientId(CurrentTurnIndex));
            return DebugCommandResult.Ok(dieA > 0 ? $"Rolling {dieA} + {dieB}." : "Rolling.");
        }

        public DebugCommandResult DebugEndTurn()
        {
            if (!TryPrepareDebug(out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            if (isResolvingCard)
            {
                return DebugCommandResult.Fail("A card is resolving.");
            }

            if (HasPendingPayment)
            {
                return DebugCommandResult.Fail("Finish the pending payment first.");
            }

            if (turnStateMachine.State.ExtraRollPending)
            {
                return DebugCommandResult.Fail("Roll the doubles extra roll first.");
            }

            if (CurrentPhase == TurnPhase.InJail)
            {
                turnStateMachine.ConsumeJailTurn(CurrentTurnIndex);
                SyncParticipantNetState(CurrentTurnIndex);
                ParticipantsChanged?.Invoke();
            }

            ResetTransientTurnState();
            AdvanceTurnServer();
            return DebugCommandResult.Ok($"Turn ended. Now: {ActivePlayerName}.");
        }

        public DebugCommandResult DebugResetTurn()
        {
            if (!TryPrepareDebug(out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            ResetTransientTurnState();

            if (IsGameOver)
            {
                gameOverNet.Value = false;
                gameWinnerNameNet.Value = default;
                gameOverMessageNet.Value = default;
                roundNumberNet.Value = 1;
                GameOverChanged?.Invoke();
            }

            if (turnStateMachine.ParticipantCount == 0)
            {
                turnStateMachine.SetParticipants(Registry.BuildParticipants());
            }
            turnStateMachine.ClearSkipTurns();
            for (int i = 0; i < turnStateMachine.ParticipantCount; i++)
            {
                SyncParticipantNetState(turnStateMachine.Participants[i].TurnIndex);
            }

            turnStateMachine.StartGame(0);
            SetServerState(turnStateMachine.State);
            return DebugCommandResult.Ok($"Turn reset to {DebugPlayerName(turnStateMachine.State.TurnIndex)}.");
        }

        public DebugCommandResult DebugResetBoard()
        {
            if (!TryPrepareDebug(out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            propertyOwnershipNet.Clear();
            pendingPurchaseSpaceIndexNet.Value = -1;

            if (boardManager != null)
            {
                for (int i = 0; i < boardManager.SpaceCount; i++)
                {
                    boardManager.SetSpaceOwner(i, string.Empty, -1);
                    boardManager.SetSpaceBuildings(i, 0);
                }
            }

            for (int slot = 0; slot < Registry.Count; slot++)
            {
                _economyService.SetHousesBuiltThisLap(slot, 0);
            }

            EconomyChanged?.Invoke();
            return DebugCommandResult.Ok("Every property is back with the bank, buildings cleared, lap counters reset.");
        }

        public DebugCommandResult DebugDescribeState()
        {
            if (!TryPrepareDebug(out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            string diceLabel = LastDiceFirst > 0
                ? $"{LastDiceFirst} + {LastDiceSecond} = {LastDiceRoll}"
                : LastDiceRoll.ToString();
            string extraRollLabel = ExtraRollPending ? "  Extra roll: yes" : string.Empty;

            var lines = new List<string>
            {
                $"Turn: {DebugPlayerName(CurrentTurnIndex)} (slot {CurrentTurnIndex})  Phase: {CurrentPhase}  Dice: {diceLabel}{extraRollLabel}",
                $"Card resolving: {(isResolvingCard ? "yes" : "no")}  Pending payment: {(HasPendingPayment ? "yes" : "no")}  Queued payments: {queuedPayments.Count}",
                $"Round: {RoundNumber}/{MatchLengthRules.Normalize(RoundLimit)}  Game over: {(IsGameOver ? $"yes (winner: {GameWinnerName})" : "no")}",
                DescribePile("Action", actionCardPileStateNet.Value),
                DescribePile("Event", eventCardPileStateNet.Value),
                "Players:"
            };

            for (int slot = 0; slot < Registry.Count; slot++)
            {
                PlayerPawnNetworkSync pawn = Registry.FindBySlot(slot);
                int space = pawn != null ? pawn.CurrentSpaceIndex : -1;
                string hand = DescribeHandInline(slot);
                int lapLimit = HousesPerLapLimit;
                string lap = lapLimit > 0 ? $"{_economyService.GetHousesBuiltThisLap(slot)}/{lapLimit}" : "unlimited";
                string flags = DescribeParticipantFlags(slot);
                lines.Add($"  #{slot} {DebugPlayerName(slot),-12} {GetPlayerBalance(slot),6}  {DescribeSpace(space),-22} lap builds: {lap}{flags}  hand: {hand}");
            }

            int owned = 0;

            for (int i = 0; i < propertyOwnershipNet.Count; i++)
            {
                if (propertyOwnershipNet[i].OwnerPawnSlot >= 0)
                {
                    owned++;
                }
            }

            lines.Add($"Owned properties: {owned}");
            return DebugCommandResult.OkLines(lines);
        }

        public DebugCommandResult DebugDescribePlayers()
        {
            if (!TryPrepareDebug(out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            var lines = new List<string>();

            for (int slot = 0; slot < Registry.Count; slot++)
            {
                PlayerPawnNetworkSync pawn = Registry.FindBySlot(slot);
                int space = pawn != null ? pawn.CurrentSpaceIndex : -1;
                lines.Add(
                    $"#{slot} {DebugPlayerName(slot),-12} {GetPlayerBalance(slot),6}  {DescribeSpace(space)}" +
                    $"  deeds: {CountOwnedProperties(slot)}  cards: {GetActionCardHandCount(slot)}{DescribeParticipantFlags(slot)}");
            }

            return DebugCommandResult.OkLines(lines);
        }

        public DebugCommandResult DebugDescribeHand(int pawnSlot)
        {
            if (!TryPrepareDebug(out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            if (!IsSeated(pawnSlot))
            {
                return DebugCommandResult.Fail($"Player slot {pawnSlot} is not in the game.");
            }

            IReadOnlyList<ActionCardHandEntry> entries = _actionCardService.GetHandEntries(pawnSlot);
            var lines = new List<string> { $"{DebugPlayerName(pawnSlot)}'s hand ({entries.Count}):" };

            for (int i = 0; i < entries.Count; i++)
            {
                lines.Add(
                    $"  {entries[i].DisplayName} [{entries[i].CardId}] - {entries[i].Description}");
            }

            if (entries.Count == 0)
            {
                lines.Add("  (empty)");
            }

            return DebugCommandResult.OkLines(lines);
        }

        public DebugCommandResult DebugDescribePiles()
        {
            if (!TryPrepareDebug(out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            return DebugCommandResult.Ok(
                DescribePile("Action", actionCardPileStateNet.Value),
                DescribePile("Event", eventCardPileStateNet.Value));
        }

        public DebugCommandResult DebugDescribeBoard()
        {
            if (!TryPrepareDebug(out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            var lines = new List<string>();

            for (int i = 0; i < BoardSpaceCount; i++)
            {
                if (!IsPropertySpace(i))
                {
                    continue;
                }

                BoardSpaceView space = boardManager.GetSpace(i);
                int ownerSlot = _economyService.GetPropertyOwnerPawnSlot(i);
                string owner = ownerSlot >= 0 ? DebugPlayerName(ownerSlot) : "-";
                lines.Add($"[{i,2}] {space.displayName,-16} price {space.price,4}  owner {owner,-12} {DescribeLevel(_economyService.GetPropertyHouses(i))}");
            }

            if (lines.Count == 0)
            {
                lines.Add("The board has no properties.");
            }

            return DebugCommandResult.OkLines(lines);
        }

        public DebugCommandResult DebugForceDebt(int payerSlot, int amount)
        {
            if (!TryPrepareDebug(out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            if (IsGameOver)
            {
                return DebugCommandResult.Fail("The match is over — run 'restart' for a rematch.");
            }

            if (!IsSeated(payerSlot) || amount <= 0)
            {
                return DebugCommandResult.Fail("Usage: debt <amount> [player]");
            }

            QueuePendingPayment(payerSlot, -1, amount, "Debug debt");
            return DebugCommandResult.Ok($"Forced a {amount} debt on {DebugPlayerName(payerSlot)}.");
        }

        public DebugCommandResult DebugSellProperty(int spaceIndex)
        {
            if (!TryPrepareDebug(out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            if (boardManager == null || spaceIndex < 0 || spaceIndex >= boardManager.SpaceCount)
            {
                return DebugCommandResult.Fail("That space does not exist.");
            }

            int ownerSlot = _economyService.GetPropertyOwnerPawnSlot(spaceIndex);
            if (ownerSlot < 0)
            {
                return DebugCommandResult.Fail("That property has no owner.");
            }

            BoardSpaceView space = boardManager.GetSpace(spaceIndex);
            string spaceName = space != null ? space.displayName : $"Space {spaceIndex}";

            return SellPropertyOnServer(ownerSlot, spaceIndex)
                ? DebugCommandResult.Ok($"{DebugPlayerName(ownerSlot)} sold {spaceName} for {PropertyBuildingRules.PropertySellRefund(space != null ? space.price : 0)}.")
                : DebugCommandResult.Fail($"{spaceName} could not be sold.");
        }

        public DebugCommandResult DebugBankruptPlayer(int slotIndex)
        {
            if (!TryPrepareDebug(out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            if (!IsSeated(slotIndex))
            {
                return DebugCommandResult.Fail("Unknown player.");
            }

            if (turnStateMachine.IsParticipantEliminated(slotIndex))
            {
                return DebugCommandResult.Fail($"{DebugPlayerName(slotIndex)} is already out of the match.");
            }

            BankruptPlayerOnServer(slotIndex, "debug command");
            return DebugCommandResult.Ok($"{DebugPlayerName(slotIndex)} went bankrupt.");
        }

        public DebugCommandResult DebugSetRoundLimit(int limit)
        {
            if (!TryPrepareDebug(out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            int normalized = MatchLengthRules.Normalize(limit);
            roundLimitNet.Value = normalized;

            return DebugCommandResult.Ok(normalized > MatchLengthRules.Unlimited
                ? $"Round limit set to {normalized}."
                : "Round limit disabled.");
        }

        public DebugCommandResult DebugForceEndGame()
        {
            if (!TryPrepareDebug(out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            if (IsGameOver)
            {
                return DebugCommandResult.Fail("The match is already over.");
            }

            TurnParticipant best = FindHighestNetWorthParticipant();
            string winnerName = best != null ? best.DisplayName : "Nobody";
            EndGameServer(winnerName, "Debug: match ended on demand.");
            return DebugCommandResult.Ok($"Match ended. Winner: {winnerName}.");
        }

        public DebugCommandResult DebugRestartMatch()
        {
            if (!TryPrepareDebug(out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            if (!IsGameOver)
            {
                return DebugCommandResult.Fail("The match is still running — use 'forceend' first.");
            }

            ResetMatchForRetryServer();
            return DebugCommandResult.Ok("Rematch started.");
        }

        private bool TryPrepareDebug(out string error)
        {
            if (!IsServer)
            {
                error = "Debug commands only run on the host.";
                return false;
            }

            if (!IsInitialized || Registry.Count == 0)
            {
                error = "The game has not started yet.";
                return false;
            }

            error = null;
            return true;
        }

        private bool IsSeated(int pawnSlot)
        {
            return pawnSlot >= 0 && pawnSlot < Registry.Count && Registry.FindBySlot(pawnSlot) != null;
        }

        private int CountOwnedProperties(int pawnSlot)
        {
            int count = 0;

            for (int i = 0; i < propertyOwnershipNet.Count; i++)
            {
                if (propertyOwnershipNet[i].OwnerPawnSlot == pawnSlot)
                {
                    count++;
                }
            }

            return count;
        }

        private bool IsPropertySpace(int spaceIndex)
        {
            if (boardManager == null || spaceIndex < 0 || spaceIndex >= boardManager.SpaceCount)
            {
                return false;
            }

            BoardSpaceView space = boardManager.GetSpace(spaceIndex);
            return space != null && space.type == BoardSpaceType.Property;
        }

        private string DescribeSpace(int spaceIndex)
        {
            if (spaceIndex < 0)
            {
                return "(unknown)";
            }

            string name = GetBoardSpaceName(spaceIndex);
            return $"{spaceIndex} ({name})";
        }

        private static string DescribeLevel(int level)
        {
            if (PropertyBuildingRules.IsHotel(level))
            {
                return "hotel";
            }

            return level > 0 ? $"{level} houses" : "-";
        }

        private string DescribeHandInline(int pawnSlot)
        {
            IReadOnlyList<ActionCardHandEntry> entries = _actionCardService.GetHandEntries(pawnSlot);

            if (entries.Count == 0)
            {
                return "-";
            }

            var builder = new StringBuilder();

            for (int i = 0; i < entries.Count; i++)
            {
                if (i > 0)
                {
                    builder.Append(", ");
                }

                builder.Append(entries[i].ShortLabel.ToString().Replace('\n', ' '));
            }

            return builder.ToString();
        }

        private static string DescribePile(string label, CardPileState state)
        {
            string top = state.TopDiscardDisplayName.ToString();
            string topLabel = string.IsNullOrEmpty(top) ? "empty" : top;
            return $"{label} deck: {state.DrawPileCount} draw / {state.DiscardPileCount} discard, top discard: {topLabel}";
        }

        private string DescribeParticipantFlags(int pawnSlot)
        {
            string flags = string.Empty;
            int jailTurns = turnStateMachine.GetJailTurnsRemaining(pawnSlot);
            int skipTurns = turnStateMachine.GetSkipTurnsRemaining(pawnSlot);

            if (jailTurns > 0)
            {
                flags += $"  jail: {jailTurns}";
            }

            if (skipTurns > 0)
            {
                flags += $"  skip: {skipTurns}";
            }

            return flags;
        }

        private static string DescribeCard(ActionCardInstance card)
        {
            return card != null && card.Definition != null
                ? card.Definition.DisplayName
                : "a card";
        }

        private string DebugPlayerName(int pawnSlot)
        {
            PlayerPawnNetworkSync pawn = Registry.FindBySlot(pawnSlot);

            if (pawn != null && !string.IsNullOrWhiteSpace(pawn.DisplayName))
            {
                return pawn.DisplayName;
            }

            if (_economyService != null)
            {
                string stored = _economyService.GetPlayerState(pawnSlot).DisplayName.ToString();

                if (!string.IsNullOrWhiteSpace(stored))
                {
                    return stored;
                }
            }

            return $"Player {pawnSlot + 1}";
        }

        private void ResetTransientTurnState()
        {
            pendingPurchaseSpaceIndexNet.Value = -1;
            pendingCardMoves.Clear();
            pendingCardSwaps.Clear();
            queuedPayments.Clear();
            pendingPaymentNet.Value = default;
            ClearActiveTradeServer();
            ClearActiveAuctionServer();
            debugForcedDieFirst = 0;
            debugForcedDieSecond = 0;
            debugForcedCardDie = 0;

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

            if (debugLandCoroutine != null)
            {
                StopCoroutine(debugLandCoroutine);
                debugLandCoroutine = null;
            }

            if (isResolvingCard || cardResolutionNet.Value)
            {
                EndCardResolution();
            }
        }
    }
}
