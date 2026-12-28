using EconomyGame.DesignSystem;
using EconomyGame.UI.DesignSystem;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace EconomyGame.Multiplayer.UI
{
    public class PlayerSlotItem : MonoBehaviour
    {
        [SerializeField] private TextMeshProUGUI playerNameText;
        [SerializeField] private Image avatarImage;
        [SerializeField] private TextMeshProUGUI readyStatusText;
        [SerializeField] private GameObject emptySlotPlaceholder;

        private ThemedImage _avatarThemed;
        private Button _actionButton;
        private TextMeshProUGUI _actionLabel;

        private void Awake()
        {
            if (avatarImage == null)
            {
                Transform avatar = transform.Find("Image");
                if (avatar != null)
                    avatarImage = avatar.GetComponent<Image>();
            }

            if (avatarImage != null)
                _avatarThemed = avatarImage.GetComponent<ThemedImage>();
        }

        public void SetPlayer(string playerName, bool isReady, int colorIndex = -1)
        {
            HideAction();

            if (emptySlotPlaceholder != null)
                emptySlotPlaceholder.SetActive(false);

            if (playerNameText != null)
                playerNameText.text = playerName;

            if (readyStatusText != null)
                readyStatusText.text = isReady ? "Ready" : "...";

            if (avatarImage != null)
                avatarImage.enabled = true;

            if (_avatarThemed != null && colorIndex >= 0)
            {
                _avatarThemed.SetPlayerColor((PlayerColorRole)(colorIndex % 4));
            }
        }

        public void SetEmpty()
        {
            HideAction();

            if (emptySlotPlaceholder != null)
                emptySlotPlaceholder.SetActive(true);

            if (playerNameText != null)
                playerNameText.text = string.Empty;

            if (readyStatusText != null)
                readyStatusText.text = string.Empty;

            if (avatarImage != null)
                avatarImage.enabled = false;
        }

        public void ReplaceReadyTextWithAction(string label, ButtonRole role, UnityAction onClick)
        {
            if (_actionButton == null)
                CreateActionButton();

            if (readyStatusText != null)
                readyStatusText.text = string.Empty;

            _actionLabel.text = label;
            _actionButton.GetComponent<ThemedButton>().SetRole(role);
            _actionButton.onClick.RemoveAllListeners();
            _actionButton.onClick.AddListener(onClick);
            _actionButton.gameObject.SetActive(true);
        }

        private void HideAction()
        {
            if (_actionButton != null)
                _actionButton.gameObject.SetActive(false);
        }

        private void CreateActionButton()
        {
            var buttonObject = new GameObject("ActionButton", typeof(RectTransform), typeof(Image), typeof(Button));
            var rect = (RectTransform)buttonObject.transform;
            rect.SetParent(transform, false);
            rect.anchorMin = new Vector2(1f, 0.5f);
            rect.anchorMax = new Vector2(1f, 0.5f);
            rect.pivot = new Vector2(1f, 0.5f);
            rect.anchoredPosition = new Vector2(-8f, 0f);
            _actionButton = buttonObject.GetComponent<Button>();
            _actionButton.targetGraphic = buttonObject.GetComponent<Image>();

            var labelObject = new GameObject("Text", typeof(RectTransform));
            var labelRect = (RectTransform)labelObject.transform;
            labelRect.SetParent(rect, false);
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = Vector2.zero;
            labelRect.offsetMax = Vector2.zero;
            _actionLabel = labelObject.AddComponent<TextMeshProUGUI>();
            _actionLabel.raycastTarget = false;
            _actionLabel.textWrappingMode = TextWrappingModes.NoWrap;

            buttonObject.AddComponent<ThemedButton>().SetSize(ButtonSize.Compact);
        }
    }
}