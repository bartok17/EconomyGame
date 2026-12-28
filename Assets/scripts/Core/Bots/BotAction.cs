using EconomyGame.Multiplayer.Gameplay;

namespace EconomyGame.Bots
{
    public enum BotActionType
    {
        Roll,
        EndTurn,
        PayBail,
        Buy,
        Auction,
        Build,
        PlayCard,
        ProposeTrade,
        Pay,
        SellHouse,
        SellProperty
    }

    public readonly struct BotAction
    {
        private BotAction(BotActionType type, int spaceIndex, int cardInstanceId, int targetSlot, TradeOfferDraft trade)
        {
            Type = type;
            SpaceIndex = spaceIndex;
            CardInstanceId = cardInstanceId;
            TargetSlot = targetSlot;
            Trade = trade;
        }

        public BotActionType Type { get; }
        public int SpaceIndex { get; }
        public int CardInstanceId { get; }
        public int TargetSlot { get; }
        public TradeOfferDraft Trade { get; }

        public static BotAction Do(BotActionType type, int spaceIndex = -1)
        {
            return new BotAction(type, spaceIndex, -1, -1, default);
        }

        public static BotAction Play(int cardInstanceId, int targetSlot)
        {
            return new BotAction(BotActionType.PlayCard, -1, cardInstanceId, targetSlot, default);
        }

        public static BotAction Propose(TradeOfferDraft trade)
        {
            return new BotAction(BotActionType.ProposeTrade, -1, -1, trade.RecipientSlot, trade);
        }
    }
}
