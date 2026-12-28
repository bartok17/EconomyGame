using System;
using System.Collections.Generic;
using EconomyGame.Board;
using EconomyGame.Cards;
using EconomyGame.Debugging;
using EconomyGame.Multiplayer.Camera;
using EconomyGame.Multiplayer.Gameplay;

namespace EconomyGame.Multiplayer.Debugging
{
    /// <summary>Declares every debug command; handlers forward to host-only Debug* methods.</summary>
    public static class DebugCommandTable
    {
        public static DebugConsole Create(
            MultiplayerGameSessionController session,
            Func<string, DebugCommandResult> scenarioDispatch,
            IReadOnlyList<DebugScenario> scenarios)
        {
            if (session == null)
            {
                throw new ArgumentNullException(nameof(session));
            }

            var console = new DebugConsole();

            AddConsoleCommands(console, scenarioDispatch, scenarios);
            AddInspectCommands(session, console);
            AddEconomyCommands(session, console);
            AddCardCommands(session, console);
            AddMovementCommands(session, console);
            AddPropertyCommands(session, console);
            AddTurnCommands(session, console);
            AddMatchCommands(session, console);
            AddResetCommands(session, console);

            return console;
        }

        private static void AddConsoleCommands(
            DebugConsole console,
            Func<string, DebugCommandResult> scenarioDispatch,
            IReadOnlyList<DebugScenario> scenarios)
        {
            console.Add(Command(
                "clear",
                "Clear the console window.",
                "clear",
                "Console",
                DebugCommandExecutionMode.Local,
                args => DebugCommandResult.Clear()));

            console.Add(Command(
                "echo",
                "Print a line.",
                "echo <text>",
                "Console",
                DebugCommandExecutionMode.Local,
                args => DebugCommandResult.Ok(args.Rest(0))));

            console.Add(Command(
                "scenario",
                "List the built-in scenarios, or run one.",
                "scenario [name]",
                "Console",
                DebugCommandExecutionMode.Local,
                args => RunScenario(args, scenarioDispatch, scenarios)));
        }

        private static void AddInspectCommands(MultiplayerGameSessionController session, DebugConsole console)
        {
            console.Add(Command(
                "state",
                "Dump the game state, including every hand.",
                "state",
                "Inspect",
                DebugCommandExecutionMode.Server,
                args => session.DebugDescribeState(),
                "dump"));

            console.Add(Command(
                "players",
                "List players with balance and board position.",
                "players",
                "Inspect",
                DebugCommandExecutionMode.Server,
                args => session.DebugDescribePlayers()));

            console.Add(Command(
                "hand",
                "Show one player's hand, including opponents'.",
                "hand [player]",
                "Inspect",
                DebugCommandExecutionMode.Server,
                args => DescribeHand(session, args)));

            console.Add(Command(
                "piles",
                "Show both decks' pile counts and top discard.",
                "piles",
                "Inspect",
                DebugCommandExecutionMode.Server,
                args => session.DebugDescribePiles(),
                "decks"));

            console.Add(Command(
                "board",
                "List every property with its owner.",
                "board",
                "Inspect",
                DebugCommandExecutionMode.Server,
                args => session.DebugDescribeBoard()));

            console.Add(Command(
                "tile",
                "Open the tile details panel for one board space.",
                "tile <space>",
                "Inspect",
                DebugCommandExecutionMode.Local,
                args => ShowTile(args)));
        }

        private static DebugCommandResult ShowTile(DebugConsoleArgs args)
        {
            if (!args.TryGetInt(0, out int index))
            {
                return DebugCommandResult.Fail("Usage: tile <space>");
            }

            BoardManager board = UnityEngine.Object.FindAnyObjectByType<BoardManager>();

            if (board == null)
            {
                return DebugCommandResult.Fail("No board is loaded.");
            }

            if (index < 0 || index >= board.SpaceCount)
            {
                return DebugCommandResult.Fail($"Space must be between 0 and {board.SpaceCount - 1}.");
            }

            BoardFocusCoordinator focus = UnityEngine.Object.FindAnyObjectByType<BoardFocusCoordinator>();

            if (focus == null)
            {
                return DebugCommandResult.Fail("No board focus coordinator is loaded.");
            }

            focus.FocusSpace(index);
            return DebugCommandResult.Ok($"Showing tile {index}.");
        }

        private static void AddEconomyCommands(MultiplayerGameSessionController session, DebugConsole console)
        {
            console.Add(Command(
                "money",
                "Set a balance.",
                "money <player|all> <amount>",
                "Economy",
                DebugCommandExecutionMode.Server,
                args => ChangeMoney(session, args, add: false),
                "setmoney"));

            console.Add(Command(
                "addmoney",
                "Add to a balance (negative values subtract).",
                "addmoney <player|all> <amount>",
                "Economy",
                DebugCommandExecutionMode.Server,
                args => ChangeMoney(session, args, add: true),
                "add"));
        }

        private static void AddCardCommands(MultiplayerGameSessionController session, DebugConsole console)
        {
            console.Add(Command(
                "givecard",
                "Move a named card from the draw pile into a hand.",
                "givecard [player] [cardId]",
                "Cards",
                DebugCommandExecutionMode.Server,
                args => GiveCard(session, args),
                "card"));

            console.Add(Command(
                "drawcard",
                "Draw the top action card into a hand.",
                "drawcard [player]",
                "Cards",
                DebugCommandExecutionMode.Server,
                args => DrawCard(session, args)));

            console.Add(Command(
                "clearhand",
                "Empty a hand into the discard pile.",
                "clearhand [player]",
                "Cards",
                DebugCommandExecutionMode.Server,
                args => ClearHand(session, args)));

            console.Add(Command(
                "event",
                "Trigger an event card immediately.",
                "event [player]",
                "Cards",
                DebugCommandExecutionMode.Server,
                args => TriggerEvent(session, args),
                "triggerevent"));

            console.Add(Command(
                "playcard",
                "Play a card from a hand through the real server path.",
                "playcard <player> <cardId> [target] [amount]",
                "Cards",
                DebugCommandExecutionMode.Server,
                args => PlayCard(session, args)));

            console.Add(Command(
                "cardroll",
                "Force the next card die (sprinter/index); 0 clears the force.",
                "cardroll [1-6]",
                "Cards",
                DebugCommandExecutionMode.Server,
                args => CardRoll(session, args)));
        }

        private static void AddMovementCommands(MultiplayerGameSessionController session, DebugConsole console)
        {
            console.Add(Command(
                "teleport",
                "Place a pawn without resolving the landing.",
                "teleport <player> <space>",
                "Movement",
                DebugCommandExecutionMode.Server,
                args => Teleport(session, args),
                "tp"));

            console.Add(Command(
                "move",
                "Move a pawn and resolve the landing.",
                "move <player> <spaces>",
                "Movement",
                DebugCommandExecutionMode.Server,
                args => Move(session, args)));

            console.Add(Command(
                "land",
                "Place a pawn on a space and resolve the landing.",
                "land <player> <space>",
                "Movement",
                DebugCommandExecutionMode.Server,
                args => Land(session, args)));

            console.Add(Command(
                "jail",
                "Send a pawn to the jail space.",
                "jail <player>",
                "Movement",
                DebugCommandExecutionMode.Server,
                args => Jail(session, args)));
        }

        private static void AddPropertyCommands(MultiplayerGameSessionController session, DebugConsole console)
        {
            console.Add(Command(
                "own",
                "Give a property to a player.",
                "own <space> <player>",
                "Property",
                DebugCommandExecutionMode.Server,
                args => Own(session, args)));

            console.Add(Command(
                "disown",
                "Return a property to the bank.",
                "disown <space>",
                "Property",
                DebugCommandExecutionMode.Server,
                args => Disown(session, args)));

            console.Add(Command(
                "ownall",
                "Give every property to one player.",
                "ownall <player>",
                "Property",
                DebugCommandExecutionMode.Server,
                args => OwnAll(session, args)));

            console.Add(Command(
                "build",
                "Build houses with the active player's money (real rules apply).",
                "build <space> [count]",
                "Property",
                DebugCommandExecutionMode.Server,
                args => Build(session, args)));

            console.Add(Command(
                "sell",
                "Sell houses back at half price (real rules apply).",
                "sell <space> [count]",
                "Property",
                DebugCommandExecutionMode.Server,
                args => Sell(session, args)));

            console.Add(Command(
                "sethouses",
                "Set a property's buildings directly (0-4 houses, 5 = hotel).",
                "sethouses <space> <0-5>",
                "Property",
                DebugCommandExecutionMode.Server,
                args => SetHouses(session, args)));
        }

        private static void AddTurnCommands(MultiplayerGameSessionController session, DebugConsole console)
        {
            console.Add(Command(
                "turn",
                "Force the active player.",
                "turn <player>",
                "Turn",
                DebugCommandExecutionMode.Server,
                args => SetTurn(session, args),
                "setturn"));

            console.Add(Command(
                "phase",
                "Force a turn phase.",
                "phase <awaitingroll|waitingforendturn>",
                "Turn",
                DebugCommandExecutionMode.Server,
                args => SetPhase(session, args)));

            console.Add(Command(
                "roll",
                "Roll two dice, optionally forcing the total or the exact pair.",
                "roll [2-12 | die1 die2]",
                "Turn",
                DebugCommandExecutionMode.Server,
                args => Roll(session, args)));

            console.Add(Command(
                "endturn",
                "Advance to the next player.",
                "endturn",
                "Turn",
                DebugCommandExecutionMode.Server,
                args => session.DebugEndTurn(),
                "end"));

            console.Add(Command(
                "skip",
                "Set how many upcoming turns a player skips.",
                "skip <player> [turns]",
                "Turn",
                DebugCommandExecutionMode.Server,
                args => SkipTurns(session, args),
                "setskip"));
        }

        private static void AddMatchCommands(MultiplayerGameSessionController session, DebugConsole console)
        {
            console.Add(Command(
                "debt",
                "Push a debt onto a player to exercise the forced-sale flow.",
                "debt <amount> [player]",
                "Match",
                DebugCommandExecutionMode.Server,
                args => ForceDebt(session, args)));

            console.Add(Command(
                "bankrupt",
                "Bankrupt a player without waiting for a debt.",
                "bankrupt <player>",
                "Match",
                DebugCommandExecutionMode.Server,
                args => Bankrupt(session, args),
                "eliminate"));

            console.Add(Command(
                "sellproperty",
                "Sell an owned property back to the bank for half price.",
                "sellproperty <space>",
                "Match",
                DebugCommandExecutionMode.Server,
                args => SellProperty(session, args),
                "selldeed"));

            console.Add(Command(
                "gamelimit",
                "Set the round limit (0 or 'unlimited' disables it).",
                "gamelimit <rounds|unlimited>",
                "Match",
                DebugCommandExecutionMode.Server,
                args => SetGameLimit(session, args),
                "roundlimit"));

            console.Add(Command(
                "forceend",
                "End the match now; the highest net worth wins.",
                "forceend",
                "Match",
                DebugCommandExecutionMode.Server,
                args => session.DebugForceEndGame()));

            console.Add(Command(
                "restart",
                "Start a rematch after the match has ended.",
                "restart",
                "Match",
                DebugCommandExecutionMode.Server,
                args => session.DebugRestartMatch(),
                "playagain"));
        }

        private static DebugCommandResult ForceDebt(MultiplayerGameSessionController session, DebugConsoleArgs args)
        {
            if (!args.TryGetInt(0, out int amount) || amount <= 0)
            {
                return DebugCommandResult.Fail("Usage: debt <amount> [player]");
            }

            if (!args.TryGet(1, out string token))
            {
                token = DebugTargets.SelfKeyword;
            }

            if (!TryResolveSinglePlayer(session, token, out int slot, out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            return session.DebugForceDebt(slot, amount);
        }

        private static DebugCommandResult Bankrupt(MultiplayerGameSessionController session, DebugConsoleArgs args)
        {
            if (!TryReadPlayer(session, args, 0, out int slot, out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            return session.DebugBankruptPlayer(slot);
        }

        private static DebugCommandResult SellProperty(MultiplayerGameSessionController session, DebugConsoleArgs args)
        {
            if (!TryReadSpace(session, args, 0, out int spaceIndex, out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            return session.DebugSellProperty(spaceIndex);
        }

        private static DebugCommandResult SetGameLimit(MultiplayerGameSessionController session, DebugConsoleArgs args)
        {
            if (!args.TryGet(0, out string token))
            {
                return DebugCommandResult.Fail("Usage: gamelimit <rounds|unlimited>");
            }

            if (string.Equals(token, "unlimited", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(token, "off", StringComparison.OrdinalIgnoreCase))
            {
                return session.DebugSetRoundLimit(0);
            }

            if (!args.TryGetInt(0, out int limit) || limit < 0)
            {
                return DebugCommandResult.Fail("Expected a round count of 0 or more.");
            }

            return session.DebugSetRoundLimit(limit);
        }

        private static void AddResetCommands(MultiplayerGameSessionController session, DebugConsole console)
        {
            console.Add(Command(
                "reset",
                "Reset parts of the session ('reset all' needs 'confirm').",
                "reset <economy|board|decks|turn|all> [confirm]",
                "Reset",
                DebugCommandExecutionMode.Server,
                args => Reset(session, args)));
        }

        private static DebugCommandResult ChangeMoney(
            MultiplayerGameSessionController session,
            DebugConsoleArgs args,
            bool add)
        {
            if (!args.TryGet(0, out string token))
            {
                return DebugCommandResult.Fail($"Usage: {(add ? "addmoney" : "money")} <player|all> <amount>");
            }

            if (!args.TryGetInt(1, out int amount))
            {
                return DebugCommandResult.Fail("The amount must be a whole number.");
            }

            if (!TryResolvePlayers(session, token, out List<int> targets, out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            var lines = new List<string>();

            foreach (int slot in targets)
            {
                DebugCommandResult result = add
                    ? session.DebugAddBalance(slot, amount)
                    : session.DebugSetBalance(slot, amount);

                if (!result.IsSuccess)
                {
                    return result;
                }

                lines.AddRange(result.Lines);
            }

            return DebugCommandResult.OkLines(lines);
        }

        private static DebugCommandResult GiveCard(MultiplayerGameSessionController session, DebugConsoleArgs args)
        {
            var targets = new List<int>();
            string cardId = null;

            if (args.IsEmpty || IsKnownCard(args.Get(0)))
            {
                if (!args.IsEmpty)
                {
                    cardId = args.Get(0);
                }

                if (args.Count > 1)
                {
                    return DebugCommandResult.Fail("Usage: givecard [player] [cardId]");
                }

                if (!TryResolvePlayers(session, DebugTargets.SelfKeyword, out targets, out string error))
                {
                    return DebugCommandResult.Fail(error);
                }
            }
            else
            {
                if (args.Count > 2)
                {
                    return DebugCommandResult.Fail("Usage: givecard [player] [cardId]");
                }

                if (!TryResolvePlayers(session, args.Get(0), out targets, out string error))
                {
                    return DebugCommandResult.Fail(error);
                }

                if (args.Count > 1)
                {
                    cardId = args.Get(1);
                }
            }

            var lines = new List<string>();

            foreach (int slot in targets)
            {
                DebugCommandResult result = session.DebugGrantCard(slot, cardId);

                if (!result.IsSuccess)
                {
                    return result;
                }

                lines.AddRange(result.Lines);
            }

            return DebugCommandResult.OkLines(lines);
        }

        private static DebugCommandResult DrawCard(MultiplayerGameSessionController session, DebugConsoleArgs args)
        {
            if (!TryResolveOptionalPlayer(session, args, 0, out int slot, out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            return session.DebugGrantCard(slot, null);
        }

        private static DebugCommandResult ClearHand(MultiplayerGameSessionController session, DebugConsoleArgs args)
        {
            if (!TryResolveOptionalPlayer(session, args, 0, out int slot, out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            return session.DebugClearHand(slot);
        }

        private static DebugCommandResult TriggerEvent(MultiplayerGameSessionController session, DebugConsoleArgs args)
        {
            if (!TryResolveOptionalPlayer(session, args, 0, out int slot, out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            return session.DebugTriggerEvent(slot);
        }

        private static DebugCommandResult PlayCard(MultiplayerGameSessionController session, DebugConsoleArgs args)
        {
            if (!TryReadPlayer(session, args, 0, out int slot, out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            if (!args.TryGet(1, out string cardId))
            {
                return DebugCommandResult.Fail("Usage: playcard <player> <cardId> [target] [amount]");
            }

            int target = ActionCardParameters.NoTarget;
            int amount = 0;

            if (args.Count > 2 && !TryResolveSinglePlayer(session, args.Get(2), out target, out error))
            {
                return DebugCommandResult.Fail(error);
            }

            if (args.Count > 3 && !args.TryGetInt(3, out amount))
            {
                return DebugCommandResult.Fail("Amount must be a whole number.");
            }

            return session.DebugPlayCard(slot, cardId, target, amount);
        }

        private static DebugCommandResult CardRoll(MultiplayerGameSessionController session, DebugConsoleArgs args)
        {
            int die = 0;

            if (args.Count > 0 && (!args.TryGetInt(0, out die) || die < 0 || die > 6))
            {
                return DebugCommandResult.Fail("The die value must be between 1 and 6.");
            }

            return session.DebugForceCardDie(die);
        }

        private static DebugCommandResult SkipTurns(MultiplayerGameSessionController session, DebugConsoleArgs args)
        {
            if (!TryReadPlayer(session, args, 0, out int slot, out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            int turns = 1;

            if (args.Count > 1 && (!args.TryGetInt(1, out turns) || turns < 0))
            {
                return DebugCommandResult.Fail("Usage: skip <player> [turns]");
            }

            return session.DebugSetSkipTurns(slot, turns);
        }

        private static DebugCommandResult DescribeHand(MultiplayerGameSessionController session, DebugConsoleArgs args)
        {
            if (!TryResolveOptionalPlayer(session, args, 0, out int slot, out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            return session.DebugDescribeHand(slot);
        }

        private static DebugCommandResult Teleport(MultiplayerGameSessionController session, DebugConsoleArgs args)
        {
            if (!TryReadPlayer(session, args, 0, out int slot, out string error) ||
                !TryReadSpace(session, args, 1, out int spaceIndex, out error))
            {
                return DebugCommandResult.Fail(error);
            }

            return session.DebugTeleport(slot, spaceIndex);
        }

        private static DebugCommandResult Move(MultiplayerGameSessionController session, DebugConsoleArgs args)
        {
            if (!TryReadPlayer(session, args, 0, out int slot, out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            if (!args.TryGetInt(1, out int spaces))
            {
                return DebugCommandResult.Fail("Usage: move <player> <spaces>");
            }

            return session.DebugMove(slot, spaces);
        }

        private static DebugCommandResult Land(MultiplayerGameSessionController session, DebugConsoleArgs args)
        {
            if (!TryReadPlayer(session, args, 0, out int slot, out string error) ||
                !TryReadSpace(session, args, 1, out int spaceIndex, out error))
            {
                return DebugCommandResult.Fail(error);
            }

            return session.DebugLand(slot, spaceIndex);
        }

        private static DebugCommandResult Jail(MultiplayerGameSessionController session, DebugConsoleArgs args)
        {
            if (!TryReadPlayer(session, args, 0, out int slot, out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            return session.DebugSendToJail(slot);
        }

        private static DebugCommandResult Own(MultiplayerGameSessionController session, DebugConsoleArgs args)
        {
            if (!TryReadSpace(session, args, 0, out int spaceIndex, out string error) ||
                !TryReadPlayer(session, args, 1, out int slot, out error))
            {
                return DebugCommandResult.Fail(error);
            }

            return session.DebugSetPropertyOwner(spaceIndex, slot);
        }

        private static DebugCommandResult Disown(MultiplayerGameSessionController session, DebugConsoleArgs args)
        {
            if (!TryReadSpace(session, args, 0, out int spaceIndex, out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            return session.DebugClearProperty(spaceIndex);
        }

        private static DebugCommandResult OwnAll(MultiplayerGameSessionController session, DebugConsoleArgs args)
        {
            if (!TryReadPlayer(session, args, 0, out int slot, out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            return session.DebugGrantAllProperties(slot);
        }

        private static DebugCommandResult Build(MultiplayerGameSessionController session, DebugConsoleArgs args)
        {
            if (!TryReadSpace(session, args, 0, out int spaceIndex, out string error) ||
                !TryReadCount(args, out int count, out error))
            {
                return DebugCommandResult.Fail(error);
            }

            return session.DebugBuildHouse(spaceIndex, count);
        }

        private static DebugCommandResult Sell(MultiplayerGameSessionController session, DebugConsoleArgs args)
        {
            if (!TryReadSpace(session, args, 0, out int spaceIndex, out string error) ||
                !TryReadCount(args, out int count, out error))
            {
                return DebugCommandResult.Fail(error);
            }

            return session.DebugSellHouse(spaceIndex, count);
        }

        private static DebugCommandResult SetHouses(MultiplayerGameSessionController session, DebugConsoleArgs args)
        {
            if (!TryReadSpace(session, args, 0, out int spaceIndex, out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            if (!args.TryGetInt(1, out int level) || level < 0 || level > PropertyBuildingRules.HotelLevel)
            {
                return DebugCommandResult.Fail(
                    $"Expected a building level between 0 and {PropertyBuildingRules.HotelLevel} (5 = hotel).");
            }

            return session.DebugSetPropertyHouses(spaceIndex, level);
        }

        private static DebugCommandResult SetTurn(MultiplayerGameSessionController session, DebugConsoleArgs args)
        {
            if (!TryReadPlayer(session, args, 0, out int slot, out string error))
            {
                return DebugCommandResult.Fail(error);
            }

            return session.DebugSetActiveTurn(slot);
        }

        private static DebugCommandResult SetPhase(MultiplayerGameSessionController session, DebugConsoleArgs args)
        {
            if (!args.TryGet(0, out string token))
            {
                return DebugCommandResult.Fail("Usage: phase <awaitingroll|waitingforendturn>");
            }

            switch (token.Trim().ToLowerInvariant())
            {
                case "awaitingroll":
                    return session.DebugSetPhase(TurnPhase.AwaitingRoll);

                case "waitingforendturn":
                    return session.DebugSetPhase(TurnPhase.WaitingForEndTurn);

                default:
                    return DebugCommandResult.Fail(
                        $"Unknown phase '{token}'. Use 'awaitingroll' or 'waitingforendturn'.");
            }
        }

        private static DebugCommandResult Roll(MultiplayerGameSessionController session, DebugConsoleArgs args)
        {
            if (args.Count > 2)
            {
                return DebugCommandResult.Fail("Usage: roll [2-12 | die1 die2]");
            }

            int first = 0;
            int second = 0;

            if (args.Count > 0 && !args.TryGetInt(0, out first))
            {
                return DebugCommandResult.Fail("The dice total must be between 2 and 12, or provide two dice values.");
            }

            if (args.Count > 1 && !args.TryGetInt(1, out second))
            {
                return DebugCommandResult.Fail("Both dice values must be between 1 and 6.");
            }

            return session.DebugRoll(first, second);
        }

        private static DebugCommandResult Reset(MultiplayerGameSessionController session, DebugConsoleArgs args)
        {
            if (!args.TryGet(0, out string token))
            {
                return DebugCommandResult.Fail("Usage: reset <economy|board|decks|turn|all> [confirm]");
            }

            bool confirmed = args.Count > 1 &&
                             string.Equals(args.Get(1), "confirm", StringComparison.OrdinalIgnoreCase);

            switch (token.Trim().ToLowerInvariant())
            {
                case "economy":
                    return session.DebugResetEconomy();

                case "board":
                    return session.DebugResetBoard();

                case "decks":
                    return session.DebugResetDecks();

                case "turn":
                    return session.DebugResetTurn();

                case "all":
                    return ResetAll(session, confirmed);

                default:
                    return DebugCommandResult.Fail($"Unknown reset target '{token}'.");
            }
        }

        private static DebugCommandResult ResetAll(MultiplayerGameSessionController session, bool confirmed)
        {
            if (!confirmed)
            {
                return DebugCommandResult.Fail("'reset all' wipes the session. Run 'reset all confirm'.");
            }

            var lines = new List<string>();
            DebugCommandResult[] results =
            {
                session.DebugResetTurn(),
                session.DebugResetEconomy(),
                session.DebugResetBoard(),
                session.DebugResetDecks()
            };

            foreach (DebugCommandResult result in results)
            {
                if (!result.IsSuccess)
                {
                    return result;
                }

                lines.AddRange(result.Lines);
            }

            return DebugCommandResult.OkLines(lines);
        }

        private static DebugCommandResult RunScenario(
            DebugConsoleArgs args,
            Func<string, DebugCommandResult> scenarioDispatch,
            IReadOnlyList<DebugScenario> scenarios)
        {
            IReadOnlyList<DebugScenario> available = scenarios ?? Array.Empty<DebugScenario>();

            if (args.IsEmpty)
            {
                var lines = new List<string>();

                foreach (DebugScenario scenario in available)
                {
                    lines.Add($"  {scenario.Name,-12} {scenario.Description}");
                }

                return DebugCommandResult.OkLines(lines);
            }

            string name = args.Get(0).Trim();
            DebugScenario selected = null;

            foreach (DebugScenario scenario in available)
            {
                if (string.Equals(scenario.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    selected = scenario;
                    break;
                }
            }

            if (selected == null)
            {
                return DebugCommandResult.Fail($"Unknown scenario '{name}'. Type 'scenario' for the list.");
            }

            DebugScenarioResult run = new DebugScenarioRunner(scenarioDispatch).Run(selected);

            if (run.IsSuccess)
            {
                return DebugCommandResult.OkLines(run.Lines);
            }

            var failure = new List<string>(run.Lines)
            {
                $"Scenario '{selected.Name}' stopped at: {run.FailedCommand}"
            };

            return DebugCommandResult.Fail(string.Join("\n", failure));
        }

        private static DebugCommandDefinition Command(
            string name,
            string summary,
            string usage,
            string category,
            DebugCommandExecutionMode mode,
            Func<DebugConsoleArgs, DebugCommandResult> handler,
            params string[] aliases)
        {
            return new DebugCommandDefinition(name, summary, usage, category, mode, handler, aliases);
        }

        private static bool IsKnownCard(string token)
        {
            return ActionCardCatalog.TryGetDefinition(token, out _);
        }

        private static bool TryResolvePlayers(
            MultiplayerGameSessionController session,
            string token,
            out List<int> targets,
            out string error)
        {
            targets = new List<int>();
            return DebugTargets.TryParsePlayers(token, session.PlayerCount, session.GetLocalPawnSlot(), targets, out error);
        }

        private static bool TryResolveOptionalPlayer(
            MultiplayerGameSessionController session,
            DebugConsoleArgs args,
            int index,
            out int pawnSlot,
            out string error)
        {
            pawnSlot = session.GetLocalPawnSlot();

            if (!args.TryGet(index, out string token))
            {
                error = null;
                return true;
            }

            return TryResolveSinglePlayer(session, token, out pawnSlot, out error);
        }

        private static bool TryReadPlayer(
            MultiplayerGameSessionController session,
            DebugConsoleArgs args,
            int index,
            out int pawnSlot,
            out string error)
        {
            pawnSlot = -1;

            if (!args.TryGet(index, out string token))
            {
                error = "Expected a player: 'me', 'all' or a slot number.";
                return false;
            }

            return TryResolveSinglePlayer(session, token, out pawnSlot, out error);
        }

        private static bool TryResolveSinglePlayer(
            MultiplayerGameSessionController session,
            string token,
            out int pawnSlot,
            out string error)
        {
            pawnSlot = -1;

            if (!TryResolvePlayers(session, token, out List<int> targets, out error))
            {
                return false;
            }

            if (targets.Count != 1)
            {
                error = "This command affects exactly one player.";
                return false;
            }

            pawnSlot = targets[0];
            return true;
        }

        private static bool TryReadCount(DebugConsoleArgs args, out int count, out string error)
        {
            count = 1;

            if (args.Count < 2)
            {
                error = null;
                return true;
            }

            if (!args.TryGetInt(1, out count) || count < 1 || count > PropertyBuildingRules.HotelLevel)
            {
                error = $"Expected a count between 1 and {PropertyBuildingRules.HotelLevel}.";
                return false;
            }

            error = null;
            return true;
        }

        private static bool TryReadSpace(
            MultiplayerGameSessionController session,
            DebugConsoleArgs args,
            int index,
            out int spaceIndex,
            out string error)
        {
            spaceIndex = -1;

            if (!args.TryGet(index, out string token))
            {
                error = "Expected a board space index.";
                return false;
            }

            return DebugTargets.TryParseIndex(token, session.BoardSpaceCount, out spaceIndex, out error);
        }
    }
}
