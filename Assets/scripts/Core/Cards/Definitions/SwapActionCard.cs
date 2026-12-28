using System.Collections.Generic;

namespace EconomyGame.Cards.Definitions
{
    public sealed class SwapActionCard : ActionCardDefinition
    {
        public const string Id = "swap";

        private static readonly ActionCardParameterSpec[] CardParameters =
        {
            ActionCardParameterSpec.PlayerTarget("Swap with", allowSelf: false, allowJailed: false)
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

        public override bool TryValidate(
            int actingPawnSlot,
            ActionCardParameters parameters,
            IReadOnlyList<CardPlayerState> players,
            out string error)
        {
            if (!base.TryValidate(actingPawnSlot, parameters, players, out error))
            {
                return false;
            }

            if (TryFindPlayer(players, actingPawnSlot, out CardPlayerState actor) && actor.IsInJail)
            {
                error = "You cannot swap places while in Jail.";
                return false;
            }

            return true;
        }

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
