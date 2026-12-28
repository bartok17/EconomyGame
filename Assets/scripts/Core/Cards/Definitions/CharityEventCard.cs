namespace EconomyGame.Cards.Definitions
{
    public sealed class CharityEventCard : EventCardDefinition
    {
        public const string Id = "charity";
        public const int Amount = 150;

        public CharityEventCard(int quantity)
            : base(
                Id,
                "Zrzutka",
                "Cała grupa zrzuca się dla tego, komu brakuje do pierwszego. Nawet bank dorzuca, choć zwykle tylko zabiera.",
                "ZRZUTKA\n+150",
                quantity)
        {
        }

        public override void Trigger(EventCardTriggerContext context)
        {
            if (!context.TryGetPoorest(out CardPlayerState target))
            {
                return;
            }

            context.Actions.AddFunds(target.PlayerId, Amount);
            context.Report($"{target.Label} (poorest) collects {Amount} from the bank.");
        }
    }
}
