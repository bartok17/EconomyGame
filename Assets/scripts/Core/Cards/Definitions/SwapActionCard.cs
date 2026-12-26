using System.Collections.Generic;

namespace EconomyGame.Cards.Definitions
{
    public sealed class SwapActionCard : ActionCardDefinition
    {
        public const string Id = "swap";

        private static readonly ActionCardParameterSpec[] CardParameters =
        {
            ActionCardParameterSpec.PlayerTarget("Swap with", allowSelf: false)
        };

        public SwapActionCard(int quantity)
            : base(
                Id,
                "Zamiana pokoi",
                "Ktoś z parteru chce na czwarte piętro. Po przeprowadzce i tak nikt nie pamięta, który pokój jest czyj.",
                "ZAMIANA\nSWAP",
                quantity)
        {
        }

        public override IReadOnlyList<ActionCardParameterSpec> Parameters => CardParameters;

        public override void Play(ActionCardPlayContext context)
        {
            if (!context.TryGetTarget(out CardPlayerState target) || !context.TryGetActor(out CardPlayerState actor))
            {
                return;
            }

            context.Actions.SwapPositions(actor.PlayerId, target.PlayerId);
            context.Report($"{actor.Label} and {target.Label} swap places.");
        }

        public override string DescribePreview(
            ActionCardParameters parameters,
            IReadOnlyList<CardPlayerState> players,
            ICardPreviewBoard board)
        {
            return ActionCardDefinition.TryFindPlayer(players, parameters.TargetPawnSlot, out CardPlayerState target)
                ? $"{target.Label} swaps places with you."
                : string.Empty;
        }
    }
}
