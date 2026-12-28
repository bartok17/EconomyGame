using System.Collections.Generic;
using EconomyGame.Debugging;

namespace EconomyGame.Multiplayer.Debugging
{
    /// <summary>Built-in scripts that jump the session to a state that would take a full game to reach.</summary>
    public static class DebugScenarios
    {
        public static List<DebugScenario> CreateDefault()
        {
            return new List<DebugScenario>
            {
                new DebugScenario(
                    "late-game",
                    "Rich players, owned properties and cards in hand.",
                    "money all 7500",
                    "own 1 0",
                    "own 3 0",
                    "own 6 0",
                    "own 8 0",
                    "own 9 1",
                    "own 11 1",
                    "own 13 1",
                    "own 14 1",
                    "givecard 0 sprinter",
                    "givecard 0 guard",
                    "givecard 1 windfall"),

                new DebugScenario(
                    "bankrupt",
                    "Player 0 lands on player 1's property with 25 left: forced sale, then bankruptcy once nothing is left.",
                    "reset turn",
                    "money 0 25",
                    "own 6 1",
                    "land 0 6"),

                new DebugScenario(
                    "broke-but-solvent",
                    "Player 0 is broke but owns a full colour set, so the debt must be covered by selling houses.",
                    "reset turn",
                    "money 0 0",
                    "money 1 900",
                    "own 1 0",
                    "own 3 0",
                    "sethouses 1 2",
                    "sethouses 3 2",
                    "turn 0",
                    "debt 600 0"),

                new DebugScenario(
                    "rematch",
                    "Ends the match by round limit so the game-over overlay and rematch flow can be checked.",
                    "gamelimit 1",
                    "forceend"),

                new DebugScenario(
                    "cardlab",
                    "Fresh decks; every action-card type is dealt across the first three hands.",
                    "reset decks",
                    "givecard all sprinter",
                    "givecard all windfall",
                    "givecard all guard",
                    "givecard 0 tutoring",
                    "givecard 0 index",
                    "givecard 1 truancy",
                    "givecard 1 swap",
                    "givecard 2 appeal",
                    "givecard 2 student_id"),

                new DebugScenario(
                    "doubles",
                    "Player 0 rolls a forced 3 + 3: after landing they must roll again; repeating 3 + 3 sends them to Jail.",
                    "reset turn",
                    "roll 3 3"),

                new DebugScenario(
                    "pass-start",
                    "Player 0 stands before Start and moves past it: +200, a drawn card and a refilled lap allowance.",
                    "reset turn",
                    "reset decks",
                    "teleport 0 38",
                    "move 0 3"),

                new DebugScenario(
                    "appeal",
                    "Player 1 is jailed with Odwołanie in hand; starting their jail turn releases them for free.",
                    "reset turn",
                    "reset decks",
                    "givecard 1 appeal",
                    "jail 1",
                    "endturn"),

                new DebugScenario(
                    "tax-discount",
                    "Player 0 holds Legitymacja studencka and lands on Warunek: the 100 tax is halved to 50.",
                    "reset turn",
                    "reset decks",
                    "givecard 0 student_id",
                    "land 0 38"),

                new DebugScenario(
                    "assets",
                    "Player 0 owns most deeds, the others hold a few colour groups, and every hand holds two cards.",
                    "ownall 0",
                    "own 6 1",
                    "own 16 2",
                    "own 26 3",
                    "sethouses 1 2",
                    "sethouses 3 5",
                    "givecard all sprinter",
                    "givecard all guard",
                    "turn 0"),

                new DebugScenario(
                    "endgame",
                    "Player 0 owns everything and the others are nearly broke.",
                    "money 0 12000",
                    "money 1 120",
                    "ownall 0"),

                new DebugScenario(
                    "housing",
                    "Player 0 owns a full color set: four houses on one tile and a hotel on another.",
                    "money 0 5000",
                    "own 1 0",
                    "own 3 0",
                    "sethouses 1 4",
                    "sethouses 3 5",
                    "turn 0")
            };
        }
    }
}
