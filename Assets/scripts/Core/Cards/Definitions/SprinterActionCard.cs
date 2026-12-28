using System.Collections.Generic;

namespace EconomyGame.Cards.Definitions
{
    public sealed class SprinterActionCard : ActionCardDefinition
    {
        public const string Id = "sprinter";

        private static readonly ActionCardParameterSpec[] CardParameters =
        {
            ActionCardParameterSpec.PlayerTarget("Target player", allowJailed: false)
        };

        public SprinterActionCard(int quantity)
            : base(
                Id,
                "Bieg na ósmą",
                "Ósma rano, winda nie działa, a wykładowca już zamknął drzwi. Ktoś musi dobiec.",
                "BIEG\n1-6",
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
            context.Actions.MovePlayer(target.PlayerId, spaces);
            context.Report($"{target.Label} moves {spaces} {(spaces == 1 ? "space" : "spaces")} forward.");
        }

        public override string DescribePreview(
            ActionCardParameters parameters,
            IReadOnlyList<CardPlayerState> players,
            ICardPreviewBoard board)
        {
            if (board == null ||
                !ActionCardDefinition.TryFindPlayer(players, parameters.TargetPawnSlot, out CardPlayerState target))
            {
                return string.Empty;
            }

            int from = board.GetPlayerSpaceIndex(target.PawnSlot);
            string fromName = from >= 0 ? board.GetSpaceName(from) : string.Empty;

            return string.IsNullOrEmpty(fromName)
                ? $"{target.Label} moves a random 1-6 spaces."
                : $"{target.Label} · from {fromName}, moves a random 1-6 spaces.";
        }
    }
}
