using System;
using System.Collections.Generic;
using System.Linq;
using EconomyGame.Board;
using EconomyGame.Cards.Definitions;
using EconomyGame.Multiplayer.Gameplay;

namespace EconomyGame.Bots
{
    public sealed class BotBrain
    {
        private const double CompletesMySetMultiplier = 2.0;
        private const double BlocksOpponentSetMultiplier = 1.45;
        private const double ExtendsMySetMultiplier = 1.35;
        private const double PlainPropertyMultiplier = 1.1;

        private const double FullSetTradeMultiplier = 2.4;
        private const double AlmostFullSetTradeMultiplier = 1.25;
        private const int GivenCardValue = 200;
        private const int ReceivedCardValue = 40;
        private const int MinTradeGain = 40;
        private const double MinShareOfPartnerGain = 0.5;

        private const int MinCashReserve = 60;
        private const int MaxCashReserve = 600;
        private const double CashReserveLandings = 2.2;
        private const int MinCashAfterTrade = 100;
        private const int MinCashAfterBid = 30;
        private const int MinCashAfterBail = 100;

        private const int NearlyFullHandCount = 4;
        private const double MinCardGain = 45;
        private const double FreePropertyLandingGain = 40;
        private const double OpponentLossShare = 0.4;

        private const double ValueNoise = 0.15;
        private const double ForgetChance = 0.05;

        private readonly Random random;

        public BotBrain(Random random = null)
        {
            this.random = random ?? new Random();
        }

        public BotAction DecideTurn(BotView view)
        {
            if (view.Phase == TurnPhase.InJail)
            {
                return BotAction.Do(ShouldPayBail(view) ? BotActionType.PayBail : BotActionType.EndTurn);
            }

            bool hasRolled = view.Phase == TurnPhase.WaitingForEndTurn;

            if (view.PendingPurchaseIndex >= 0)
            {
                bool mustBuyOrAuction = hasRolled;

                if (ShouldBuy(view, view.SpaceAt(view.PendingPurchaseIndex)))
                {
                    return BotAction.Do(BotActionType.Buy, view.PendingPurchaseIndex);
                }

                if (mustBuyOrAuction)
                {
                    return BotAction.Do(BotActionType.Auction, view.PendingPurchaseIndex);
                }
            }

            if (view.MayDoExtras)
            {
                if (!Forgets() && TryPickCard(view, out BotAction card))
                {
                    return card;
                }

                if (view.MayTrade && TryPickTrade(view, out TradeOfferDraft trade))
                {
                    return BotAction.Propose(trade);
                }

                if (!Forgets() && TryPickBuild(view, out int spaceIndex))
                {
                    return BotAction.Do(BotActionType.Build, spaceIndex);
                }
            }

            return BotAction.Do(hasRolled && !view.HasExtraRoll ? BotActionType.EndTurn : BotActionType.Roll);
        }

        public BotAction DecidePayment(BotView view, int amount)
        {
            if (view.Self.Cash >= amount)
            {
                return BotAction.Do(BotActionType.Pay);
            }

            List<BotSpace> mine = view.Properties.Where(space => space.Owner == view.Me).ToList();

            BotSpace cheapestOutsideSets = mine
                .Where(space => !view.OwnsGroup(view.Me, space.Group))
                .OrderBy(space => space.Price)
                .FirstOrDefault();

            if (cheapestOutsideSets != null)
            {
                return BotAction.Do(BotActionType.SellProperty, cheapestOutsideSets.Index);
            }

            BotSpace leastProfitableHouse = mine
                .Where(space => space.Houses > 0 && space.Houses == view.InGroup(space.Group).Max(other => other.Houses))
                .OrderBy(space => (double)(view.RentOf(space) - view.RentOf(space, space.Houses - 1)) / space.HouseCost)
                .FirstOrDefault();

            if (leastProfitableHouse != null)
            {
                return BotAction.Do(BotActionType.SellHouse, leastProfitableHouse.Index);
            }

            BotSpace cheapest = mine.OrderBy(space => space.Price).FirstOrDefault();
            return cheapest != null
                ? BotAction.Do(BotActionType.SellProperty, cheapest.Index)
                : BotAction.Do(BotActionType.Pay);
        }

        public int DecideBidOrZeroToPass(BotView view, int spaceIndex, int minimumBid)
        {
            BotSpace space = view.SpaceAt(spaceIndex);
            int limit = (int)Math.Min(Worth(view, space) * Noise(), view.Self.Cash - MinCashAfterBid);

            if (minimumBid > limit)
            {
                return 0;
            }

            int raise = random.Next(0, Math.Max(1, space.Price / 5));
            return Math.Min(limit, minimumBid + raise);
        }

        public bool AcceptsTrade(BotView view, TradeOfferDraft offer)
        {
            double myGain = TradeGain(view, offer, offer.RecipientSlot) * Noise();
            double partnerGain = TradeGain(view, offer, offer.InitiatorSlot);

            return myGain > 0 && myGain >= partnerGain * MinShareOfPartnerGain;
        }

        private bool ShouldPayBail(BotView view)
        {
            bool manyFreeProperties = view.Properties.Count(space => space.Owner < 0) > 4;
            bool boardIsSafe = AverageRentToPay(view) < 30;
            return (manyFreeProperties || boardIsSafe) && view.Self.Cash >= view.BailCost + MinCashAfterBail;
        }

        private bool ShouldBuy(BotView view, BotSpace space)
        {
            int cashLeft = view.Self.Cash - space.Price;
            return cashLeft >= Math.Min(MinCashReserve, CashReserve(view) / 2) && Worth(view, space) * Noise() >= space.Price;
        }

        private static double Worth(BotView view, BotSpace space)
        {
            List<BotSpace> others = view.InGroup(space.Group).Where(other => other != space).ToList();
            int mine = others.Count(other => other.Owner == view.Me);
            bool opponentsHoldSome = others.Any(other => other.Owner >= 0 && other.Owner != view.Me);
            bool oneOpponentHoldsRest = opponentsHoldSome && others.All(other => other.Owner == others[0].Owner);

            double factor = mine == others.Count ? CompletesMySetMultiplier
                : oneOpponentHoldsRest ? BlocksOpponentSetMultiplier
                : mine > 0 && !opponentsHoldSome ? ExtendsMySetMultiplier
                : PlainPropertyMultiplier;

            return space.Price * factor;
        }

        private static double AverageRentToPay(BotView view)
        {
            return view.Properties
                .Where(space => space.Owner >= 0 && space.Owner != view.Me)
                .Sum(space => (double)view.RentOf(space)) / view.Spaces.Count;
        }

        private static int CashReserve(BotView view)
        {
            return (int)Math.Min(MaxCashReserve, MinCashReserve + CashReserveLandings * AverageRentToPay(view));
        }

        private static bool TryPickBuild(BotView view, out int spaceIndex)
        {
            spaceIndex = -1;

            if (view.BuildsLeft <= 0)
            {
                return false;
            }

            int cash = view.Self.Cash;
            int spendable = cash - CashReserve(view);

            BotSpace best = view.Properties
                .Where(space => space.Owner == view.Me && space.HouseCost <= spendable)
                .Where(space => PropertyBuildingRules.CheckBuild(
                    space.Houses,
                    view.InGroup(space.Group).Min(other => other.Houses),
                    view.OwnsGroup(view.Me, space.Group),
                    space.HouseCost,
                    cash,
                    housesBuiltThisLap: 0,
                    housesPerLap: 0).Allowed)
                .OrderByDescending(space =>
                    (double)(view.RentOf(space, space.Houses + 1) - view.RentOf(space)) / space.HouseCost)
                .FirstOrDefault();

            spaceIndex = best?.Index ?? -1;
            return best != null;
        }

        private static bool TryPickCard(BotView view, out BotAction action)
        {
            action = default;

            if (!view.Opponents.Any())
            {
                return false;
            }

            bool handIsNearlyFull = view.Hand.Count >= NearlyFullHandCount;
            double neededGain = handIsNearlyFull ? 0 : MinCardGain;
            BotPlayer strongest = view.Opponents.OrderByDescending(view.NetWorth).First();
            BotPlayer richest = view.Opponents.OrderByDescending(player => player.Cash).First();

            foreach (BotCard card in view.Hand)
            {
                BotPlayer target = card.CardId switch
                {
                    WindfallActionCard.Id => view.Self,
                    TutoringActionCard.Id => richest,
                    TruancyActionCard.Id => strongest,
                    SprinterActionCard.Id => BestMoveTarget(view, 1, neededGain),
                    IndexActionCard.Id => BestMoveTarget(view, -1, neededGain),
                    SwapActionCard.Id => BestSwapTarget(view, neededGain),
                    _ => null
                };

                if (target != null)
                {
                    action = BotAction.Play(card.InstanceId, target.Slot);
                    return true;
                }
            }

            return false;
        }

        private static BotPlayer BestMoveTarget(BotView view, int direction, double neededGain)
        {
            return BestTarget(
                view.ActivePlayers.Where(player => !player.InJail),
                player => Enumerable.Range(1, 6).Average(die => MoveGain(view, player, die * direction)),
                neededGain);
        }

        private static BotPlayer BestSwapTarget(BotView view, double neededGain)
        {
            BotPlayer self = view.Self;

            if (self.InJail)
            {
                return null;
            }

            double startRewardPerSpace = (double)view.PassStartReward / view.Spaces.Count;

            return BestTarget(
                view.Opponents.Where(player => !player.InJail),
                player => (player.Position - self.Position) * startRewardPerSpace,
                neededGain);
        }

        private static BotPlayer BestTarget(IEnumerable<BotPlayer> players, Func<BotPlayer, double> gain, double neededGain)
        {
            return players
                .Select(player => (Player: player, Gain: gain(player)))
                .Where(option => option.Gain > neededGain)
                .OrderByDescending(option => option.Gain)
                .Select(option => option.Player)
                .FirstOrDefault();
        }

        private static double MoveGain(BotView view, BotPlayer player, int spaces)
        {
            int target = player.Position + spaces;
            BotSpace space = view.SpaceAt(target);
            bool isMe = player.Slot == view.Me;

            double playerGain = target >= view.Spaces.Count ? view.PassStartReward : 0;
            double rentForMe = 0;

            if (space.IsProperty && space.Owner >= 0 && space.Owner != player.Slot)
            {
                int rent = view.RentOf(space);
                playerGain -= rent;
                rentForMe = space.Owner == view.Me ? rent : 0;
            }
            else if (space.Type == BoardSpaceType.Tax)
            {
                playerGain -= space.Price;
            }
            else if (space.Type == BoardSpaceType.GoToJail)
            {
                playerGain -= view.BailCost;
            }
            else if (space.IsProperty && space.Owner < 0 && isMe)
            {
                playerGain += FreePropertyLandingGain;
            }

            return isMe ? playerGain : rentForMe - playerGain * OpponentLossShare;
        }

        private static bool TryPickTrade(BotView view, out TradeOfferDraft best)
        {
            best = default;
            double bestGain = 0;
            List<BotSpace> tradeable = view.Properties
                .Where(space => space.Owner >= 0 && view.InGroup(space.Group).All(other => other.Houses == 0))
                .ToList();
            List<BotSpace> mine = tradeable.Where(space => space.Owner == view.Me).ToList();

            foreach (BotPlayer partner in view.Opponents)
            {
                foreach (BotSpace wanted in tradeable.Where(space => space.Owner == partner.Slot))
                {
                    foreach (BotSpace givenOrNone in mine.Append(null))
                    {
                        TradeOfferDraft swap = CreateOffer(view.Me, partner.Slot, givenOrNone, wanted, cashFromMe: 0);
                        double myGain = TradeGain(view, swap, view.Me);
                        double partnerGain = TradeGain(view, swap, partner.Slot);
                        int evenSplitCash = (int)Math.Round((myGain - partnerGain) / 2);
                        double gainEach = (myGain + partnerGain) / 2;

                        bool affordable = view.Self.Cash - evenSplitCash >= MinCashAfterTrade
                            && partner.Cash + evenSplitCash >= MinCashAfterTrade;

                        if (affordable && gainEach >= MinTradeGain && gainEach > bestGain)
                        {
                            bestGain = gainEach;
                            best = CreateOffer(view.Me, partner.Slot, givenOrNone, wanted, evenSplitCash);
                        }
                    }
                }
            }

            return bestGain > 0;
        }

        private static TradeOfferDraft CreateOffer(int me, int partner, BotSpace givenOrNone, BotSpace wanted, int cashFromMe)
        {
            return new TradeOfferDraft(
                me,
                partner,
                Math.Max(0, cashFromMe),
                Math.Max(0, -cashFromMe),
                givenOrNone != null ? new[] { givenOrNone.Index } : Array.Empty<int>(),
                new[] { wanted.Index },
                Array.Empty<int>(),
                Array.Empty<int>());
        }

        private static double TradeGain(BotView view, TradeOfferDraft offer, int slot)
        {
            bool isInitiator = slot == offer.InitiatorSlot;
            int cashGain = isInitiator
                ? offer.RecipientCash - offer.InitiatorCash
                : offer.InitiatorCash - offer.RecipientCash;
            int cardsGiven = isInitiator ? offer.InitiatorCardIds.Count : offer.RecipientCardIds.Count;
            int cardsReceived = isInitiator ? offer.RecipientCardIds.Count : offer.InitiatorCardIds.Count;

            int OwnerAfter(BotSpace space)
            {
                return offer.InitiatorSpaces.Contains(space.Index) ? offer.RecipientSlot
                    : offer.RecipientSpaces.Contains(space.Index) ? offer.InitiatorSlot
                    : space.Owner;
            }

            return cashGain
                + cardsReceived * ReceivedCardValue
                - cardsGiven * GivenCardValue
                + HoldingsValue(view, slot, OwnerAfter)
                - HoldingsValue(view, slot, space => space.Owner);
        }

        private static double HoldingsValue(BotView view, int slot, Func<BotSpace, int> ownerOf)
        {
            double total = 0;

            foreach (IGrouping<int, BotSpace> group in view.Properties.GroupBy(space => space.Group))
            {
                int size = group.Count();
                int owned = group.Count(space => ownerOf(space) == slot);
                int price = group.Where(space => ownerOf(space) == slot).Sum(space => space.Price);

                total += price * (owned == size ? FullSetTradeMultiplier
                    : owned == size - 1 ? AlmostFullSetTradeMultiplier
                    : 1.0);
            }

            return total;
        }

        private double Noise()
        {
            return 1 + (random.NextDouble() * 2 - 1) * ValueNoise;
        }

        private bool Forgets()
        {
            return random.NextDouble() < ForgetChance;
        }
    }
}
