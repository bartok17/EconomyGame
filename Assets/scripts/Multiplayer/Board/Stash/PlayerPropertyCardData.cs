using UnityEngine;

namespace MonopolyGame.Stash
{
    public readonly struct PlayerPropertyCardData
    {
        public PlayerPropertyCardData(
            int spaceIndex,
            string displayName,
            int price,
            int houses,
            int colorGroup,
            Color groupColor,
            Color baseTint,
            Color ownerColor,
            Color textColor)
        {
            SpaceIndex = spaceIndex;
            DisplayName = displayName ?? string.Empty;
            Price = price;
            Houses = houses;
            ColorGroup = colorGroup;
            GroupColor = groupColor;
            BaseTint = baseTint;
            OwnerColor = ownerColor;
            TextColor = textColor;
        }

        public int SpaceIndex { get; }
        public string DisplayName { get; }
        public int Price { get; }
        public int Houses { get; }
        public int ColorGroup { get; }
        public Color GroupColor { get; }
        public Color BaseTint { get; }
        public Color OwnerColor { get; }
        public Color TextColor { get; }
    }
}
