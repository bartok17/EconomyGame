using System.Collections;
using System.Collections.Generic;
using EconomyGame.Board;
using Unity.Netcode;
using UnityEngine;

namespace EconomyGame.Multiplayer.Gameplay
{
    public sealed partial class MultiplayerGameSessionController
    {
        [Header("Debt Settlement")]
        [Tooltip("Seconds the payer has to raise the money before the server liquidates assets for them.")]
        [SerializeField] private float debtSettlementTimeoutSeconds = 30f;

        private Coroutine debtSettlementCoroutine;

        public bool IsLocalPlayerSellingForDebt => IsLocalPlayerShortOnPayment;

        public PropertyBuildCheck GetPropertySellStatus(int spaceIndex)
        {
            if (!IsInitialized || boardManager == null)
            {
                return PropertyBuildCheck.Denied("The game has not started yet.");
            }

            int pawnSlot = GetLocalPawnSlot();
            if (pawnSlot < 0)
            {
                return PropertyBuildCheck.Denied("You are not seated in this game.");
            }

            return EvaluatePropertySale(spaceIndex, pawnSlot);
        }

        public void RequestSellProperty(int spaceIndex)
        {
            if (IsGameOver)
            {
                return;
            }

            if (IsServer)
            {
                HandleSellPropertyOnServer(NetworkManager.Singleton != null
                    ? NetworkManager.Singleton.LocalClientId
                    : 0, spaceIndex);
                return;
            }

            RequestSellPropertyServerRpc(spaceIndex);
        }

        [ServerRpc(RequireOwnership = false)]
        private void RequestSellPropertyServerRpc(int spaceIndex, ServerRpcParams serverRpcParams = default)
        {
            HandleSellPropertyOnServer(serverRpcParams.Receive.SenderClientId, spaceIndex);
        }

        private void HandleSellPropertyOnServer(ulong senderClientId, int spaceIndex)
        {
            if (!IsServer || IsGameOver || _economyService == null || boardManager == null)
            {
                return;
            }

            int pawnSlot = GetPawnSlotForClient(senderClientId);
            if (pawnSlot < 0)
            {
                return;
            }

            bool isPendingPayer = HasPendingPayment && PendingPayment.PayerPawnSlot == pawnSlot;
            if (!isPendingPayer && !CanManageBuildingsOnServer(senderClientId))
            {
                return;
            }

            SellPropertyOnServer(pawnSlot, spaceIndex);
        }

        private bool SellPropertyOnServer(int pawnSlot, int spaceIndex)
        {
            PropertyBuildCheck check = EvaluatePropertySale(spaceIndex, pawnSlot);
            if (!check.Allowed)
            {
                _turnResolution.SetEconomyMessage(check.Reason);
                return false;
            }

            BoardSpaceView space = boardManager.GetSpace(spaceIndex);
            if (space == null)
            {
                return false;
            }

            int refund = PropertyBuildingRules.PropertySellRefund(space.price);
            _economyService.AddBalance(pawnSlot, refund);
            _economyService.SetPropertyOwner(spaceIndex, -1, string.Empty, string.Empty);
            boardManager.SetSpaceOwner(spaceIndex, string.Empty, -1);

            string sellerName = Registry.FindBySlot(pawnSlot)?.DisplayName;
            sellerName = string.IsNullOrWhiteSpace(sellerName) ? $"Player {pawnSlot + 1}" : sellerName;
            _turnResolution.SetEconomyMessage($"{sellerName} sold {space.displayName} back to the bank for {refund}.");
            EconomyChanged?.Invoke();

            AfterLiquidationSaleServer(pawnSlot);
            return true;
        }

        private PropertyBuildCheck EvaluatePropertySale(int spaceIndex, int pawnSlot)
        {
            if (_economyService == null || boardManager == null)
            {
                return PropertyBuildCheck.Denied("The board is not ready.");
            }

            BoardSpaceView space = boardManager.GetSpace(spaceIndex);
            if (space == null || space.type != BoardSpaceType.Property)
            {
                return PropertyBuildCheck.Denied("This tile is not a property.");
            }

            int ownerSlot = _economyService.GetPropertyOwnerPawnSlot(spaceIndex);
            if (ownerSlot != pawnSlot)
            {
                return ownerSlot < 0
                    ? PropertyBuildCheck.Denied("This property has no owner.")
                    : PropertyBuildCheck.Denied("Another player owns this property.");
            }

            return PropertyBuildingRules.CheckSellProperty(
                _economyService.GetPropertyHouses(spaceIndex),
                BuildingService.GetHighestGroupLevel(spaceIndex),
                true);
        }

        private void HandlePaymentPromotedServer(PendingPaymentState payment)
        {
            if (!IsServer || !payment.HasPayment)
            {
                return;
            }

            PendingPaymentState active = pendingPaymentNet.Value;
            if (!active.HasPayment || active.PayerPawnSlot != payment.PayerPawnSlot || active.Amount != payment.Amount)
            {
                return;
            }

            if (_economyService.GetBalance(payment.PayerPawnSlot) >= payment.Amount)
            {
                return;
            }

            if (!HasSellableAssets(payment.PayerPawnSlot))
            {
                TryBankruptInsolventPayerServer(payment);
                return;
            }

            StartDebtSettlementCountdown(payment);
        }

        private void TryBankruptInsolventPayerServer(PendingPaymentState payment)
        {
            if (!IsServer || !payment.HasPayment || IsGameOver)
            {
                return;
            }

            int payerSlot = payment.PayerPawnSlot;
            if (payerSlot < 0 || turnStateMachine.IsParticipantEliminated(payerSlot))
            {
                return;
            }

            if (_economyService.GetBalance(payerSlot) >= payment.Amount)
            {
                return;
            }

            if (HasSellableAssets(payerSlot))
            {
                // Still solvent on paper: the forced-sale phase decides, not a failed Pay click.
                bool countdownIsRunning = debtSettlementCoroutine != null;

                if (!countdownIsRunning)
                {
                    StartDebtSettlementCountdown(payment);
                }

                return;
            }

            PayCreditorFromBankruptcyServer(payment);
            BankruptPlayerOnServer(payerSlot, $"could not pay {payment.Amount}");
        }

        private void PayCreditorFromBankruptcyServer(PendingPaymentState payment)
        {
            int remaining = _economyService.GetBalance(payment.PayerPawnSlot);

            if (payment.RecipientPawnSlot < 0 ||
                remaining <= 0 ||
                turnStateMachine.IsParticipantEliminated(payment.RecipientPawnSlot))
            {
                return;
            }

            _economyService.DeductBalance(payment.PayerPawnSlot, remaining);
            _economyService.AddBalance(payment.RecipientPawnSlot, remaining);
        }

        private void AfterLiquidationSaleServer(int pawnSlot)
        {
            if (!IsServer)
            {
                return;
            }

            PendingPaymentState payment = pendingPaymentNet.Value;
            if (!payment.HasPayment || payment.PayerPawnSlot != pawnSlot)
            {
                return;
            }

            if (_economyService.GetBalance(pawnSlot) >= payment.Amount)
            {
                StopDebtSettlementCountdown();
                return;
            }

            if (!HasSellableAssets(pawnSlot))
            {
                TryBankruptInsolventPayerServer(payment);
            }
        }

        private bool HasSellableAssets(int pawnSlot)
        {
            if (_economyService == null)
            {
                return false;
            }

            IReadOnlyList<PropertyOwnershipState> ownerships = _economyService.GetAllPropertyOwnerships();
            for (int i = 0; i < ownerships.Count; i++)
            {
                if (ownerships[i].OwnerPawnSlot == pawnSlot)
                {
                    return true;
                }
            }

            return false;
        }

        private void StartDebtSettlementCountdown(PendingPaymentState payment)
        {
            StopDebtSettlementCountdown();
            debtSettlementCoroutine = StartCoroutine(DebtSettlementCountdownRoutine(payment));
        }

        private void StopDebtSettlementCountdown()
        {
            if (debtSettlementCoroutine != null)
            {
                StopCoroutine(debtSettlementCoroutine);
                debtSettlementCoroutine = null;
            }
        }

        private IEnumerator DebtSettlementCountdownRoutine(PendingPaymentState payment)
        {
            float remaining = Mathf.Max(1f, debtSettlementTimeoutSeconds);

            while (remaining > 0f)
            {
                yield return new WaitForSeconds(1f);
                remaining -= 1f;

                PendingPaymentState active = pendingPaymentNet.Value;
                if (IsGameOver ||
                    !active.HasPayment ||
                    active.PayerPawnSlot != payment.PayerPawnSlot ||
                    active.Amount != payment.Amount ||
                    _economyService.GetBalance(active.PayerPawnSlot) >= active.Amount)
                {
                    debtSettlementCoroutine = null;
                    yield break;
                }

                if (remaining <= 10f && remaining > 0f)
                {
                    _turnResolution?.SetEconomyMessage(
                        $"{GetParticipantDisplayName(active.PayerPawnSlot)} must raise {active.Amount - _economyService.GetBalance(active.PayerPawnSlot)} in {remaining:0}s.");
                }
            }

            debtSettlementCoroutine = null;
            LiquidateForDebtServer(payment);
        }

        private void LiquidateForDebtServer(PendingPaymentState payment)
        {
            int payerSlot = payment.PayerPawnSlot;
            int sold = 0;

            while (_economyService.GetBalance(payerSlot) < payment.Amount && TryAutoSellOneAsset(payerSlot))
            {
                sold++;
            }

            string payerName = GetParticipantDisplayName(payerSlot);

            if (_economyService.GetBalance(payerSlot) >= payment.Amount)
            {
                SettlePendingPaymentServer(payment, $"{payerName} had {sold} asset(s) auto-sold and paid {payment.Amount}.");
                return;
            }

            _turnResolution?.SetEconomyMessage($"{payerName} liquidated everything and still cannot cover {payment.Amount}.");
            TryBankruptInsolventPayerServer(payment);
        }

        private bool TryAutoSellOneAsset(int pawnSlot)
        {
            PlayerPawnNetworkSync pawn = Registry.FindBySlot(pawnSlot);
            if (pawn == null || _economyService == null || boardManager == null)
            {
                return false;
            }

            ForcedSaleOption selected;
            if (DebtLiquidationRules.TrySelectNext(CollectForcedSaleOptions(pawnSlot), out selected))
            {
                if (selected.IsHouse)
                {
                    if (BuildingService.TrySell(selected.SpaceIndex, pawn, out string message) && !string.IsNullOrEmpty(message))
                    {
                        _turnResolution?.SetEconomyMessage(message);
                        return true;
                    }
                }
                else
                {
                    BoardSpaceView space = boardManager.GetSpace(selected.SpaceIndex);
                    if (space != null)
                    {
                        int refund = PropertyBuildingRules.PropertySellRefund(space.price);
                        _economyService.AddBalance(pawnSlot, refund);
                        _economyService.SetPropertyOwner(selected.SpaceIndex, -1, string.Empty, string.Empty);
                        boardManager.SetSpaceOwner(selected.SpaceIndex, string.Empty, -1);
                        return true;
                    }
                }
            }

            return false;
        }

        // Only legal sales are offered, so the even-selling rule holds during auto-liquidation too.
        private List<ForcedSaleOption> CollectForcedSaleOptions(int pawnSlot)
        {
            var options = new List<ForcedSaleOption>();

            IReadOnlyList<PropertyOwnershipState> ownerships = _economyService.GetAllPropertyOwnerships();
            for (int i = 0; i < ownerships.Count; i++)
            {
                PropertyOwnershipState ownership = ownerships[i];
                if (ownership.OwnerPawnSlot != pawnSlot)
                {
                    continue;
                }

                BoardSpaceView space = boardManager.GetSpace(ownership.SpaceIndex);
                if (space == null)
                {
                    continue;
                }

                int level = _economyService.GetPropertyHouses(ownership.SpaceIndex);
                if (level > 0)
                {
                    if (BuildingService.EvaluateSell(ownership.SpaceIndex, pawnSlot).Allowed)
                    {
                        options.Add(new ForcedSaleOption(
                            ownership.SpaceIndex,
                            PropertyBuildingRules.SellRefund(space.houseCost),
                            true));
                    }

                    continue;
                }

                if (EvaluatePropertySale(ownership.SpaceIndex, pawnSlot).Allowed)
                {
                    options.Add(new ForcedSaleOption(
                        ownership.SpaceIndex,
                        PropertyBuildingRules.PropertySellRefund(space.price),
                        false));
                }
            }

            return options;
        }

        private string GetParticipantDisplayName(int pawnSlot)
        {
            string name = turnStateMachine.GetParticipantName(pawnSlot);
            return string.IsNullOrWhiteSpace(name) ? $"Player {pawnSlot + 1}" : name;
        }
    }
}
