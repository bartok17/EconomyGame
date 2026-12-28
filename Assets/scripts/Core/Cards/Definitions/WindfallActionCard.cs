using System.Collections.Generic;

namespace EconomyGame.Cards.Definitions
{
    public sealed class WindfallActionCard : ActionCardDefinition
    {
        public const string Id = "windfall";
        public const int Amount = 200;

        private static readonly ActionCardParameterSpec[] CardParameters =
        {
            ActionCardParameterSpec.PlayerTarget("Who collects")
        };

        public WindfallActionCard(int quantity)
            : base(
                Id,
                "Zapomoga",
                "Wniosek z października wreszcie rozpatrzony. Przelew wpada na konto i nagle da się przeżyć do końca miesiąca.",
                "ZAPOMOGA\n+200",
                quantity)
        {
        }

        public override IReadOnlyList<ActionCardParameterSpec> Parameters => CardParameters;

        public override bool IsHarmfulToTarget => false;

        public override void Play(ActionCardPlayContext context)
        {
            if (!context.TryGetTarget(out CardPlayerState target))
            {
                return;
            }

            context.Actions.AddFunds(target.PlayerId, Amount);
            context.Report($"{target.Label} collects {Amount} from the bank.");
        }

        public override string DescribePreview(
            ActionCardParameters parameters,
            IReadOnlyList<CardPlayerState> players,
            ICardPreviewBoard board)
        {
            return ActionCardDefinition.TryFindPlayer(players, parameters.TargetPawnSlot, out CardPlayerState target)
                ? $"{target.Label} · +{Amount}"
                : string.Empty;
        }
    }
}
