using System.Collections.Generic;

namespace EconomyGame.Cards.Definitions
{
    public sealed class TruancyActionCard : ActionCardDefinition
    {
        public const string Id = "truancy";

        private static readonly ActionCardParameterSpec[] CardParameters =
        {
            ActionCardParameterSpec.PlayerTarget("Who skips", allowSelf: false)
        };

        public TruancyActionCard(int quantity)
            : base(
                Id,
                "Wagary",
                "Pogoda pierwszy raz od tygodnia dopisuje, a na wykładzie i tak nikt nie słucha. Dzień wolny sam się prosi.",
                "WAGARY\nSKIP",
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

            context.Actions.SkipNextTurn(target.PlayerId);
            context.Report($"{target.Label} skips their next turn.");
        }

        public override string DescribePreview(
            ActionCardParameters parameters,
            IReadOnlyList<CardPlayerState> players,
            ICardPreviewBoard board)
        {
            return ActionCardDefinition.TryFindPlayer(players, parameters.TargetPawnSlot, out CardPlayerState target)
                ? $"{target.Label} skips their next turn."
                : string.Empty;
        }
    }
}
