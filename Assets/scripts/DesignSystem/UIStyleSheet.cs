using UnityEngine;

namespace EconomyGame.DesignSystem
{
    public enum TextStyle
    {
        Title,
        Heading,
        Body,
        Caption,
        Muted,
        Accent,
        Success,
        Warning,
        Balance,
        Property,
        Dice,
        Error,
        Info
    }

    public enum ButtonRole
    {
        Primary,
        Danger,
        Success,
        Neutral
    }

    public enum ButtonSize
    {
        Standard,
        Wide,
        Compact
    }

    public enum ImageRole
    {
        PanelBackground,
        CardBackground,
        CardSurface,
        Overlay,
        Icon,
        InputBackground,
        DropdownBackground,
        DropdownItemBackground,
        DropdownItemHighlight,
        ScrollbarTrack,
        ScrollbarHandle,
        ErrorBanner
    }

    public enum PlayerColorRole
    {
        Player1,
        Player2,
        Player3,
        Player4
    }

    public enum SpacingScale
    {
        Tight,
        Normal,
        Loose,
        ExtraLoose
    }

    /// <summary>Central design-token store. Create via Assets → Create → Monopoly Game → UI Style Sheet.</summary>
    [CreateAssetMenu(menuName = "Monopoly Game/UI Style Sheet", fileName = "UIStyleSheet")]
    public sealed class UIStyleSheet : ScriptableObject
    {
        [Header("Font")]
        [SerializeField] private TMPro.TMP_FontAsset defaultFont;

        [Header("Text Colors")]
        [SerializeField] private Color titleColor   = new(0.96f, 0.90f, 0.62f);
        [SerializeField] private Color headingColor  = Color.white;
        [SerializeField] private Color bodyColor     = Color.white;
        [SerializeField] private Color captionColor  = new(0.82f, 0.82f, 0.82f);
        [SerializeField] private Color mutedColor    = new(0.65f, 0.65f, 0.65f);
        [SerializeField] private Color accentColor   = new(0.80f, 0.88f, 1.00f);
        [SerializeField] private Color successColor  = new(0.76f, 1.00f, 0.76f);
        [SerializeField] private Color warningColor  = new(1.00f, 0.86f, 0.58f);
        [SerializeField] private Color balanceColor  = new(0.76f, 1.00f, 0.76f);
        [SerializeField] private Color propertyColor = new(0.90f, 0.86f, 0.72f);
        [SerializeField] private Color diceColor     = new(0.90f, 0.92f, 0.78f);

        [Header("Notification Colors")]
        [SerializeField] private Color infoNotificationColor    = new(0.52f, 0.73f, 0.94f);
        [SerializeField] private Color errorNotificationColor   = new(0.94f, 0.35f, 0.35f);

        [Header("Input Colors")]
        [SerializeField] private Color inputTextColor        = new(1.00f, 1.00f, 1.00f);
        [SerializeField] private Color inputPlaceholderColor = new(0.65f, 0.65f, 0.65f, 0.80f);
        [SerializeField] private Color caretColor            = new(1.00f, 1.00f, 1.00f);
        [SerializeField] private Color selectionColor        = new(0.22f, 0.52f, 0.92f, 0.35f);

        [Header("Widget Colors")]
        [SerializeField] private Color toggleCheckmarkColor     = new(0.76f, 1.00f, 0.76f);
        [SerializeField] private Color dropdownArrowColor       = new(0.82f, 0.82f, 0.82f);
        [SerializeField] private float buttonDisabledMultiplier = 0.5f;

        [Header("Text Sizes")]
        [SerializeField] private float titleSize    = 22f;
        [SerializeField] private float headingSize  = 20f;
        [SerializeField] private float bodySize     = 18f;
        [SerializeField] private float captionSize  = 16f;
        [SerializeField] private float mutedSize    = 14f;
        [SerializeField] private float accentSize   = 18f;
        [SerializeField] private float successSize  = 16f;
        [SerializeField] private float warningSize  = 16f;
        [SerializeField] private float balanceSize  = 20f;
        [SerializeField] private float propertySize = 18f;
        [SerializeField] private float diceSize     = 20f;
        [SerializeField] private float errorSize    = 16f;
        [SerializeField] private float infoSize     = 16f;

        [Header("Text Outline")]
        [Tooltip("Dark rim around every styled label, for readability over the 3D board. Set to 0 to disable.")]
        [SerializeField, Range(0f, 1f)] private float textOutlineWidth = 0.15f;
        [SerializeField] private Color textOutlineColor = new Color(0f, 0f, 0f, 0.9f);

        [Header("Button Colors")]
        [SerializeField] private Color buttonPrimaryColor = new(0.22f, 0.52f, 0.92f);
        [SerializeField] private Color buttonDangerColor  = new(0.88f, 0.46f, 0.15f);
        [SerializeField] private Color buttonSuccessColor = new(0.20f, 0.65f, 0.32f);
        [SerializeField] private Color buttonNeutralColor = new(0.35f, 0.35f, 0.40f);
        [SerializeField] private Color buttonTextColor    = Color.white;

        [Header("Button Sizing")]
        [SerializeField] private float buttonStandardWidth  = 120f;
        [SerializeField] private float buttonStandardHeight = 36f;
        [SerializeField] private float buttonWideWidth      = 180f;
        [SerializeField] private float buttonWideHeight     = 44f;
        [SerializeField] private float buttonCompactWidth   = 80f;
        [SerializeField] private float buttonCompactHeight  = 28f;
        [SerializeField] private float buttonFontSize       = 16f;
        [SerializeField] private float buttonHighlightMultiplier = 1.2f;
        [SerializeField] private float buttonPressedMultiplier   = 0.8f;

        [Header("Image Colors")]
        [SerializeField] private Color panelBackgroundColor = new(0.08f, 0.10f, 0.13f, 0.92f);
        [SerializeField] private Color cardBackgroundColor  = new(0.10f, 0.12f, 0.15f, 0.88f);
        [SerializeField] private Color cardSurfaceColor     = new(0.14f, 0.16f, 0.20f, 0.92f);
        [SerializeField] private Color overlayColor         = new(0.00f, 0.00f, 0.00f, 0.60f);
        [SerializeField] private Color iconColor                   = new(1.00f, 1.00f, 1.00f);
        [SerializeField] private Color inputBackgroundColor        = new(0.16f, 0.18f, 0.22f, 0.95f);
        [SerializeField] private Color dropdownBackgroundColor     = new(0.16f, 0.18f, 0.22f, 0.95f);
        [SerializeField] private Color dropdownItemBackgroundColor = new(0.12f, 0.14f, 0.18f, 1.00f);
        [SerializeField] private Color dropdownItemHighlightColor  = new(0.22f, 0.26f, 0.34f, 1.00f);
        [SerializeField] private Color scrollbarTrackColor         = new(0.10f, 0.12f, 0.15f, 0.60f);
        [SerializeField] private Color scrollbarHandleColor        = new(0.45f, 0.48f, 0.55f, 0.90f);
        [SerializeField] private Color errorBannerColor            = new(0.45f, 0.10f, 0.10f, 0.90f);

        [Header("Player Colors")]
        [SerializeField] private Color player1Color = new(0.86f, 0.30f, 0.30f);
        [SerializeField] private Color player2Color = new(0.22f, 0.52f, 0.92f);
        [SerializeField] private Color player3Color = new(0.20f, 0.65f, 0.32f);
        [SerializeField] private Color player4Color = new(0.90f, 0.75f, 0.20f);

        [Header("Spacing Scale")]
        [SerializeField] private float spacingTight       = 6f;
        [SerializeField] private float spacingNormal      = 12f;
        [SerializeField] private float spacingLoose       = 20f;
        [SerializeField] private float spacingExtraLoose  = 32f;

        [Header("Layout — Panel")]
        [SerializeField] private float panelTopOffset         = 220f;
        [SerializeField] private float panelHorizontalPadding = 24f;
        [SerializeField] private float elementSpacing         = 10f;
        [SerializeField] private float buttonRowSpacing       = 12f;
        [SerializeField] private RectOffset panelPadding;

        private const int DefaultPanelPadding = 16;

        // RectOffset cannot be constructed in a field initializer (Unity disallows
        // UnityEngine API calls from ScriptableObject constructors).
        private void OnEnable()
        {
            if (panelPadding == null)
            {
                panelPadding = new RectOffset(DefaultPanelPadding, DefaultPanelPadding,
                                              DefaultPanelPadding, DefaultPanelPadding);
            }
        }

        public TMPro.TMP_FontAsset DefaultFont => defaultFont;

        public float TextOutlineWidth => textOutlineWidth;
        public Color TextOutlineColor => textOutlineColor;

        public void ApplyTextStyle(TMPro.TMP_Text text, TextStyle style)
        {
            if (text == null)
            {
                return;
            }

            if (defaultFont != null)
            {
                if (text.font != defaultFont)
                {
                    text.font = defaultFont;
                }
                else if (text.fontSharedMaterial == null)
                {
                    // OnValidate can run while a scene is still deserializing, before TMP
                    // restores its material reference; assigning the same font is a no-op then.
                    text.fontSharedMaterial = defaultFont.material;
                }
            }

            text.fontSize = GetTextSize(style);
            text.color = GetTextColor(style);
            ApplyOutline(text);
        }

        /// <summary>Applies only the outline, for text that manages its own size.</summary>
        public void ApplyOutline(TMPro.TMP_Text text)
        {
            if (text == null)
            {
                return;
            }

            if (text.fontSharedMaterial == null)
            {
                TMPro.TMP_FontAsset font = text.font != null ? text.font : defaultFont;

                if (font == null || font.material == null)
                {
                    return;
                }

                text.fontSharedMaterial = font.material;
            }

            text.outlineColor = textOutlineColor;
            text.outlineWidth = textOutlineWidth;
        }

        public Color GetTextColor(TextStyle style) => style switch
        {
            TextStyle.Title    => titleColor,
            TextStyle.Heading  => headingColor,
            TextStyle.Body     => bodyColor,
            TextStyle.Caption  => captionColor,
            TextStyle.Muted    => mutedColor,
            TextStyle.Accent   => accentColor,
            TextStyle.Success  => successColor,
            TextStyle.Warning  => warningColor,
            TextStyle.Balance  => balanceColor,
            TextStyle.Property => propertyColor,
            TextStyle.Dice     => diceColor,
            TextStyle.Error    => errorNotificationColor,
            TextStyle.Info     => infoNotificationColor,
            _                  => bodyColor
        };

        public float GetTextSize(TextStyle style) => style switch
        {
            TextStyle.Title    => titleSize,
            TextStyle.Heading  => headingSize,
            TextStyle.Body     => bodySize,
            TextStyle.Caption  => captionSize,
            TextStyle.Muted    => mutedSize,
            TextStyle.Accent   => accentSize,
            TextStyle.Success  => successSize,
            TextStyle.Warning  => warningSize,
            TextStyle.Balance  => balanceSize,
            TextStyle.Property => propertySize,
            TextStyle.Dice     => diceSize,
            TextStyle.Error    => errorSize,
            TextStyle.Info     => infoSize,
            _                  => bodySize
        };

        public Color GetButtonColor(ButtonRole role) => role switch
        {
            ButtonRole.Primary => buttonPrimaryColor,
            ButtonRole.Danger  => buttonDangerColor,
            ButtonRole.Success => buttonSuccessColor,
            ButtonRole.Neutral => buttonNeutralColor,
            _                  => buttonPrimaryColor
        };

        public float GetButtonWidth(ButtonSize size) => size switch
        {
            ButtonSize.Standard => buttonStandardWidth,
            ButtonSize.Wide     => buttonWideWidth,
            ButtonSize.Compact  => buttonCompactWidth,
            _                   => buttonStandardWidth
        };

        public float GetButtonHeight(ButtonSize size) => size switch
        {
            ButtonSize.Standard => buttonStandardHeight,
            ButtonSize.Wide     => buttonWideHeight,
            ButtonSize.Compact  => buttonCompactHeight,
            _                   => buttonStandardHeight
        };

        public Color ButtonTextColor           => buttonTextColor;
        public float ButtonFontSize            => buttonFontSize;
        public float ButtonHighlightMultiplier => buttonHighlightMultiplier;
        public float ButtonPressedMultiplier   => buttonPressedMultiplier;
        public float ButtonDisabledMultiplier  => buttonDisabledMultiplier;

        public Color GetImageColor(ImageRole role) => role switch
        {
            ImageRole.PanelBackground           => panelBackgroundColor,
            ImageRole.CardBackground            => cardBackgroundColor,
            ImageRole.CardSurface               => cardSurfaceColor,
            ImageRole.Overlay                   => overlayColor,
            ImageRole.Icon                      => iconColor,
            ImageRole.InputBackground           => inputBackgroundColor,
            ImageRole.DropdownBackground        => dropdownBackgroundColor,
            ImageRole.DropdownItemBackground    => dropdownItemBackgroundColor,
            ImageRole.DropdownItemHighlight     => dropdownItemHighlightColor,
            ImageRole.ScrollbarTrack            => scrollbarTrackColor,
            ImageRole.ScrollbarHandle           => scrollbarHandleColor,
            ImageRole.ErrorBanner               => errorBannerColor,
            _                                   => panelBackgroundColor
        };

        public Color GetPlayerColor(PlayerColorRole role) => role switch
        {
            PlayerColorRole.Player1 => player1Color,
            PlayerColorRole.Player2 => player2Color,
            PlayerColorRole.Player3 => player3Color,
            PlayerColorRole.Player4 => player4Color,
            _                       => player1Color
        };

        public Color InfoNotificationColor  => infoNotificationColor;
        public Color ErrorNotificationColor => errorNotificationColor;

        public Color InputTextColor        => inputTextColor;
        public Color InputPlaceholderColor => inputPlaceholderColor;
        public Color CaretColor            => caretColor;
        public Color SelectionColor        => selectionColor;
        public Color ToggleCheckmarkColor  => toggleCheckmarkColor;
        public Color DropdownArrowColor    => dropdownArrowColor;

        public float GetSpacing(SpacingScale scale) => scale switch
        {
            SpacingScale.Tight      => spacingTight,
            SpacingScale.Normal     => spacingNormal,
            SpacingScale.Loose      => spacingLoose,
            SpacingScale.ExtraLoose => spacingExtraLoose,
            _                       => spacingNormal
        };

        public float PanelTopOffset         => panelTopOffset;
        public float PanelHorizontalPadding => panelHorizontalPadding;
        public float ElementSpacing         => elementSpacing;
        public float ButtonRowSpacing       => buttonRowSpacing;
        public RectOffset PanelPadding      =>
            panelPadding != null
                ? new RectOffset(panelPadding.left, panelPadding.right, panelPadding.top, panelPadding.bottom)
                : new RectOffset(DefaultPanelPadding, DefaultPanelPadding, DefaultPanelPadding, DefaultPanelPadding);
    }
}
