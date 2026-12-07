using System.Collections.Generic;
using UnityEngine;

namespace MonopolyGame.Multiplayer.Gameplay
{
    public readonly struct TileRentRow
    {
        public TileRentRow(string label, int amount, bool isCurrent)
        {
            Label = label ?? string.Empty;
            Amount = amount;
            IsCurrent = isCurrent;
        }

        public string Label { get; }
        public int Amount { get; }
        public bool IsCurrent { get; }
    }

    public sealed class TileDetailsModel
    {
        public string Title { get; set; } = string.Empty;
        public string TypeLabel { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public Color AccentColor { get; set; } = Color.white;
        public string IconKey { get; set; } = string.Empty;
        public List<string> Facts { get; } = new List<string>();
        public List<TileRentRow> RentRows { get; } = new List<TileRentRow>();
        public string CurrentPay { get; set; } = string.Empty;
        public string OwnerLine { get; set; } = string.Empty;
        public string StatusLine { get; set; } = string.Empty;
        public bool StatusIsPositive { get; set; }
        public bool ShowActions { get; set; }
        public string BuildLabel { get; set; } = "Build";
        public bool BuildInteractable { get; set; }
        public string SellLabel { get; set; } = "Sell";
        public bool SellInteractable { get; set; }
        public string SellPropertyLabel { get; set; } = "Sell deed";
        public bool SellPropertyInteractable { get; set; }
    }
}
