using System.Collections.Generic;
using EconomyGame.Board;

namespace EconomyGame.Multiplayer.Gameplay
{
    /// <summary>All player-facing tile copy, kept in one place so a theme pass can rewrite it safely.</summary>
    public static class TileDetailsContent
    {
        public static string GetTypeLabel(BoardSpaceType type)
        {
            return type switch
            {
                BoardSpaceType.Start => "Start",
                BoardSpaceType.Property => "Property",
                BoardSpaceType.ActionCard => "Action Card",
                BoardSpaceType.EventCard => "Event Card",
                BoardSpaceType.Tax => "Tax",
                BoardSpaceType.Parking => "Parking",
                BoardSpaceType.Jail => "Jail",
                BoardSpaceType.GoToJail => "Go To Jail",
                BoardSpaceType.Special => "Special",
                _ => type.ToString()
            };
        }

        public static string GetFallbackDescription()
        {
            return "No description for this place yet.";
        }

        public static void AddFacts(
            List<string> facts,
            BoardSpaceView space,
            int passStartReward,
            int jailPenaltyTurns,
            int jailBailCost)
        {
            if (space == null)
            {
                return;
            }

            switch (space.type)
            {
                case BoardSpaceType.Start:
                    facts.Add($"Collect {passStartReward} when you pass Start.");
                    facts.Add("Passing Start also draws an Action Card and resets your building limit.");
                    break;

                case BoardSpaceType.Tax:
                    facts.Add($"Pay {space.price} to the bank when you land here.");
                    facts.Add("If you cannot pay, sell assets to raise the money.");
                    break;

                case BoardSpaceType.ActionCard:
                    facts.Add("Draw an Action Card and add it to your hand.");
                    facts.Add("Active cards can be played before rolling or before ending your turn.");
                    break;

                case BoardSpaceType.EventCard:
                    facts.Add("Draw an Event Card and resolve it immediately.");
                    facts.Add("Event Cards are not kept in your hand.");
                    break;

                case BoardSpaceType.Jail:
                    facts.Add("Just visiting — landing here has no effect.");
                    facts.Add($"If you are sent to Jail, you lose up to {jailPenaltyTurns} turns.");
                    facts.Add($"You can pay {jailBailCost} bail at the start of a jail turn to leave immediately.");
                    break;

                case BoardSpaceType.GoToJail:
                    facts.Add($"Go directly to Jail. You lose up to {jailPenaltyTurns} turns unless you pay {jailBailCost} bail.");
                    break;

                case BoardSpaceType.Parking:
                    facts.Add("Free parking. Nothing happens here.");
                    break;

                case BoardSpaceType.Special:
                    facts.Add("Nothing special happens here.");
                    break;
            }
        }

        public static string GetCurrentPayLine(
            BoardSpaceView space,
            int passStartReward,
            int jailPenaltyTurns,
            int jailBailCost)
        {
            if (space == null)
            {
                return string.Empty;
            }

            return space.type switch
            {
                BoardSpaceType.Start => $"Collect {passStartReward} when passing.",
                BoardSpaceType.Tax => $"Pay {space.price} to the bank.",
                BoardSpaceType.ActionCard => "Draw an Action Card.",
                BoardSpaceType.EventCard => "Draw an Event Card.",
                BoardSpaceType.Jail => "Just visiting — no payment.",
                BoardSpaceType.GoToJail => "Go directly to Jail.",
                BoardSpaceType.Parking => "No effect.",
                BoardSpaceType.Special => "No effect.",
                _ => string.Empty
            };
        }

        public static string GetRentRowLabel(int level)
        {
            if (level <= 0)
            {
                return "Base rent";
            }

            if (PropertyBuildingRules.IsHotel(level))
            {
                return "Hotel";
            }

            return level == 1 ? "1 house" : $"{level} houses";
        }
    }
}
