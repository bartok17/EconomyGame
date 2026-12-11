using System.Collections.Generic;
using MonopolyGame.Board;
using TMPro;
using UnityEngine;

namespace MonopolyGame.Stash
{
    // One flat mini deed on a player's stash plate. Mirrors the board tile:
    // base tint, colour-group band, name, price, buildings and owner edge.
    // SpaceIndex + the root collider are the hooks for the future hover card.
    internal sealed class PlayerPropertyCardView
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private const int MaxHouses = 4;

        private readonly GameObject root;
        private readonly Renderer slabRenderer;
        private readonly Renderer groupRenderer;
        private readonly Renderer ownerRenderer;
        private readonly TMP_Text nameLabel;
        private readonly TMP_Text priceLabel;
        private readonly Transform buildingsRoot;
        private readonly List<GameObject> housePips = new List<GameObject>();
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        private readonly Color houseColor = new Color(0.88f, 0.86f, 0.78f);
        private readonly Color hotelColor = new Color(1f, 0.85f, 0.35f);
        private readonly Material surfaceMaterial;
        private readonly StashAssetHitTarget hitTarget;
        private readonly int pawnSlot;
        private GameObject hotelPip;

        public PlayerPropertyCardView(
            Transform parent,
            int pawnSlot,
            PlayerStashVisualConfig config,
            TMP_FontAsset font,
            Material surfaceMaterial)
        {
            this.surfaceMaterial = surfaceMaterial;
            this.pawnSlot = pawnSlot;
            float width = config.propertyCardWidth;
            float depth = config.propertyCardDepth;
            float halfThickness = config.propertyCardThickness * 0.5f;
            float surfaceY = config.propertyCardThickness;

            root = new GameObject("PropertyCard");
            root.transform.SetParent(parent, false);

            slabRenderer = CreateBoxRenderer(
                root.transform,
                "Slab",
                new Vector3(0f, halfThickness, 0f),
                new Vector3(width, config.propertyCardThickness, depth),
                surfaceMaterial);

            groupRenderer = CreateBoxRenderer(
                root.transform,
                "GroupBand",
                new Vector3(0f, surfaceY + 0.006f, depth * 0.5f - 0.06f),
                new Vector3(width - 0.04f, 0.012f, 0.12f),
                surfaceMaterial);

            ownerRenderer = CreateBoxRenderer(
                root.transform,
                "OwnerEdge",
                new Vector3(
                    0f,
                    surfaceY + 0.006f,
                    -depth * 0.5f + config.propertyOwnerStripDepth * 0.5f),
                new Vector3(width, 0.012f, config.propertyOwnerStripDepth),
                surfaceMaterial);

            nameLabel = CreateLabel(root.transform, font, "Name", new Vector2(width - 0.08f, 0.2f), 1.7f);
            nameLabel.transform.localPosition = new Vector3(
                0f,
                surfaceY + config.propertyCardTextHeight,
                0.07f);

            priceLabel = CreateLabel(root.transform, font, "Price", new Vector2(width - 0.08f, 0.16f), 1.3f);
            priceLabel.transform.localPosition = new Vector3(
                0f,
                surfaceY + config.propertyCardTextHeight,
                -0.10f);

            buildingsRoot = new GameObject("Buildings").transform;
            buildingsRoot.SetParent(root.transform, false);
            buildingsRoot.localPosition = new Vector3(0f, surfaceY + 0.002f, -depth * 0.5f + 0.08f);
            var hitCollider = root.AddComponent<BoxCollider>();
            hitCollider.size = new Vector3(width, 0.12f, depth);
            hitCollider.center = new Vector3(0f, 0.05f, 0f);
            hitTarget = root.AddComponent<StashAssetHitTarget>();

            root.SetActive(false);
        }

        public int SpaceIndex { get; private set; } = -1;

        public Transform Root => root.transform;

        public void SetActive(bool active)
        {
            root.SetActive(active);
        }

        public void Apply(PlayerPropertyCardData data)
        {
            SpaceIndex = data.SpaceIndex;
            hitTarget.ConfigureProperty(pawnSlot, data.SpaceIndex);

            SetRendererColor(slabRenderer, data.BaseTint);
            SetRendererColor(groupRenderer, data.GroupColor);
            SetRendererColor(ownerRenderer, data.OwnerColor);

            Color labelColor = GetReadableTextColor(data.BaseTint, data.TextColor);

            nameLabel.text = data.DisplayName;
            nameLabel.color = labelColor;
            nameLabel.ForceMeshUpdate();

            priceLabel.text = data.Price > 0 ? data.Price.ToString() : string.Empty;
            priceLabel.color = labelColor;
            priceLabel.ForceMeshUpdate();

            ApplyBuildings(data.Houses);
        }

        private void ApplyBuildings(int level)
        {
            int clamped = PropertyBuildingRules.ClampLevel(level);
            bool isHotel = PropertyBuildingRules.IsHotel(clamped);
            int houses = isHotel ? 0 : clamped;

            EnsureHousePips();
            EnsureHotelPip();

            for (int i = 0; i < housePips.Count; i++)
            {
                bool visible = i < houses;
                housePips[i].SetActive(visible);

                if (visible)
                {
                    housePips[i].transform.localPosition = new Vector3(
                        (i - (MaxHouses - 1) * 0.5f) * 0.105f,
                        0f,
                        0f);
                }
            }

            if (hotelPip != null)
            {
                hotelPip.SetActive(isHotel);
            }
        }

        private void EnsureHousePips()
        {
            while (housePips.Count < MaxHouses)
            {
                GameObject pip = CreatePip(
                    $"House_{housePips.Count}",
                    new Vector3(0.07f, 0.055f, 0.06f),
                    houseColor);
                housePips.Add(pip);
            }
        }

        private void EnsureHotelPip()
        {
            if (hotelPip == null)
            {
                hotelPip = CreatePip("Hotel", new Vector3(0.12f, 0.075f, 0.08f), hotelColor);
            }
        }

        private GameObject CreatePip(string pipName, Vector3 scale, Color color)
        {
            GameObject pip = CreateBox(
                buildingsRoot,
                pipName,
                new Vector3(0f, scale.y * 0.5f, 0f),
                scale,
                surfaceMaterial);

            SetRendererColor(pip.GetComponent<Renderer>(), color);
            return pip;
        }

        private TMP_Text CreateLabel(
            Transform parent,
            TMP_FontAsset font,
            string labelName,
            Vector2 size,
            float maxFontSize)
        {
            var labelObject = new GameObject(labelName, typeof(RectTransform), typeof(TextMeshPro));
            labelObject.transform.SetParent(parent, false);
            labelObject.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            var label = labelObject.GetComponent<TextMeshPro>();

            if (font != null)
            {
                label.font = font;
            }

            label.fontSize = maxFontSize;
            label.enableAutoSizing = true;
            label.fontSizeMin = 0.35f;
            label.fontSizeMax = maxFontSize;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.raycastTarget = false;
            label.rectTransform.sizeDelta = size;
            return label;
        }

        private static Renderer CreateBoxRenderer(
            Transform parent,
            string boxName,
            Vector3 localPosition,
            Vector3 localScale,
            Material material)
        {
            return CreateBox(parent, boxName, localPosition, localScale, material).GetComponent<Renderer>();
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

        private static Color GetReadableTextColor(Color background, Color fallback)
        {
            float luminance = 0.2126f * background.r + 0.7152f * background.g + 0.0722f * background.b;
            return luminance > 0.55f
                ? new Color(0.08f, 0.08f, 0.08f, fallback.a)
                : fallback;
        }
    }
}
