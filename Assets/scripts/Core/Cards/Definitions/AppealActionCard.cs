namespace EconomyGame.Cards.Definitions
{
    public sealed class AppealActionCard : PassiveActionCardDefinition
    {
        public const string Id = "appeal";

        public AppealActionCard(int quantity)
            : base(
                Id,
                "Odwołanie",
                "Pismo odwoławcze złożone w ostatniej chwili. Zanim komisja zdąży się zebrać, sprawa jest już zamknięta.",
                "ODWOŁANIE\nPASYWNA",
                quantity)
        {
        }

        public override bool TryEscapeJail()
        {
            return true;
        }
    }
}
