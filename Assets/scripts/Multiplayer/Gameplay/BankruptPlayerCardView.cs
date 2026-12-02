using MonopolyGame.DesignSystem;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MonopolyGame.Multiplayer.Gameplay
{
    public sealed class BankruptPlayerCardView : MonoBehaviour
    {
        private const float BannerWidth = 360f;
        private const float BannerHeight = 96f;

        private MultiplayerGameSessionController session;
        private RectTransform root;
        private TextMeshProUGUI statusText;

        public void Bind(MultiplayerGameSessionController controller)
        {
            if (session != null)
            {
                session.ParticipantsChanged -= Refresh;
                session.EconomyChanged -= Refresh;
                session.GameOverChanged -= Refresh;
            }

            session = controller;

            if (session != null)
            {
                session.ParticipantsChanged += Refresh;
                session.EconomyChanged += Refresh;
                session.GameOverChanged += Refresh;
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

            bool visible = session != null && session.IsLocalPlayerBankrupt && !session.IsGameOver;
            if (root.gameObject.activeSelf != visible)
            {
                root.gameObject.SetActive(visible);
            }

            if (visible && statusText != null)
            {
                statusText.text = "You are bankrupt — spectating the rest of the match.";
            }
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

            var bannerObject = new GameObject("BankruptPlayerCard", typeof(RectTransform));
            root = (RectTransform)bannerObject.transform;
            root.SetParent(canvas.transform, false);
            root.anchorMin = new Vector2(0.5f, 1f);
            root.anchorMax = new Vector2(0.5f, 1f);
            root.pivot = new Vector2(0.5f, 1f);
            root.anchoredPosition = new Vector2(0f, -96f);
            root.sizeDelta = new Vector2(BannerWidth, BannerHeight);

            var background = bannerObject.AddComponent<Image>();
            background.color = sheet != null
                ? sheet.GetImageColor(ImageRole.PanelBackground)
                : new Color(0.08f, 0.10f, 0.13f, 0.95f);

            var layout = bannerObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(16, 16, 12, 12);
            layout.spacing = 4f;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            TextMeshProUGUI title = CreateText("Title", "BANKRUPT", TextStyle.Error);
            title.alignment = TextAlignmentOptions.Center;

            statusText = CreateText("Status", "You are bankrupt — spectating the rest of the match.", TextStyle.Muted);
            statusText.alignment = TextAlignmentOptions.Center;

            bannerObject.SetActive(false);
        }

        private TextMeshProUGUI CreateText(string name, string content, TextStyle style)
        {
            var row = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)row.transform;
            rect.SetParent(root, false);
            rect.sizeDelta = Vector2.zero;

            var text = row.AddComponent<TextMeshProUGUI>();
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
    }
}
