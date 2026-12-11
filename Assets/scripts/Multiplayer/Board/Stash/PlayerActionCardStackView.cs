using System.Collections.Generic;
using MonopolyGame.Cards;
using TMPro;
using UnityEngine;

namespace MonopolyGame.Stash
{
    // Face-down action cards on a player's stash plate. The hand is hidden
    // information, so the table only ever shows card backs plus the count.
    internal sealed class PlayerActionCardStackView
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private readonly GameObject root;
        private readonly Transform cardsRoot;
        private readonly TMP_Text countLabel;
        private readonly List<GameObject> cards = new List<GameObject>();
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        private readonly PlayerStashVisualConfig config;
        private readonly Material surfaceMaterial;
        private readonly StashAssetHitTarget hitTarget;
        private readonly int pawnSlot;

        public PlayerActionCardStackView(
            Transform parent,
            Vector3 localPosition,
            int pawnSlot,
            PlayerStashVisualConfig config,
            TMP_FontAsset font,
            Material surfaceMaterial)
        {
            this.config = config;
            this.surfaceMaterial = surfaceMaterial;
            this.pawnSlot = pawnSlot;

            root = new GameObject("ActionCardStack");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = localPosition;

            CreateBox(
                root.transform,
                "Pad",
                new Vector3(0f, 0.005f, 0f),
                new Vector3(config.actionStackPadWidth, 0.01f, config.actionStackPadDepth),
                surfaceMaterial);

            cardsRoot = new GameObject("Cards").transform;
            cardsRoot.SetParent(root.transform, false);

            countLabel = CreateLabel(root.transform, font);
            countLabel.transform.localPosition = new Vector3(
                config.actionStackPadWidth * 0.5f + config.actionStackLabelGap + config.actionStackLabelWidth * 0.5f,
                0.012f,
                0f);

            var hitCollider = root.AddComponent<BoxCollider>();
            hitCollider.size = new Vector3(
                config.actionStackPadWidth + config.actionStackLabelGap + config.actionStackLabelWidth,
                0.12f,
                config.actionStackPadDepth);
            hitCollider.center = new Vector3(
                (config.actionStackLabelGap + config.actionStackLabelWidth) * 0.5f,
                0.05f,
                0f);
            hitTarget = root.AddComponent<StashAssetHitTarget>();

            root.SetActive(false);
        }

        public int CardCount { get; private set; }

        public void SetCount(int count)
        {
            CardCount = Mathf.Max(0, count);
            hitTarget.ConfigureActionStack(pawnSlot, CardCount);

            int visibleCards = Mathf.Min(CardCount, ActionCardHand.DefaultCapacity);
            EnsureCards(visibleCards);

            float step = config.actionStackCardThickness + config.actionStackCardGap;

            for (int i = 0; i < cards.Count; i++)
            {
                bool visible = i < visibleCards;
                cards[i].SetActive(visible);

                if (visible)
                {
                    cards[i].transform.localPosition = new Vector3(
                        0f,
                        0.01f + config.actionStackCardThickness * 0.5f + i * step,
                        0f);
                }
            }

            countLabel.text = CardCount > 0 ? $"ACTION\n×{CardCount}" : string.Empty;
            countLabel.ForceMeshUpdate();
            root.SetActive(CardCount > 0);
        }

        private void EnsureCards(int count)
        {
            while (cards.Count < count)
            {
                GameObject card = CreateBox(
                    cardsRoot,
                    $"Card_{cards.Count:00}",
                    Vector3.zero,
                    new Vector3(
                        config.actionStackCardWidth,
                        config.actionStackCardThickness,
                        config.actionStackCardDepth),
                    surfaceMaterial);

                SetRendererColor(card.GetComponent<Renderer>(), config.actionCardBackColor);
                cards.Add(card);
            }
        }

        private TMP_Text CreateLabel(Transform parent, TMP_FontAsset font)
        {
            var labelObject = new GameObject("CountLabel", typeof(RectTransform), typeof(TextMeshPro));
            labelObject.transform.SetParent(parent, false);
            labelObject.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            var label = labelObject.GetComponent<TextMeshPro>();

            if (font != null)
            {
                label.font = font;
            }

            label.text = string.Empty;
            label.fontSize = 2.4f;
            label.enableAutoSizing = true;
            label.fontSizeMin = 0.8f;
            label.fontSizeMax = 2.4f;
            label.alignment = TextAlignmentOptions.Left;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.raycastTarget = false;
            label.color = Color.white;
            label.rectTransform.sizeDelta = new Vector2(
                config.actionStackLabelWidth,
                config.actionStackPadDepth * 0.8f);
            return label;
        }

        private static GameObject CreateBox(
            Transform parent,
            string boxName,
            Vector3 localPosition,
            Vector3 localScale,
            Material material)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = boxName;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = localPosition;
            box.transform.localScale = localScale;

            Collider collider = box.GetComponent<Collider>();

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

            if (material != null)
            {
                Renderer renderer = box.GetComponent<Renderer>();

                if (renderer != null)
                {
                    renderer.sharedMaterial = material;
                }
            }

            return box;
        }

        private void SetRendererColor(Renderer renderer, Color color)
        {
            if (renderer == null)
            {
                return;
            }

            block.SetColor(BaseColorId, color);
            block.SetColor(ColorId, color);
            renderer.SetPropertyBlock(block);
        }
    }
}
