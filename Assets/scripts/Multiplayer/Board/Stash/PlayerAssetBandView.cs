using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace MonopolyGame.Stash
{
    // Lays out one player's property deeds grouped by colour area plus the
    // face-down action-card stack. Cards are pooled per board space and reused
    // across refreshes; layout is deterministic (group, then board index).
    internal sealed class PlayerAssetBandView
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private const int MaxRows = 2;

        private readonly GameObject root;
        private readonly PlayerStashMetrics metrics;
        private readonly PlayerStashVisualConfig config;
        private readonly TMP_FontAsset font;
        private readonly Material surfaceMaterial;
        private readonly PlayerActionCardStackView actionStack;
        private readonly int pawnSlot;
        private readonly Dictionary<int, PlayerPropertyCardView> cardsBySpace =
            new Dictionary<int, PlayerPropertyCardView>();
        private readonly List<PlayerPropertyCardData> sortedCards = new List<PlayerPropertyCardData>();
        private readonly List<CardGroup> groups = new List<CardGroup>();
        private readonly List<GameObject> groupBars = new List<GameObject>();
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();

        private sealed class CardGroup
        {
            public int ColorGroup;
            public Color Color;
            public int Start;
            public int Count;
            public int Row;
            public float Width;
            public float X;
        }

        public PlayerAssetBandView(
            Transform parent,
            int pawnSlot,
            PlayerStashMetrics metrics,
            PlayerStashVisualConfig config,
            TMP_FontAsset font,
            Material surfaceMaterial)
        {
            this.metrics = metrics;
            this.config = config;
            this.font = font;
            this.surfaceMaterial = surfaceMaterial;
            this.pawnSlot = pawnSlot;

            root = new GameObject("AssetBand");
            root.transform.SetParent(parent, false);

            var stackPosition = new Vector3(
                metrics.GetActionStackCenterX(config.actionStackLeftMargin, config.actionStackPadWidth),
                config.zonePlateHeight * 0.5f + 0.002f,
                config.nameLabelZ);

            actionStack = new PlayerActionCardStackView(
                root.transform,
                stackPosition,
                pawnSlot,
                config,
                font,
                surfaceMaterial);

            root.SetActive(false);
        }

        public void Apply(IReadOnlyList<PlayerPropertyCardData> propertyCards, int actionCount, bool visible)
        {
            root.SetActive(visible);

            if (!visible)
            {
                return;
            }

            actionStack.SetCount(actionCount);
            LayoutCards(propertyCards);
        }

        private void LayoutCards(IReadOnlyList<PlayerPropertyCardData> propertyCards)
        {
            sortedCards.Clear();

            if (propertyCards != null)
            {
                for (int i = 0; i < propertyCards.Count; i++)
                {
                    sortedCards.Add(propertyCards[i]);
                }
            }

            sortedCards.Sort(CompareCards);
            BuildGroups();

            float cardWidth = config.propertyCardWidth;
            float cardGap = config.propertyCardGap;
            float groupGap = config.propertyGroupGap;
            float bandLeft = metrics.GetAssetBandLeftX(config.propertyBandLeftMargin);
            float bandRight = metrics.GetAssetBandRightX(
                config.banknoteWidth,
                config.pileColumnRightMargin,
                config.pilePadWidth,
                config.propertyBandRightGap);
            float bandCenter = (bandLeft + bandRight) * 0.5f;
            float bandWidth = Mathf.Max(0f, bandRight - bandLeft);

            var rowUsed = new bool[MaxRows];
            var rowTotals = new float[MaxRows];
            int row = 0;
            float rowWidth = 0f;

            for (int i = 0; i < groups.Count; i++)
            {
                CardGroup group = groups[i];
                group.Width = group.Count * cardWidth + (group.Count - 1) * cardGap;

                float advance = (rowWidth > 0f ? groupGap : 0f) + group.Width;

                if (rowWidth > 0f && rowWidth + advance > bandWidth)
                {
                    row = Mathf.Min(row + 1, MaxRows - 1);
                    rowWidth = 0f;
                    advance = group.Width;
                }

                group.Row = row;
                rowUsed[row] = true;
                rowTotals[row] += advance;
                rowWidth += advance;

                if (rowWidth > bandWidth + 0.001f)
                {
                    Debug.LogWarning(
                        $"[{nameof(PlayerAssetBandView)}] Colour group {group.ColorGroup} overflows the asset band " +
                        $"({rowWidth:0.00} > {bandWidth:0.00}).");
                }
            }

            int rowCount = rowUsed[0] ? (rowUsed[1] ? 2 : 1) : 0;

            var rowX = new float[MaxRows];

            for (int r = 0; r < MaxRows; r++)
            {
                rowX[r] = bandCenter - rowTotals[r] * 0.5f;
            }

            foreach (PlayerPropertyCardView card in cardsBySpace.Values)
            {
                card.SetActive(false);
            }

            for (int i = 0; i < groups.Count; i++)
            {
                CardGroup group = groups[i];
                group.X = rowX[group.Row];
                rowX[group.Row] += group.Width + groupGap;

                float rowZ = metrics.GetPropertyRowCenterZ(
                    group.Row,
                    rowCount,
                    config.propertyCardDepth,
                    config.propertyRowGap,
                    config.propertyBandFrontInset,
                    config.propertyBandRearInset);

                float x = group.X;

                for (int cardIndex = group.Start; cardIndex < group.Start + group.Count; cardIndex++)
                {
                    PlayerPropertyCardData data = sortedCards[cardIndex];
                    PlayerPropertyCardView card = GetOrCreateCard(data.SpaceIndex);

                    card.SetActive(true);
                    card.Apply(data);
                    card.Root.localPosition = new Vector3(
                        x + cardWidth * 0.5f,
                        config.zonePlateHeight * 0.5f + 0.002f,
                        rowZ);

                    x += cardWidth + cardGap;
                }

                PositionGroupBar(i, group, rowZ);
            }

            for (int i = groups.Count; i < groupBars.Count; i++)
            {
                groupBars[i].SetActive(false);
            }
        }

        private void BuildGroups()
        {
            groups.Clear();

            for (int i = 0; i < sortedCards.Count; i++)
            {
                PlayerPropertyCardData data = sortedCards[i];

                if (groups.Count == 0 || groups[groups.Count - 1].ColorGroup != data.ColorGroup)
                {
                    groups.Add(new CardGroup
                    {
                        ColorGroup = data.ColorGroup,
                        Color = data.GroupColor,
                        Start = i
                    });
                }

                groups[groups.Count - 1].Count++;
            }
        }

        private void PositionGroupBar(int index, CardGroup group, float rowZ)
        {
            EnsureGroupBars(index + 1);

            GameObject bar = groupBars[index];
            bar.SetActive(true);
            bar.transform.localPosition = new Vector3(
                group.X + group.Width * 0.5f,
                config.zonePlateHeight * 0.5f + 0.007f,
                rowZ - config.propertyCardDepth * 0.5f - config.propertyGroupBarGap -
                config.propertyGroupBarDepth * 0.5f);
            bar.transform.localScale = new Vector3(
                group.Width,
                0.012f,
                config.propertyGroupBarDepth);

            Renderer renderer = bar.GetComponent<Renderer>();

            if (renderer != null)
            {
                block.SetColor(BaseColorId, group.Color);
                block.SetColor(ColorId, group.Color);
                renderer.SetPropertyBlock(block);
            }
        }

        private PlayerPropertyCardView GetOrCreateCard(int spaceIndex)
        {
            if (cardsBySpace.TryGetValue(spaceIndex, out PlayerPropertyCardView card))
            {
                return card;
            }

            card = new PlayerPropertyCardView(root.transform, pawnSlot, config, font, surfaceMaterial);
            cardsBySpace.Add(spaceIndex, card);
            return card;
        }

        private void EnsureGroupBars(int count)
        {
            while (groupBars.Count < count)
            {
                GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                bar.name = $"GroupBar_{groupBars.Count}";
                bar.transform.SetParent(root.transform, false);

                Collider collider = bar.GetComponent<Collider>();

                if (collider != null)
                {
                    if (Application.isPlaying)
                    {
                        Object.Destroy(collider);
                    }
                    else
                    {
                        Object.DestroyImmediate(collider);
                    }
                }

                Renderer renderer = bar.GetComponent<Renderer>();

                if (renderer != null && surfaceMaterial != null)
                {
                    renderer.sharedMaterial = surfaceMaterial;
                }

                groupBars.Add(bar);
            }
        }

        private static int CompareCards(PlayerPropertyCardData left, PlayerPropertyCardData right)
        {
            int groupComparison = left.ColorGroup.CompareTo(right.ColorGroup);
            return groupComparison != 0
                ? groupComparison
                : left.SpaceIndex.CompareTo(right.SpaceIndex);
        }
    }
}
