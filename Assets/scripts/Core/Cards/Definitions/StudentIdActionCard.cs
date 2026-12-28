namespace EconomyGame.Cards.Definitions
{
    public sealed class StudentIdActionCard : PassiveActionCardDefinition
    {
        public const string Id = "student_id";

        public StudentIdActionCard(int quantity)
            : base(
                Id,
                "Legitymacja studencka",
                "Zniżki studenckie działają prawie wszędzie. Na uczelni też da się coś ugrać — przynajmniej połowę podatku.",
                "LEGITYM.\nPASYWNA",
                quantity)
        {
        }

        public override int ApplyTaxDiscount(int amount)
        {
            return amount / 2;
        }
    }
}
