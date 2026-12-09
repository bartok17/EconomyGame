using System.Collections.Generic;
using MonopolyGame.Board;
using MonopolyGame.DesignSystem;
using MonopolyGame.Multiplayer.Camera;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MonopolyGame.Multiplayer.Gameplay
{
    public sealed class BoardTileDetailsPresenter : MonoBehaviour
    {
        private MultiplayerGameSessionController session;
        private BoardFocusCoordinator boardFocus;
        private TileDetailsView view;
        private BoardSpaceView currentSpace;
        private bool isHidden;
        private bool hasSelection;

        public bool IsOpen => hasSelection;
        public bool IsHidden => isHidden;

        public void Bind(MultiplayerGameSessionController sessionController, BoardFocusCoordinator focusCoordinator)
        {
            Unbind();

            session = sessionController;
            boardFocus = focusCoordinator;

            if (session != null)
            {
                session.EconomyChanged += Refresh;
                session.PhaseChanged += HandlePhaseChanged;
                session.TurnChanged += HandleTurnChanged;
                session.PaymentsChanged += Refresh;
                session.CardResolutionChanged += Refresh;
            }

            if (boardFocus != null)
            {
                boardFocus.SpaceFocused += HandleSpaceFocused;
            }
        }

        private void OnEnable()
        {
            if (session != null && boardFocus != null)
            {
                Bind(session, boardFocus);
            }
        }

        private void OnDisable()
        {
            Unbind();
            ClosePanel();
            isHidden = false;
        }

        private void Update()
        {
            if (!hasSelection || Keyboard.current == null)
            {
                return;
            }

            if (!Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                return;
            }

            if (session != null && session.IsResolvingCardAction)
            {
                return;
            }

            if (isHidden)
            {
                ClosePanel();
                return;
            }

            HidePanel();
        }

        private void Unbind()
        {
            if (session != null)
            {
                session.EconomyChanged -= Refresh;
                session.PhaseChanged -= HandlePhaseChanged;
                session.TurnChanged -= HandleTurnChanged;
                session.PaymentsChanged -= Refresh;
                session.CardResolutionChanged -= Refresh;
            }

            if (boardFocus != null)
            {
                boardFocus.SpaceFocused -= HandleSpaceFocused;
            }
        }

        private void HandlePhaseChanged(TurnPhase phase)
        {
            Refresh();
        }

        private void HandleTurnChanged(int turnIndex, string activePlayerName)
        {
            Refresh();
        }

        private void HandleSpaceFocused(BoardSpaceView space)
        {
            if (space == null)
            {
                ClosePanel();
                return;
            }

            currentSpace = space;
            hasSelection = true;
            EnsureView();

            if (view == null)
            {
                return;
            }

            Refresh();

            if (isHidden)
            {
                view.ShowTabOnly();
                return;
            }

            view.Show();
        }

        private void HidePanel()
        {
            isHidden = true;

            if (currentSpace != null)
            {
                view?.Hide();
            }
        }

        private void UnhidePanel()
        {
            isHidden = false;

            if (currentSpace != null)
            {
                view?.Show();
            }
        }

        private void ClosePanel()
        {
            hasSelection = false;
            currentSpace = null;
            view?.Close();
        }

        private void EnsureView()
        {
            if (view != null || session == null)
            {
                return;
            }

            Canvas canvas = ResolveCanvas();

            if (canvas == null)
            {
                Debug.LogWarning($"[{nameof(BoardTileDetailsPresenter)}] No screen canvas found; the tile panel stays hidden.");
                return;
            }

            Transform parent = canvas.transform.Find("GameHud");

            if (parent == null)
            {
                parent = canvas.transform;
            }

            view = gameObject.AddComponent<TileDetailsView>();
            view.Initialize(parent, HidePanel, UnhidePanel, HandleBuildClicked, HandleSellClicked, HandleSellPropertyClicked);
        }

        private void Refresh()
        {
            if (currentSpace == null || session == null || view == null)
            {
                return;
            }

            view.Render(BuildModel(currentSpace));
        }

        private TileDetailsModel BuildModel(BoardSpaceView space)
        {
            var model = new TileDetailsModel
            {
                Title = string.IsNullOrWhiteSpace(space.displayName) ? "Tile" : space.displayName,
                TypeLabel = TileDetailsContent.GetTypeLabel(space.type),
                Description = ResolveDescription(space),
                AccentColor = ResolveAccent(space),
                IconKey = space.Definition != null ? space.Definition.IconKey : string.Empty
            };

            if (space.type == BoardSpaceType.Property)
            {
                PopulateProperty(model, space);
            }
            else
            {
                PopulateNonProperty(model, space);
            }

            return model;
        }

        private static string ResolveDescription(BoardSpaceView space)
        {
            string description = space.Definition != null ? space.Definition.Description : string.Empty;
            return string.IsNullOrWhiteSpace(description)
                ? TileDetailsContent.GetFallbackDescription()
                : description;
        }

        private static Color ResolveAccent(BoardSpaceView space)
        {
            BoardSpaceDefinition definition = space.Definition;

            if (definition != null && definition.UseAccentOverride)
            {
                return definition.AccentOverride;
            }

            BoardTileTemplate template = space.Template;

            if (template != null)
            {
                if (space.type == BoardSpaceType.Property && space.colorGroup > 0)
                {
                    return template.GetGroupColor(space.colorGroup);
                }

                BoardTypeStyle style = template.GetTypeStyle(space.type);

                if (style != null)
                {
                    return style.AccentTint;
                }
            }

            UIStyleSheet sheet = UIStyleSheetLocator.Instance;
            return sheet != null ? sheet.GetTextColor(TextStyle.Accent) : Color.white;
        }

        private void PopulateNonProperty(TileDetailsModel model, BoardSpaceView space)
        {
            TileDetailsContent.AddFacts(
                model.Facts,
                space,
                session.PassStartReward,
                session.JailPenaltyTurns,
                session.JailBailCost);
            model.CurrentPay = TileDetailsContent.GetCurrentPayLine(
                space,
                session.PassStartReward,
                session.JailPenaltyTurns,
                session.JailBailCost);
        }

        private void PopulateProperty(TileDetailsModel model, BoardSpaceView space)
        {
            int spaceIndex = space.index;
            int localSlot = session.GetLocalPawnSlot();
            int ownerSlot = session.GetPropertyOwnerSlot(spaceIndex);
            int level = session.GetPropertyHouses(spaceIndex);
            bool ownsProperty = ownerSlot >= 0 && ownerSlot == localSlot;

            model.OwnerLine = ownerSlot < 0
                ? "Unowned"
                : $"Owner: {ResolvePlayerName(ownerSlot)}";

            model.Facts.Add($"Price {space.price}");
            model.Facts.Add(space.houseCost > 0 ? $"House cost {space.houseCost}" : "Cannot be built on");
            model.Facts.Add($"Current level: {DescribeLevel(level)}");

            if (ownsProperty)
            {
                string lapLimit = session.HousesPerLapLimit > 0 ? session.HousesPerLapLimit.ToString() : "∞";
                model.Facts.Add($"Build this lap: {session.GetHousesBuiltThisLap(localSlot)}/{lapLimit}");
            }

            AddRentRows(model, space, level);
            model.CurrentPay = ResolveCurrentPay(space, ownerSlot, localSlot);

            if (!ownsProperty)
            {
                model.ShowActions = false;
                SetStatus(
                    model,
                    ownerSlot < 0 ? "Buy this property to develop it." : "Only the owner can build or sell.",
                    positive: false);
                return;
            }

            model.ShowActions = true;
            PropertyBuildCheck buildCheck = session.GetBuildStatus(spaceIndex);
            PropertyBuildCheck sellCheck = session.GetSellStatus(spaceIndex);
            PropertyBuildCheck propertySellCheck = session.GetPropertySellStatus(spaceIndex);
            int propertyRefund = PropertyBuildingRules.PropertySellRefund(space.price);

            model.BuildLabel = buildCheck.Allowed
                ? PropertyBuildingRules.IsHotel(buildCheck.NextLevel)
                    ? $"Hotel ({buildCheck.Amount})"
                    : $"Build ({buildCheck.Amount})"
                : "Build";
            model.SellLabel = sellCheck.Allowed ? $"Sell (+{sellCheck.Amount})" : "Sell";
            model.SellPropertyLabel = propertySellCheck.Allowed ? $"Sell deed (+{propertyRefund})" : "Sell deed";

            bool turnReady = session.CanManageBuildings;
            bool sellingForDebt = session.IsLocalPlayerSellingForDebt;
            model.BuildInteractable = turnReady && buildCheck.Allowed;
            model.SellInteractable = (turnReady || sellingForDebt) && sellCheck.Allowed;
            model.SellPropertyInteractable = (turnReady || sellingForDebt) && propertySellCheck.Allowed;

            if (sellingForDebt)
            {
                PendingPaymentState debt = session.PendingPayment;
                int balance = session.GetLocalPlayerBalance();
                SetStatus(
                    model,
                    $"You owe {debt.Amount} but hold {balance}. Sell assets to cover it, or the match ends your run.",
                    positive: false);
                return;
            }

            if (!turnReady)
            {
                string reason = !session.IsLocalPlayersTurn
                    ? "Not your turn."
                    : "Finish the current action first.";
                SetStatus(model, reason, positive: false);
                return;
            }

            if (buildCheck.Allowed && sellCheck.Allowed)
            {
                SetStatus(model, "Ready to build or sell.", positive: true);
            }
            else if (buildCheck.Allowed)
            {
                SetStatus(model, "Ready to build.", positive: true);
            }
            else if (sellCheck.Allowed)
            {
                SetStatus(model, "Ready to sell.", positive: true);
            }
            else
            {
                SetStatus(model, buildCheck.Reason, positive: false);
            }
        }

        private string ResolveCurrentPay(BoardSpaceView space, int ownerSlot, int localSlot)
        {
            int rent = session.GetPropertyRent(space.index);

            if (ownerSlot < 0)
            {
                return space.price > 0 ? $"Buy for {space.price}." : "Not for sale.";
            }

            if (ownerSlot == localSlot)
            {
                return rent > 0 ? $"You collect {rent} rent here." : "No rent at the current level.";
            }

            return rent > 0 ? $"You pay {rent} rent here." : "No rent at the current level.";
        }

        private void AddRentRows(TileDetailsModel model, BoardSpaceView space, int level)
        {
            if (space.baseRent <= 0)
            {
                return;
            }

            if (space.houseCost > 0)
            {
                for (int rowLevel = 0; rowLevel <= PropertyBuildingRules.HotelLevel; rowLevel++)
                {
                    int amount = session.GetPropertyRentForLevel(space.index, rowLevel);
                    model.RentRows.Add(new TileRentRow(
                        TileDetailsContent.GetRentRowLabel(rowLevel),
                        amount,
                        rowLevel == level));
                }

                return;
            }

            int baseAmount = session.GetPropertyRentForLevel(space.index, 0);
            model.RentRows.Add(new TileRentRow(
                TileDetailsContent.GetRentRowLabel(0),
                baseAmount,
                level == 0));
        }

        private static string DescribeLevel(int level)
        {
            if (PropertyBuildingRules.IsHotel(level))
            {
                return "Hotel";
            }

            return level > 0
                ? $"{level} house{(level == 1 ? string.Empty : "s")}"
                : "No buildings";
        }

        private static void SetStatus(TileDetailsModel model, string message, bool positive)
        {
            model.StatusLine = message ?? string.Empty;
            model.StatusIsPositive = positive;
        }

        private string ResolvePlayerName(int pawnSlot)
        {
            IReadOnlyList<PlayerEconomyState> states = session.GetPlayerEconomyStates();

            for (int i = 0; i < states.Count; i++)
            {
                if (states[i].PawnSlot != pawnSlot)
                {
                    continue;
                }

                string name = states[i].DisplayName.ToString();
                return string.IsNullOrWhiteSpace(name) ? $"Player {pawnSlot + 1}" : name;
            }

            return $"Player {pawnSlot + 1}";
        }

        private void HandleBuildClicked()
        {
            if (currentSpace != null)
            {
                session.RequestBuildHouse(currentSpace.index);
            }
        }

        private void HandleSellClicked()
        {
            if (currentSpace != null)
            {
                session.RequestSellHouse(currentSpace.index);
            }
        }

        private void HandleSellPropertyClicked()
        {
            if (currentSpace != null)
            {
                session.RequestSellProperty(currentSpace.index);
            }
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
