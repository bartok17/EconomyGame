using System;
using System.Collections;
using System.Collections.Generic;
using EconomyGame.Board;
using EconomyGame.DesignSystem;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace EconomyGame.Multiplayer.Gameplay
{
    public sealed class TileDetailsView : MonoBehaviour
    {
        private const float PanelWidth = 420f;
        private const float PanelHeight = 600f;
        private const float EdgeMargin = 24f;
        private const float PanelTopOffset = 128f;
        private const float HiddenX = PanelWidth + EdgeMargin;
        private const float SlideSpeed = 14f;
        private const int MaxRentRows = PropertyBuildingRules.HotelLevel + 1;

        private RectTransform panelRoot;
        private RectTransform tabRoot;
        private CanvasGroup panelCanvasGroup;
        private Image accentStrip;
        private Image iconImage;
        private TextMeshProUGUI titleText;
        private TextMeshProUGUI typeText;
        private TextMeshProUGUI descriptionText;
        private TextMeshProUGUI factsText;
        private RectTransform factsSection;
        private RectTransform rentSection;
        private TextMeshProUGUI ownerText;
        private RectTransform currentPayRoot;
        private TextMeshProUGUI currentPayText;
        private TextMeshProUGUI statusText;
        private RectTransform actionsRow;
        private Button buildButton;
        private Button sellButton;
        private Button sellPropertyButton;
        private TextMeshProUGUI buildLabel;
        private TextMeshProUGUI sellLabel;
        private TextMeshProUGUI sellPropertyLabel;
        private readonly List<RentRowView> rentRows = new List<RentRowView>();
        private Action hideRequested;
        private Action unhideRequested;
        private Action buildRequested;
        private Action sellRequested;
        private Action sellPropertyRequested;
        private Coroutine slideRoutine;
        private bool isHidden;
        private bool isBuilt;

        public bool IsHidden => isHidden;
        public bool IsBuilt => isBuilt;

        public void Initialize(
            Transform parent,
            Action onHide,
            Action onUnhide,
            Action onBuild,
            Action onSell,
            Action onSellProperty)
        {
            hideRequested = onHide;
            unhideRequested = onUnhide;
            buildRequested = onBuild;
            sellRequested = onSell;
            sellPropertyRequested = onSellProperty;

            if (isBuilt || parent == null)
            {
                return;
            }

            BuildUi(parent);
        }

        public void Render(TileDetailsModel model)
        {
            if (!isBuilt)
            {
                return;
            }

            if (model == null)
            {
                model = new TileDetailsModel();
            }

            titleText.text = model.Title;
            typeText.text = model.TypeLabel;
            descriptionText.text = model.Description;
            accentStrip.color = model.AccentColor;
            iconImage.color = model.AccentColor;

            factsText.text = string.Join("\n", model.Facts);
            factsSection.gameObject.SetActive(model.Facts.Count > 0);

            ownerText.text = model.OwnerLine;
            ownerText.gameObject.SetActive(!string.IsNullOrEmpty(model.OwnerLine));

            RenderRentRows(model.RentRows);
            rentSection.gameObject.SetActive(model.RentRows.Count > 0);

            currentPayText.text = model.CurrentPay;
            currentPayRoot.gameObject.SetActive(!string.IsNullOrEmpty(model.CurrentPay));

            statusText.text = model.StatusLine;
            statusText.gameObject.SetActive(!string.IsNullOrEmpty(model.StatusLine));

            UIStyleSheet sheet = UIStyleSheetLocator.Instance;

            if (sheet != null)
            {
                statusText.color = sheet.GetTextColor(model.StatusIsPositive ? TextStyle.Success : TextStyle.Warning);
            }

            actionsRow.gameObject.SetActive(model.ShowActions);

            if (model.ShowActions)
            {
                SetButtonLabel(buildLabel, model.BuildLabel);
                SetButtonLabel(sellLabel, model.SellLabel);
                SetButtonLabel(sellPropertyLabel, model.SellPropertyLabel);
                buildButton.interactable = model.BuildInteractable;
                sellButton.interactable = model.SellInteractable;
                sellPropertyButton.interactable = model.SellPropertyInteractable;
            }
        }

        public void Show(bool instant = false)
        {
            if (!isBuilt)
            {
                return;
            }

            isHidden = false;
            panelRoot.gameObject.SetActive(true);
            tabRoot.gameObject.SetActive(false);
            panelCanvasGroup.blocksRaycasts = true;
            panelCanvasGroup.interactable = true;
            MoveTo(-EdgeMargin, instant);
        }

        public void Hide(bool instant = false)
        {
            if (!isBuilt)
            {
                return;
            }

            isHidden = true;
            panelRoot.gameObject.SetActive(true);
            tabRoot.gameObject.SetActive(true);
            panelCanvasGroup.blocksRaycasts = false;
            panelCanvasGroup.interactable = false;
            MoveTo(HiddenX, instant);
        }

        public void ShowTabOnly()
        {
            Hide(instant: true);
        }

        public void Close()
        {
            if (!isBuilt)
            {
                return;
            }

            isHidden = false;
            StopSlide();
            panelRoot.gameObject.SetActive(false);
            tabRoot.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            StopSlide();

            if (panelRoot != null)
            {
                Destroy(panelRoot.gameObject);
            }

            if (tabRoot != null)
            {
                Destroy(tabRoot.gameObject);
            }
        }

        private void MoveTo(float targetX, bool instant)
        {
            if (instant)
            {
                StopSlide();
                SetPanelX(targetX);
                return;
            }

            StopSlide();
            slideRoutine = StartCoroutine(SlideTo(targetX));
        }

        private void StopSlide()
        {
            if (slideRoutine == null)
            {
                return;
            }

            StopCoroutine(slideRoutine);
            slideRoutine = null;
        }

        private IEnumerator SlideTo(float targetX)
        {
            while (Mathf.Abs(panelRoot.anchoredPosition.x - targetX) > 0.5f)
            {
                float x = Mathf.Lerp(
                    panelRoot.anchoredPosition.x,
                    targetX,
                    1f - Mathf.Exp(-SlideSpeed * Time.unscaledDeltaTime));
                SetPanelX(x);
                yield return null;
            }

            SetPanelX(targetX);
            slideRoutine = null;
        }

        private void SetPanelX(float x)
        {
            Vector2 position = panelRoot.anchoredPosition;
            position.x = x;
            panelRoot.anchoredPosition = position;
        }

        private void BuildUi(Transform parent)
        {
            UIStyleSheet sheet = UIStyleSheetLocator.Instance;

            var panelObject = new GameObject("TileDetailsPanel", typeof(RectTransform));
            panelRoot = (RectTransform)panelObject.transform;
            panelRoot.SetParent(parent, false);
            panelRoot.SetAsFirstSibling();
            panelRoot.anchorMin = new Vector2(1f, 1f);
            panelRoot.anchorMax = new Vector2(1f, 1f);
            panelRoot.pivot = new Vector2(1f, 1f);
            panelRoot.anchoredPosition = new Vector2(-EdgeMargin, -PanelTopOffset);
            panelRoot.sizeDelta = new Vector2(PanelWidth, PanelHeight);

            var background = panelObject.AddComponent<Image>();
            background.color = sheet != null
                ? sheet.GetImageColor(ImageRole.PanelBackground)
                : new Color(0.08f, 0.10f, 0.13f, 0.92f);

            panelCanvasGroup = panelObject.AddComponent<CanvasGroup>();

            var vertical = panelObject.AddComponent<VerticalLayoutGroup>();
            vertical.padding = new RectOffset(16, 16, 10, 12);
            vertical.spacing = 8f;
            vertical.childAlignment = TextAnchor.UpperCenter;
            vertical.childControlWidth = true;
            vertical.childControlHeight = true;
            vertical.childForceExpandWidth = true;
            vertical.childForceExpandHeight = false;

            accentStrip = CreateImage(panelRoot, "Accent", Color.white);
            accentStrip.raycastTarget = false;
            var accentElement = accentStrip.gameObject.AddComponent<LayoutElement>();
            accentElement.minHeight = 4f;
            accentElement.preferredHeight = 4f;

            BuildHeader(sheet);
            BuildScrollBody(sheet);
            BuildActions();
            BuildTab(sheet);

            panelObject.SetActive(false);
            tabRoot.gameObject.SetActive(false);
            isBuilt = true;
        }

        private void BuildHeader(UIStyleSheet sheet)
        {
            RectTransform header = CreateChild(panelRoot, "Header");
            var headerElement = header.gameObject.AddComponent<LayoutElement>();
            // LayoutElement outranks the HorizontalLayoutGroup, so a fixed preferred
            // height would clip wrapped titles instead of letting the header grow.
            headerElement.minHeight = 72f;

            var horizontal = header.gameObject.AddComponent<HorizontalLayoutGroup>();
            horizontal.spacing = 12f;
            horizontal.childAlignment = TextAnchor.MiddleLeft;
            horizontal.childControlWidth = true;
            horizontal.childControlHeight = true;
            horizontal.childForceExpandWidth = false;
            horizontal.childForceExpandHeight = false;

            RectTransform iconRoot = CreateChild(header, "Icon");
            var iconElement = iconRoot.gameObject.AddComponent<LayoutElement>();
            iconElement.minWidth = 64f;
            iconElement.preferredWidth = 64f;
            iconElement.minHeight = 64f;
            iconElement.preferredHeight = 64f;
            iconImage = iconRoot.gameObject.AddComponent<Image>();
            iconImage.raycastTarget = false;

            RectTransform titleBlock = CreateChild(header, "TitleBlock");
            var titleElement = titleBlock.gameObject.AddComponent<LayoutElement>();
            titleElement.flexibleWidth = 1f;
            titleElement.minWidth = 150f;

            var titleLayout = titleBlock.gameObject.AddComponent<VerticalLayoutGroup>();
            titleLayout.spacing = 2f;
            titleLayout.childAlignment = TextAnchor.MiddleLeft;
            titleLayout.childControlWidth = true;
            titleLayout.childControlHeight = true;
            titleLayout.childForceExpandWidth = true;
            titleLayout.childForceExpandHeight = false;

            titleText = CreateText(titleBlock, "Title", TextStyle.Heading);
            titleText.text = "Tile";
            typeText = CreateText(titleBlock, "Type", TextStyle.Caption);

            CreateButton(header, "Hide", "Hide", ButtonRole.Neutral, new Vector2(64f, 30f), HandleHideClicked);
        }

        private void BuildScrollBody(UIStyleSheet sheet)
        {
            RectTransform scrollRoot = CreateChild(panelRoot, "Scroll");
            var scrollElement = scrollRoot.gameObject.AddComponent<LayoutElement>();
            scrollElement.flexibleHeight = 1f;
            scrollElement.minHeight = 220f;

            var scrollImage = scrollRoot.gameObject.AddComponent<Image>();
            scrollImage.color = new Color(0f, 0f, 0f, 0f);

            var scrollRect = scrollRoot.gameObject.AddComponent<ScrollRect>();
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.movementType = ScrollRect.MovementType.Clamped;
            scrollRect.scrollSensitivity = 30f;

            RectTransform viewport = CreateChild(scrollRoot, "Viewport");
            viewport.anchorMin = Vector2.zero;
            viewport.anchorMax = Vector2.one;
            viewport.offsetMin = Vector2.zero;
            viewport.offsetMax = new Vector2(-10f, 0f);
            viewport.gameObject.AddComponent<RectMask2D>();
            scrollRect.viewport = viewport;

            RectTransform content = CreateChild(viewport, "Content");
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;

            var contentLayout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            contentLayout.padding = new RectOffset(2, 2, 2, 2);
            contentLayout.spacing = 10f;
            contentLayout.childAlignment = TextAnchor.UpperLeft;
            contentLayout.childControlWidth = true;
            contentLayout.childControlHeight = true;
            contentLayout.childForceExpandWidth = true;
            contentLayout.childForceExpandHeight = false;

            var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scrollRect.content = content;

            CreateSectionLabel(content, "Description");
            descriptionText = CreateText(content, "DescriptionText", TextStyle.Body);

            factsSection = CreateSection(content, "FactsSection", "Details");
            factsText = CreateText(factsSection, "Facts", TextStyle.Caption);

            ownerText = CreateText(content, "Owner", TextStyle.Caption);

            currentPayRoot = CreateChild(content, "CurrentPay");
            var payImage = currentPayRoot.gameObject.AddComponent<Image>();
            payImage.color = sheet != null
                ? sheet.GetImageColor(ImageRole.CardSurface)
                : new Color(0.14f, 0.16f, 0.20f, 0.92f);
            payImage.raycastTarget = false;

            var payLayout = currentPayRoot.gameObject.AddComponent<VerticalLayoutGroup>();
            payLayout.padding = new RectOffset(12, 12, 8, 8);
            payLayout.childControlWidth = true;
            payLayout.childControlHeight = true;
            payLayout.childForceExpandWidth = true;
            payLayout.childForceExpandHeight = false;

            currentPayText = CreateText(currentPayRoot, "PayText", TextStyle.Accent);

            rentSection = CreateSection(content, "RentSection", "Rent");
            RectTransform rentRowsRoot = CreateChild(rentSection, "RentRows");
            var rentRowsLayout = rentRowsRoot.gameObject.AddComponent<VerticalLayoutGroup>();
            rentRowsLayout.spacing = 2f;
            rentRowsLayout.childAlignment = TextAnchor.UpperLeft;
            rentRowsLayout.childControlWidth = true;
            rentRowsLayout.childControlHeight = true;
            rentRowsLayout.childForceExpandWidth = true;
            rentRowsLayout.childForceExpandHeight = false;

            for (int i = 0; i < MaxRentRows; i++)
            {
                rentRows.Add(CreateRentRow(rentRowsRoot));
            }

            BuildScrollbar(scrollRect, scrollRoot, sheet);
        }

        private void BuildScrollbar(ScrollRect scrollRect, RectTransform scrollRoot, UIStyleSheet sheet)
        {
            RectTransform scrollbarRoot = CreateChild(scrollRoot, "Scrollbar");
            scrollbarRoot.anchorMin = new Vector2(1f, 0f);
            scrollbarRoot.anchorMax = new Vector2(1f, 1f);
            scrollbarRoot.pivot = new Vector2(1f, 0.5f);
            scrollbarRoot.sizeDelta = new Vector2(6f, 0f);
            scrollbarRoot.anchoredPosition = Vector2.zero;

            var trackImage = scrollbarRoot.gameObject.AddComponent<Image>();
            trackImage.color = sheet != null
                ? sheet.GetImageColor(ImageRole.ScrollbarTrack)
                : new Color(0.10f, 0.12f, 0.15f, 0.60f);

            var scrollbar = scrollbarRoot.gameObject.AddComponent<Scrollbar>();
            scrollbar.direction = Scrollbar.Direction.BottomToTop;

            RectTransform slidingArea = CreateChild(scrollbarRoot, "Sliding Area");
            slidingArea.anchorMin = Vector2.zero;
            slidingArea.anchorMax = Vector2.one;
            slidingArea.offsetMin = Vector2.zero;
            slidingArea.offsetMax = Vector2.zero;

            RectTransform handle = CreateChild(slidingArea, "Handle");
            handle.anchorMin = Vector2.zero;
            handle.anchorMax = Vector2.one;
            handle.offsetMin = Vector2.zero;
            handle.offsetMax = Vector2.zero;

            var handleImage = handle.gameObject.AddComponent<Image>();
            handleImage.color = sheet != null
                ? sheet.GetImageColor(ImageRole.ScrollbarHandle)
                : new Color(0.45f, 0.48f, 0.55f, 0.90f);

            scrollbar.handleRect = handle;
            scrollbar.targetGraphic = handleImage;
            scrollRect.verticalScrollbar = scrollbar;
            scrollRect.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        }

        private void BuildActions()
        {
            RectTransform actionsRoot = CreateChild(panelRoot, "Actions");
            var actionsLayout = actionsRoot.gameObject.AddComponent<VerticalLayoutGroup>();
            actionsLayout.spacing = 6f;
            actionsLayout.childControlWidth = true;
            actionsLayout.childControlHeight = true;
            actionsLayout.childForceExpandWidth = true;
            actionsLayout.childForceExpandHeight = false;

            statusText = CreateText(actionsRoot, "Status", TextStyle.Warning);
            var statusElement = statusText.gameObject.AddComponent<LayoutElement>();
            statusElement.minHeight = 34f;

            actionsRow = CreateChild(actionsRoot, "Buttons");
            var rowElement = actionsRow.gameObject.AddComponent<LayoutElement>();
            rowElement.minHeight = 38f;

            var rowLayout = actionsRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            rowLayout.spacing = 8f;
            rowLayout.childAlignment = TextAnchor.MiddleCenter;
            rowLayout.childControlWidth = true;
            rowLayout.childControlHeight = true;
            rowLayout.childForceExpandWidth = true;
            rowLayout.childForceExpandHeight = false;

            buildButton = CreateButton(actionsRow, "Build", "Build", ButtonRole.Primary, new Vector2(118f, 38f), HandleBuildClicked, 14f);
            buildLabel = buildButton.GetComponentInChildren<TextMeshProUGUI>();
            sellButton = CreateButton(actionsRow, "Sell", "Sell", ButtonRole.Danger, new Vector2(118f, 38f), HandleSellClicked, 14f);
            sellLabel = sellButton.GetComponentInChildren<TextMeshProUGUI>();
            sellPropertyButton = CreateButton(actionsRow, "SellProperty", "Sell deed", ButtonRole.Danger, new Vector2(118f, 38f), HandleSellPropertyClicked, 14f);
            sellPropertyLabel = sellPropertyButton.GetComponentInChildren<TextMeshProUGUI>();

            actionsRow.gameObject.SetActive(false);
            statusText.gameObject.SetActive(false);
        }

        private void BuildTab(UIStyleSheet sheet)
        {
            var tabObject = new GameObject("TileDetailsTab", typeof(RectTransform));
            tabRoot = (RectTransform)tabObject.transform;
            tabRoot.SetParent(panelRoot.parent, false);
            tabRoot.SetAsFirstSibling();
            tabRoot.anchorMin = new Vector2(1f, 0.5f);
            tabRoot.anchorMax = new Vector2(1f, 0.5f);
            tabRoot.pivot = new Vector2(1f, 0.5f);
            tabRoot.anchoredPosition = Vector2.zero;
            tabRoot.sizeDelta = new Vector2(34f, 140f);

            var image = tabObject.AddComponent<Image>();
            image.color = sheet != null
                ? sheet.GetImageColor(ImageRole.CardSurface)
                : new Color(0.14f, 0.16f, 0.20f, 0.92f);

            var button = tabObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(HandleUnhideClicked);

            TextMeshProUGUI label = CreateText(tabRoot, "Label", TextStyle.Body);
            label.text = "T\nI\nL\nE";
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.NoWrap;

            RectTransform labelRect = (RectTransform)label.transform;
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = Vector2.zero;
            labelRect.offsetMax = Vector2.zero;
        }

        private void RenderRentRows(IReadOnlyList<TileRentRow> rows)
        {
            UIStyleSheet sheet = UIStyleSheetLocator.Instance;
            int count = rows != null ? rows.Count : 0;

            for (int i = 0; i < rentRows.Count; i++)
            {
                RentRowView row = rentRows[i];
                bool active = i < count;
                row.Root.gameObject.SetActive(active);

                if (!active)
                {
                    continue;
                }

                TileRentRow data = rows[i];
                row.Label.text = data.Label;
                row.Amount.text = data.Amount.ToString();
                row.Background.color = data.IsCurrent
                    ? (sheet != null
                        ? sheet.GetImageColor(ImageRole.CardSurface)
                        : new Color(0.14f, 0.16f, 0.20f, 0.92f))
                    : new Color(0f, 0f, 0f, 0f);

                FontStyles fontStyle = data.IsCurrent ? FontStyles.Bold : FontStyles.Normal;
                row.Label.fontStyle = fontStyle;
                row.Amount.fontStyle = fontStyle;

                if (sheet != null)
                {
                    row.Label.color = sheet.GetTextColor(data.IsCurrent ? TextStyle.Body : TextStyle.Caption);
                    row.Amount.color = sheet.GetTextColor(TextStyle.Property);
                }
            }
        }

        private RentRowView CreateRentRow(Transform parent)
        {
            RectTransform root = CreateChild(parent, "RentRow");
            var element = root.gameObject.AddComponent<LayoutElement>();
            element.minHeight = 24f;
            element.preferredHeight = 24f;

            var background = root.gameObject.AddComponent<Image>();
            background.color = new Color(0f, 0f, 0f, 0f);
            background.raycastTarget = false;

            var layout = root.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 8f;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            TextMeshProUGUI label = CreateText(root, "Label", TextStyle.Caption);
            var labelElement = label.gameObject.AddComponent<LayoutElement>();
            labelElement.flexibleWidth = 1f;

            TextMeshProUGUI amount = CreateText(root, "Amount", TextStyle.Property);
            amount.alignment = TextAlignmentOptions.Right;
            var amountElement = amount.gameObject.AddComponent<LayoutElement>();
            amountElement.minWidth = 60f;
            amountElement.preferredWidth = 60f;

            return new RentRowView(root, background, label, amount);
        }

        private static RectTransform CreateSection(Transform parent, string sectionName, string label)
        {
            RectTransform section = CreateChild(parent, sectionName);
            var layout = section.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 4f;
            layout.childAlignment = TextAnchor.UpperLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            CreateSectionLabel(section, label);
            return section;
        }

        private static TextMeshProUGUI CreateSectionLabel(Transform parent, string label)
        {
            TextMeshProUGUI text = CreateText(parent, $"{label}Label", TextStyle.Caption);
            text.text = label.ToUpperInvariant();
            text.fontStyle = FontStyles.Bold;

            UIStyleSheet sheet = UIStyleSheetLocator.Instance;

            if (sheet != null)
            {
                text.color = sheet.GetTextColor(TextStyle.Muted);
            }

            var element = text.gameObject.AddComponent<LayoutElement>();
            element.minHeight = 18f;
            return text;
        }

        private static void SetButtonLabel(TextMeshProUGUI label, string value)
        {
            if (label != null)
            {
                label.text = value ?? string.Empty;
            }
        }

        private void HandleHideClicked()
        {
            hideRequested?.Invoke();
        }

        private void HandleUnhideClicked()
        {
            unhideRequested?.Invoke();
        }

        private void HandleBuildClicked()
        {
            buildRequested?.Invoke();
        }

        private void HandleSellClicked()
        {
            sellRequested?.Invoke();
        }

        private void HandleSellPropertyClicked()
        {
            sellPropertyRequested?.Invoke();
        }

        private static RectTransform CreateChild(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.sizeDelta = Vector2.zero;
            return rect;
        }

        private static TextMeshProUGUI CreateText(Transform parent, string name, TextStyle style)
        {
            RectTransform row = CreateChild(parent, name);
            var text = row.gameObject.AddComponent<TextMeshProUGUI>();
            UIStyleSheet sheet = UIStyleSheetLocator.Instance;

            if (sheet != null)
            {
                sheet.ApplyTextStyle(text, style);
            }

            text.text = string.Empty;
            text.alignment = TextAlignmentOptions.Left;
            text.textWrappingMode = TextWrappingModes.Normal;
            text.raycastTarget = false;
            text.margin = new Vector4(2f, 2f, 2f, 2f);
            return text;
        }

        private static Image CreateImage(Transform parent, string name, Color color)
        {
            RectTransform rect = CreateChild(parent, name);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            return image;
        }

        private static Button CreateButton(
            Transform parent,
            string name,
            string label,
            ButtonRole role,
            Vector2 size,
            UnityAction onClick,
            float fontSize = 0f)
        {
            UIStyleSheet sheet = UIStyleSheetLocator.Instance;

            RectTransform rect = CreateChild(parent, name);

            var element = rect.gameObject.AddComponent<LayoutElement>();
            element.minWidth = size.x;
            element.preferredWidth = size.x;
            element.minHeight = size.y;
            element.preferredHeight = size.y;

            var image = rect.gameObject.AddComponent<Image>();
            image.color = sheet != null ? sheet.GetButtonColor(role) : Color.gray;

            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;

            if (onClick != null)
            {
                button.onClick.AddListener(onClick);
            }

            RectTransform textRect = CreateChild(rect, "Text");
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;

            var text = textRect.gameObject.AddComponent<TextMeshProUGUI>();
            text.text = label;
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Overflow;
            text.raycastTarget = false;
            text.color = sheet != null ? sheet.ButtonTextColor : Color.white;
            text.fontSize = fontSize > 0f
                ? fontSize
                : sheet != null ? sheet.ButtonFontSize : 16f;

            if (sheet != null && sheet.DefaultFont != null)
            {
                text.font = sheet.DefaultFont;
                sheet.ApplyOutline(text);
            }

            return button;
        }

        private sealed class RentRowView
        {
            public RentRowView(RectTransform root, Image background, TextMeshProUGUI label, TextMeshProUGUI amount)
            {
                Root = root;
                Background = background;
                Label = label;
                Amount = amount;
            }

            public RectTransform Root { get; }
            public Image Background { get; }
            public TextMeshProUGUI Label { get; }
            public TextMeshProUGUI Amount { get; }
        }
    }
}
