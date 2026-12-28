using System.Collections.Generic;
using System.Linq;
using EconomyGame.Board;
using EconomyGame.Cards;
using EconomyGame.Multiplayer.Gameplay;

namespace EconomyGame.Bots
{
    public sealed class BotSpace
    {
        public int Index { get; set; }
        public BoardSpaceType Type { get; set; }
        public int Group { get; set; }
        public int Price { get; set; }
        public int HouseCost { get; set; }
        public int BaseRent { get; set; }
        public IReadOnlyList<int> RentTable { get; set; }
        public int Owner { get; set; } = -1;
        public int Houses { get; set; }

        public bool IsProperty => Type == BoardSpaceType.Property;
    }

    public sealed class BotPlayer
    {
        public int Slot { get; set; }
        public int Cash { get; set; }
        public int Position { get; set; }
        public bool InJail { get; set; }
    }

    public readonly struct BotCard
    {
        public BotCard(int instanceId, string cardId)
        {
            InstanceId = instanceId;
            CardId = cardId;
        }

        public int InstanceId { get; }
        public string CardId { get; }
    }

    public sealed class BotView
    {
        public int Me { get; set; }
        public TurnPhase Phase { get; set; }
        public bool HasExtraRoll { get; set; }
        public int PendingPurchaseIndex { get; set; } = -1;
        public int BailCost { get; set; }
        public int PassStartReward { get; set; }
        public int BuildsLeft { get; set; }
        public bool MayDoExtras { get; set; } = true;
        public bool MayTrade { get; set; }
        public IReadOnlyList<BotSpace> Spaces { get; set; }
        public IReadOnlyList<BotPlayer> ActivePlayers { get; set; }
        public IReadOnlyList<BotCard> Hand { get; set; }

        public BotPlayer Self => ActivePlayers.First(player => player.Slot == Me);
        public IEnumerable<BotPlayer> Opponents => ActivePlayers.Where(player => player.Slot != Me);
        public IEnumerable<BotSpace> Properties => Spaces.Where(space => space.IsProperty);

        public BotSpace SpaceAt(int index)
        {
            int count = Spaces.Count;
            return Spaces[((index % count) + count) % count];
        }

        public IEnumerable<BotSpace> InGroup(int group)
        {
            return Properties.Where(space => space.Group == group);
        }

        public bool OwnsGroup(int slot, int group)
        {
            return InGroup(group).All(space => space.Owner == slot);
        }

        public int RentOf(BotSpace space)
        {
            return RentOf(space, space.Houses);
        }

        public int RentOf(BotSpace space, int houses)
        {
            bool fullSet = houses == 0 && space.Owner >= 0 && OwnsGroup(space.Owner, space.Group);
            return PropertyBuildingRules.CalculateRent(space.BaseRent, houses, null, space.RentTable, fullSet);
        }

        public int NetWorth(BotPlayer player)
        {
            return player.Cash + Properties
                .Where(space => space.Owner == player.Slot)
                .Sum(space => space.Price + space.Houses * space.HouseCost);
        }
    }
}
