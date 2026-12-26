using System.Collections.Generic;

namespace EconomyGame.Cards.Definitions
{
    public sealed class TutoringActionCard : ActionCardDefinition
    {
        public const string Id = "tutoring";
        public const int Amount = 150;

        private static readonly ActionCardParameterSpec[] CardParameters =
        {
            ActionCardParameterSpec.PlayerTarget("Who pays", allowSelf: false)
        };

        public TutoringActionCard(int quantity)
            : base(
                Id,
                "Korepetycje",
                "Tłumaczysz koledze całki trzeci raz z rzędu. W końcu zrozumiał, a ty masz z tego pieniądze.",
                "KOREP.\n+150",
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

            context.Actions.TransferFunds(target.PlayerId, actor.PlayerId, Amount);
            context.Report($"{target.Label} pays {Amount} to {actor.Label}.");
        }

        public override string DescribePreview(
            ActionCardParameters parameters,
            IReadOnlyList<CardPlayerState> players,
            ICardPreviewBoard board)
        {
            return ActionCardDefinition.TryFindPlayer(players, parameters.TargetPawnSlot, out CardPlayerState target)
                ? $"{target.Label} pays {Amount} to you."
                : string.Empty;
        }
    }
}
