using MonopolyGame.DesignSystem;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MonopolyGame.Multiplayer.UI
{
    [RequireComponent(typeof(TMP_InputField))]
    [DisallowMultipleComponent]
    public sealed class PasswordVisibilityToggle : MonoBehaviour
    {
        [SerializeField] private Button toggleButton;
        [SerializeField] private Image toggleIcon;
        [SerializeField] private Sprite showIcon;
        [SerializeField] private Sprite hideIcon;
        [SerializeField] private float toggleWidth = 28f;
        [SerializeField] private float toggleHeight = 22f;
        [SerializeField] private float iconSize = 18f;
        [SerializeField] private float toggleRightPadding = 4f;

        private TMP_InputField _inputField;
        private bool _isPasswordVisible;
        private bool _isListenerBound;

        private void Awake()
        {
            _inputField = GetComponent<TMP_InputField>();
            EnsureToggleButton();
            SetPasswordVisible(false);
        }

        private void OnEnable()
        {
            _inputField ??= GetComponent<TMP_InputField>();
            EnsureToggleButton();
            BindToggleListener();
            SetPasswordVisible(false);
        }

        private void OnDisable()
        {
            UnbindToggleListener();
        }

        public void ConfigureIcons(Sprite show, Sprite hide)
        {
            if (show != null) showIcon = show;
            if (hide != null) hideIcon = hide;
            RefreshToggleVisual();
        }

        public void ToggleVisibility() => SetPasswordVisible(!_isPasswordVisible);

        public void SetPasswordVisible(bool visible)
        {
            _inputField ??= GetComponent<TMP_InputField>();
            if (_inputField == null) return;

            _isPasswordVisible = visible;
            _inputField.asteriskChar = '*';
            _inputField.contentType = visible
                ? TMP_InputField.ContentType.Standard
                : TMP_InputField.ContentType.Password;
            _inputField.ForceLabelUpdate();
            RefreshToggleVisual();
        }

        private void RefreshToggleVisual()
        {
            if (toggleIcon == null) return;

            Sprite activeSprite = _isPasswordVisible ? hideIcon : showIcon;
            toggleIcon.sprite = activeSprite;
            toggleIcon.enabled = activeSprite != null;
        }

        private void BindToggleListener()
        {
            if (toggleButton != null && !_isListenerBound)
            {
                toggleButton.onClick.AddListener(ToggleVisibility);
                _isListenerBound = true;
            }
        }

        private void UnbindToggleListener()
        {
            if (toggleButton != null && _isListenerBound)
            {
                toggleButton.onClick.RemoveListener(ToggleVisibility);
                _isListenerBound = false;
            }
        }

        private void EnsureToggleButton()
        {
            if (toggleButton == null)
            {
                Transform existing = transform.Find("PasswordVisibilityToggleButton");
                if (existing != null)
                {
                    toggleButton = existing.GetComponent<Button>();
                    toggleIcon = existing.Find("Icon")?.GetComponent<Image>();
                }
            }

            if (toggleButton == null)
            {
                CreateToggleButton();
            }

            ReserveViewportSpace();
        }

        private void CreateToggleButton()
        {
            GameObject buttonObject = new GameObject(
                "PasswordVisibilityToggleButton",
                typeof(RectTransform),
                typeof(Image),
                typeof(Button));
            buttonObject.layer = gameObject.layer;

            RectTransform buttonRect = buttonObject.GetComponent<RectTransform>();
            buttonRect.SetParent(transform, false);
            buttonRect.SetAsLastSibling();
            buttonRect.anchorMin = new Vector2(1f, 0.5f);
            buttonRect.anchorMax = new Vector2(1f, 0.5f);
            buttonRect.pivot = new Vector2(1f, 0.5f);
            buttonRect.sizeDelta = new Vector2(toggleWidth, toggleHeight);
            buttonRect.anchoredPosition = new Vector2(-toggleRightPadding, 0f);

            UIStyleSheet sheet = UIStyleSheetLocator.Instance;
            Color baseColor = sheet != null
                ? sheet.GetButtonColor(ButtonRole.Neutral)
                : new Color(0.35f, 0.35f, 0.40f, 1f);

            Image buttonImage = buttonObject.GetComponent<Image>();
            buttonImage.color = Color.white;

            toggleButton = buttonObject.GetComponent<Button>();
            toggleButton.targetGraphic = buttonImage;
            toggleButton.navigation = new Navigation { mode = Navigation.Mode.None };

            ColorBlock colors = toggleButton.colors;
            colors.normalColor = baseColor;
            colors.highlightedColor = baseColor * (sheet != null ? sheet.ButtonHighlightMultiplier : 1.2f);
            colors.pressedColor = baseColor * (sheet != null ? sheet.ButtonPressedMultiplier : 0.8f);
            colors.selectedColor = baseColor;
            colors.disabledColor = baseColor * (sheet != null ? sheet.ButtonDisabledMultiplier : 0.5f);
            toggleButton.colors = colors;

            GameObject iconObject = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            iconObject.layer = gameObject.layer;

            RectTransform iconRect = iconObject.GetComponent<RectTransform>();
            iconRect.SetParent(buttonRect, false);
            iconRect.anchorMin = new Vector2(0.5f, 0.5f);
            iconRect.anchorMax = new Vector2(0.5f, 0.5f);
            iconRect.pivot = new Vector2(0.5f, 0.5f);
            iconRect.sizeDelta = new Vector2(iconSize, iconSize);
            iconRect.anchoredPosition = Vector2.zero;

            toggleIcon = iconObject.GetComponent<Image>();
            toggleIcon.preserveAspect = true;
            toggleIcon.raycastTarget = false;
            toggleIcon.color = sheet != null ? sheet.ButtonTextColor : Color.white;
        }

        private void ReserveViewportSpace()
        {
            if (_inputField == null || _inputField.textViewport == null) return;

            float reservedRight = toggleWidth + toggleRightPadding * 2f + 6f;
            Vector2 offsetMax = _inputField.textViewport.offsetMax;
            offsetMax.x = Mathf.Min(-10f, -reservedRight);
            _inputField.textViewport.offsetMax = offsetMax;
        }
    }
}