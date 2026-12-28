using System.Collections.Generic;

namespace EconomyGame.Cards.Definitions
{
    public sealed class IndexActionCard : ActionCardDefinition
    {
        public const string Id = "index";

        private static readonly ActionCardParameterSpec[] CardParameters =
        {
            ActionCardParameterSpec.PlayerTarget("Target player", allowJailed: false)
        };

        public IndexActionCard(int quantity)
            : base(
                Id,
                "Powrót po indeks",
                "Indeks został w akademiku, a kolokwium już się zaczęło. Trzeba wracać.",
                "INDEKS\n-1-6",
                quantity)
        {
        }

        public override IReadOnlyList<ActionCardParameterSpec> Parameters => CardParameters;

        public override void Play(ActionCardPlayContext context)
        {
            if (!context.TryGetTarget(out CardPlayerState target))
            {
                return;
            }

            int spaces = context.Actions.RollDie();
            context.Actions.MovePlayer(target.PlayerId, -spaces);
            context.Report($"{target.Label} moves {spaces} {(spaces == 1 ? "space" : "spaces")} back.");
        }

        public override string DescribePreview(
            ActionCardParameters parameters,
            IReadOnlyList<CardPlayerState> players,
            ICardPreviewBoard board)
        {
            return ActionCardDefinition.TryFindPlayer(players, parameters.TargetPawnSlot, out CardPlayerState target)
                ? $"{target.Label} moves back a random 1-6 spaces."
                : string.Empty;
        }
    }
}
