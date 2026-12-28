using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using EconomyGame.Board;
using EconomyGame.Bots;
using EconomyGame.Cards;
using UnityEngine;
using Random = UnityEngine.Random;

namespace EconomyGame.Multiplayer.Gameplay
{
    public sealed partial class MultiplayerGameSessionController
    {
        private const int MaxBotExtrasPerTurn = 15;

        [Header("Bots")]
        [SerializeField] private float botMinDelay = 0.8f;
        [SerializeField] private float botMaxDelay = 1.6f;
        [SerializeField] private float botTradeAnswerSeconds = 20f;
        [SerializeField, Range(0f, 1f)] private float botTradeChancePerTurn = 0.4f;

        private readonly BotBrain botBrain = new BotBrain();
        private Coroutine botCoroutine;
        private int botTurnIndex = -1;
        private int botTurnRound = -1;
        private int botExtrasThisTurn;
        private bool botMayTradeThisTurn;
        private float botTradeDeadline;

        private void StartBots()
        {
            if (IsServer && botCoroutine == null)
            {
                botCoroutine = StartCoroutine(BotRoutine());
            }
        }

        private void StopBots()
        {
            if (botCoroutine != null)
            {
                StopCoroutine(botCoroutine);
                botCoroutine = null;
            }
        }

        private IEnumerator BotRoutine()
        {
            while (true)
            {
                yield return new WaitForSeconds(Random.Range(botMinDelay, botMaxDelay));

                if (!IsInitialized || IsGameOver || isEndingGame || isResolvingCard)
                {
                    continue;
                }

                try
                {
                    MakeNextBotMove();
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                }
            }
        }

        private void MakeNextBotMove()
        {
            if (HasPendingPayment)
            {
                PendingPaymentState payment = PendingPayment;

                if (IsActiveBot(payment.PayerPawnSlot))
                {
                    BotView view = BuildBotView(payment.PayerPawnSlot);
                    ExecuteBotAction(payment.PayerPawnSlot, botBrain.DecidePayment(view, payment.Amount));
                }
            }
            else if (HasActiveAuction)
            {
                MakeBotAuctionMove(ActiveAuction);
            }
            else if (HasActiveTradeOffer)
            {
                MakeBotTradeMove(ActiveTradeOffer);
            }
            else if (IsActiveBot(CurrentTurnIndex) && IsWaitingForTurnAction())
            {
                BeginBotTurnIfNew();
                ExecuteBotAction(CurrentTurnIndex, botBrain.DecideTurn(BuildBotView(CurrentTurnIndex)));
            }
        }

        private void MakeBotAuctionMove(AuctionState auction)
        {
            if (auction.IsPaused)
            {
                return;
            }

            List<int> bidders = turnStateMachine.Participants
                .Select(participant => participant.TurnIndex)
                .Where(slot => IsActiveBot(slot) && slot != auction.HighestBidderPawnSlot && !auction.HasPassed(slot))
                .ToList();

            if (bidders.Count == 0)
            {
                return;
            }

            int bidder = bidders[Random.Range(0, bidders.Count)];
            int bid = botBrain.DecideBidOrZeroToPass(BuildBotView(bidder), auction.SpaceIndex, auction.GetMinimumNextBid());

            if (bid <= 0 || !TryPlaceBidOnServer(bidder, bid, out _))
            {
                TryPassAuctionOnServer(bidder, out _);
            }
        }

        private void MakeBotTradeMove(TradeOfferState offer)
        {
            if (IsActiveBot(offer.RecipientPawnSlot))
            {
                bool accept = botBrain.AcceptsTrade(BuildBotView(offer.RecipientPawnSlot), ToDraft(offer));
                TryRespondToTradeOnServer(offer.RecipientPawnSlot, offer.OfferId, accept, out _);
            }
            else if (IsActiveBot(offer.InitiatorPawnSlot) && Time.time >= botTradeDeadline)
            {
                TryCancelTradeOnServer(offer.InitiatorPawnSlot, offer.OfferId, out _);
            }
        }

        private void ExecuteBotAction(int slot, BotAction action)
        {
            ulong clientId = turnStateMachine.GetParticipantClientId(slot);

            switch (action.Type)
            {
                case BotActionType.Roll:
                    HandleRollOnServer(clientId);
                    break;

                case BotActionType.EndTurn:
                    HandleEndTurnOnServer(clientId);
                    break;

                case BotActionType.PayBail:
                    HandlePayBailOnServer(clientId);
                    break;

                case BotActionType.Buy:
                    HandleBuyPropertyOnServer(clientId);
                    break;

                case BotActionType.Auction:
                    TryStartAuctionOnServer(slot, out _);
                    break;

                case BotActionType.Build:
                    botExtrasThisTurn++;
                    HandleBuildHouseOnServer(clientId, action.SpaceIndex);
                    break;

                case BotActionType.PlayCard:
                    botExtrasThisTurn++;
                    HandlePlayActionCardServer(slot, action.CardInstanceId, new ActionCardParameters(action.TargetSlot, 0));
                    break;

                case BotActionType.ProposeTrade:
                    botMayTradeThisTurn = false;
                    botTradeDeadline = Time.time + botTradeAnswerSeconds;
                    ProposeBotTrade(action.Trade);
                    break;

                case BotActionType.Pay:
                    HandlePayPendingPaymentServer(clientId);
                    break;

                case BotActionType.SellHouse:
                    HandleSellHouseOnServer(clientId, action.SpaceIndex);
                    break;

                case BotActionType.SellProperty:
                    HandleSellPropertyOnServer(clientId, action.SpaceIndex);
                    break;
            }
        }

        private void ProposeBotTrade(TradeOfferDraft trade)
        {
            TryProposeTradeOnServer(
                trade.InitiatorSlot,
                trade.RecipientSlot,
                trade.InitiatorCash,
                trade.RecipientCash,
                trade.InitiatorSpaces,
                trade.RecipientSpaces,
                trade.InitiatorCardIds,
                trade.RecipientCardIds,
                out _);
        }

        private void BeginBotTurnIfNew()
        {
            if (botTurnIndex == CurrentTurnIndex && botTurnRound == RoundNumber)
            {
                return;
            }

            botTurnIndex = CurrentTurnIndex;
            botTurnRound = RoundNumber;
            botExtrasThisTurn = 0;
            botMayTradeThisTurn = Random.value < botTradeChancePerTurn;
        }

        private bool IsWaitingForTurnAction()
        {
            return CurrentPhase == TurnPhase.AwaitingRoll ||
                   CurrentPhase == TurnPhase.WaitingForEndTurn ||
                   CurrentPhase == TurnPhase.InJail;
        }

        private bool IsActiveBot(int slot)
        {
            TurnParticipant participant = turnStateMachine.GetParticipant(slot);
            return participant != null && !participant.IsEliminated && BotRoster.IsBot(participant.ClientId);
        }

        private TradeOfferDraft ToDraft(TradeOfferState offer)
        {
            var initiatorSpaces = new List<int>();
            var recipientSpaces = new List<int>();
            var initiatorCards = new List<int>();
            var recipientCards = new List<int>();
            offer.GetInitiatorSpaceIndices(boardManager.SpaceCount, initiatorSpaces);
            offer.GetRecipientSpaceIndices(boardManager.SpaceCount, recipientSpaces);
            offer.GetInitiatorCardIds(initiatorCards);
            offer.GetRecipientCardIds(recipientCards);

            return new TradeOfferDraft(
                offer.InitiatorPawnSlot,
                offer.RecipientPawnSlot,
                offer.InitiatorCash,
                offer.RecipientCash,
                initiatorSpaces,
                recipientSpaces,
                initiatorCards,
                recipientCards);
        }

        private BotView BuildBotView(int slot)
        {
            return new BotView
            {
                Me = slot,
                Phase = CurrentPhase,
                HasExtraRoll = turnStateMachine.State.ExtraRollPending,
                PendingPurchaseIndex = pendingPurchaseSpaceIndexNet.Value,
                BailCost = JailBailCost,
                PassStartReward = PassStartReward,
                BuildsLeft = HousesPerLapLimit > 0
                    ? HousesPerLapLimit - _economyService.GetHousesBuiltThisLap(slot)
                    : int.MaxValue,
                MayDoExtras = botExtrasThisTurn < MaxBotExtrasPerTurn,
                MayTrade = botMayTradeThisTurn,
                Spaces = Enumerable.Range(0, boardManager.SpaceCount).Select(BuildBotSpace).ToList(),
                ActivePlayers = turnStateMachine.Participants
                    .Where(participant => !participant.IsEliminated)
                    .Select(participant => BuildBotPlayer(participant.TurnIndex))
                    .ToList(),
                Hand = _actionCardService.GetHandEntries(slot)
                    .Select(entry => new BotCard(entry.InstanceId, entry.CardId.ToString()))
                    .ToList()
            };
        }

        private BotSpace BuildBotSpace(int index)
        {
            BoardSpaceView space = boardManager.GetSpace(index);

            return new BotSpace
            {
                Index = index,
                Type = space.type,
                Group = space.colorGroup,
                Price = space.price,
                HouseCost = space.houseCost,
                BaseRent = space.baseRent,
                RentTable = space.rentTable,
                Owner = _economyService.GetPropertyOwnerPawnSlot(index),
                Houses = _economyService.GetPropertyHouses(index)
            };
        }

        private BotPlayer BuildBotPlayer(int slot)
        {
            PlayerPawnNetworkSync pawn = Registry.FindBySlot(slot);

            return new BotPlayer
            {
                Slot = slot,
                Cash = _economyService.GetBalance(slot),
                Position = pawn != null ? pawn.CurrentSpaceIndex : 0,
                InJail = turnStateMachine.GetJailTurnsRemaining(slot) > 0
            };
        }
    }
}
