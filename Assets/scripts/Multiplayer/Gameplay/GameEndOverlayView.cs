using System.Collections.Generic;
using EconomyGame.DesignSystem;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace EconomyGame.Multiplayer.Gameplay
{
    public sealed class GameEndOverlayView : MonoBehaviour
    {
        private const float PanelWidth = 520f;
        private const float PanelHeight = 470f;

        private MultiplayerGameSessionController session;
        private RectTransform root;
        private TextMeshProUGUI titleText;
        private TextMeshProUGUI messageText;
        private TextMeshProUGUI standingsText;
        private TextMeshProUGUI hostHintText;
        private Button playAgainButton;

        public void Bind(MultiplayerGameSessionController controller)
        {
            if (session != null)
            {
                session.GameOverChanged -= Refresh;
                session.ParticipantsChanged -= Refresh;
                session.EconomyChanged -= Refresh;
            }

            session = controller;

            if (session != null)
            {
                session.GameOverChanged += Refresh;
                session.ParticipantsChanged += Refresh;
                session.EconomyChanged += Refresh;
            }

            Refresh();
        }

        private void OnDestroy()
        {
            Bind(null);
        }

        private void Refresh()
        {
            EnsureUi();

            if (root == null)
            {
                return;
            }

            bool visible = session != null && session.IsGameOver;
            if (root.gameObject.activeSelf != visible)
            {
                root.gameObject.SetActive(visible);
            }

            if (!visible)
            {
                return;
            }

            string winner = session.GameWinnerName;
            titleText.text = string.IsNullOrWhiteSpace(winner) ? "Game over" : $"{winner} wins!";
            messageText.text = session.GameOverMessage;

            List<string> standings = session.GetStandingsLines();
            standingsText.text = standings.Count == 0
                ? string.Empty
                : "Final standings\n" + string.Join("\n", standings);

            bool canPlayAgain = session.CanRequestPlayAgain;
            playAgainButton.gameObject.SetActive(canPlayAgain);
            hostHintText.text = canPlayAgain
                ? string.Empty
                : session.IsHostAuthority
                    ? "A rematch needs at least two connected players."
                    : "Waiting for the host to start a rematch…";
        }

        private void EnsureUi()
        {
            if (root != null)
            {
                return;
            }

            Canvas canvas = ResolveCanvas();
            if (canvas == null)
            {
                return;
            }

            UIStyleSheet sheet = UIStyleSheetLocator.Instance;

            var overlayObject = new GameObject("GameEndOverlayRoot", typeof(RectTransform));
            root = (RectTransform)overlayObject.transform;
            root.SetParent(canvas.transform, false);
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = Vector2.zero;
            root.offsetMax = Vector2.zero;

            var backdrop = overlayObject.AddComponent<Image>();
            backdrop.color = sheet != null ? sheet.GetImageColor(ImageRole.Overlay) : new Color(0f, 0f, 0f, 0.75f);

            RectTransform panel = CreateChild(root, "Panel");
            panel.anchorMin = new Vector2(0.5f, 0.5f);
            panel.anchorMax = new Vector2(0.5f, 0.5f);
            panel.pivot = new Vector2(0.5f, 0.5f);
            panel.sizeDelta = new Vector2(PanelWidth, PanelHeight);

            var panelImage = panel.gameObject.AddComponent<Image>();
            panelImage.color = sheet != null
                ? sheet.GetImageColor(ImageRole.PanelBackground)
                : new Color(0.08f, 0.10f, 0.13f, 0.97f);

            var layout = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(24, 24, 22, 22);
            layout.spacing = 12f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            titleText = CreateText(panel, "Title", "Game over", TextStyle.Title);
            titleText.alignment = TextAlignmentOptions.Center;

            messageText = CreateText(panel, "Message", string.Empty, TextStyle.Body);
            messageText.alignment = TextAlignmentOptions.Center;

            standingsText = CreateText(panel, "Standings", string.Empty, TextStyle.Property);
            standingsText.alignment = TextAlignmentOptions.TopLeft;
            standingsText.gameObject.AddComponent<LayoutElement>().minHeight = 170f;

            hostHintText = CreateText(panel, "HostHint", string.Empty, TextStyle.Muted);
            hostHintText.alignment = TextAlignmentOptions.Center;

            playAgainButton = CreateButton(panel, "PlayAgain", "Play again", ButtonRole.Primary, HandlePlayAgainClicked);
            CreateButton(panel, "ReturnToMenu", "Return to menu", ButtonRole.Neutral, HandleReturnClicked);

            overlayObject.SetActive(false);
        }

        private void HandlePlayAgainClicked()
        {
            session?.RequestPlayAgain();
        }

        private void HandleReturnClicked()
        {
            session?.RequestReturnToMenu();
        }

        private static Canvas ResolveCanvas()
        {
            Canvas[] canvases = FindObjectsByType<Canvas>();

            for (int i = 0; i < canvases.Length; i++)
            {
                if (canvases[i].isRootCanvas && canvases[i].renderMode == RenderMode.ScreenSpaceOverlay)
                {
                    return canvases[i];
                }
            }

            return null;
        }

        private static RectTransform CreateChild(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.sizeDelta = Vector2.zero;
            return rect;
        }

        private static TextMeshProUGUI CreateText(Transform parent, string name, string content, TextStyle style)
        {
            RectTransform row = CreateChild(parent, name);
            var text = row.gameObject.AddComponent<TextMeshProUGUI>();
            UIStyleSheet sheet = UIStyleSheetLocator.Instance;

            if (sheet != null)
            {
                sheet.ApplyTextStyle(text, style);
            }

            text.text = content;
            text.textWrappingMode = TextWrappingModes.Normal;
            text.raycastTarget = false;
            return text;
        }

        private static Button CreateButton(Transform parent, string name, string label, ButtonRole role, UnityEngine.Events.UnityAction onClick)
        {
            UIStyleSheet sheet = UIStyleSheetLocator.Instance;

            RectTransform rect = CreateChild(parent, name);
            var element = rect.gameObject.AddComponent<LayoutElement>();
            element.minHeight = 44f;
            element.preferredHeight = 44f;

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
            text.raycastTarget = false;
            text.color = sheet != null ? sheet.ButtonTextColor : Color.white;
            text.fontSize = sheet != null ? sheet.ButtonFontSize : 16f;

            if (sheet != null && sheet.DefaultFont != null)
            {
                text.font = sheet.DefaultFont;
                sheet.ApplyOutline(text);
            }

            return button;
        }
    }
}
