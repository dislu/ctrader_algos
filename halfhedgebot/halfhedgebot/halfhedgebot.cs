using cAlgo.API;
using cAlgo.API.Internals;
using System;
using System.Linq;

namespace cAlgo.Robots
{
    [Robot(TimeZone = TimeZones.UTC, AccessRights = AccessRights.None)]
    public class LimitOrderGridBot : Robot
    {
        // --- OPTIMIZATION PARAMETERS ---

        [Parameter("Spread Distance Multiplier", DefaultValue = 1.5, MinValue = 0.1, Step = 0.1)]
        public double SpreadMultiplier { get; set; }

        [Parameter("Volume (Units)", DefaultValue = 1000, MinValue = 1)]
        public double VolumeInUnits { get; set; }

        [Parameter("Profit Threshold (Pips)", DefaultValue = 20, MinValue = 1)]
        public double ProfitThreshold { get; set; }

        [Parameter("Fix Ticks to Close Opposing", DefaultValue = 10, MinValue = 1)]
        public int FixTicks { get; set; }

        [Parameter("Max Unrealized Loss (Currency)", DefaultValue = 50, MinValue = 1)]
        public double MaxUnrealizedLoss { get; set; }

        // --- STATE VARIABLES ---

        private readonly string _label = "GridBot_TrailingLimit";
        private bool _isWaitingToCloseOpposite = false;
        private int _tickCounter = 0;
        private bool _isResetting = false;

        protected override void OnStart()
        {
            // Subscribe to the position closed event
            Positions.Closed += OnPositionClosed;
            
            PlaceInitialOrders();
        }

        protected override void OnTick()
        {
            if (_isResetting) return;

            var managedPositions = Positions.FindAll(_label, SymbolName);

            // 1. Check Max Unrealized Loss Exit Parameter
            double totalUnrealizedProfit = managedPositions.Sum(p => p.NetProfit);
            if (totalUnrealizedProfit <= -MaxUnrealizedLoss && managedPositions.Length > 0)
            {
                Print("Max unrealized loss reached. Closing all positions and orders.");
                ExecuteResetSequence();
                return;
            }

            // 2. Handle the "Fix Ticks" countdown to close the remaining opposing order
            if (_isWaitingToCloseOpposite)
            {
                _tickCounter++;
                if (_tickCounter >= FixTicks)
                {
                    Print($"Waited {FixTicks} ticks. Closing remaining orders/positions.");
                    ExecuteResetSequence();
                }
                return; // Pause trailing stop logic while counting down to reset
            }

            // 3. Monitor Profit Threshold to activate and manage Trailing Stop
            foreach (var position in managedPositions)
            {
                if (position.Pips >= ProfitThreshold)
                {
                    ApplyTrailingStop(position);
                }
            }
        }

        private void ApplyTrailingStop(Position position)
        {
            // We want to trail at a distance of 50% of the threshold
            double trailDistancePips = ProfitThreshold / 2.0;
            double trailDistance = trailDistancePips * Symbol.PipSize;

            if (position.TradeType == TradeType.Buy)
            {
                double newSl = Symbol.Bid - trailDistance;
                
                // Only modify if we don't have a Stop Loss, or if the new SL is higher (locking in more profit)
                // We use a small buffer (0.1 pips) to prevent spamming the server with tiny micro-modifications
                if (!position.StopLoss.HasValue || newSl - position.StopLoss.Value >= Symbol.PipSize * 0.1)
                {
                    ModifyPosition(position, newSl, position.TakeProfit, ProtectionType.Absolute);
                }
            }
            else if (position.TradeType == TradeType.Sell)
            {
                double newSl = Symbol.Ask + trailDistance;
                
                if (!position.StopLoss.HasValue || position.StopLoss.Value - newSl >= Symbol.PipSize * 0.1)
                {
                    ModifyPosition(position, newSl, position.TakeProfit, ProtectionType.Absolute);
                }
            }
        }

        private void OnPositionClosed(PositionClosedEventArgs args)
        {
            if (_isResetting) return;

            if (args.Position.Label == _label && args.Position.SymbolName == SymbolName)
            {
               // If the position closed with a gross profit > 0, it means our trailing stop was hit
                if (args.Position.GrossProfit > 0 && !_isWaitingToCloseOpposite)
                {
                    Print("Trailing stop hit! Secured profit. Starting tick countdown to close remaining order.");
                    _isWaitingToCloseOpposite = true;
                    _tickCounter = 0;
                }
            }
        }

        private void PlaceInitialOrders()
        {
            double spreadDistance = Symbol.Spread * SpreadMultiplier;

            double buyLimitPrice = Symbol.Ask - spreadDistance;
            double sellLimitPrice = Symbol.Bid + spreadDistance;

            PlaceLimitOrder(TradeType.Buy, SymbolName, VolumeInUnits, buyLimitPrice, _label);
            PlaceLimitOrder(TradeType.Sell, SymbolName, VolumeInUnits, sellLimitPrice, _label);
            
            Print($"Placed Buy Limit at {buyLimitPrice} and Sell Limit at {sellLimitPrice}");
        }

        private void ExecuteResetSequence()
        {
            _isResetting = true; // Block OnTick and OnPositionClosed events during teardown

            // Close open positions
            foreach (var position in Positions.FindAll(_label, SymbolName))
            {
                ClosePosition(position);
            }

            // Cancel pending limit orders
            foreach (var order in PendingOrders.Where(o => o.Label == _label && o.SymbolName == SymbolName).ToList())
            {
                CancelPendingOrder(order);
            }

            // Reset state
            _isWaitingToCloseOpposite = false;
            _tickCounter = 0;
            _isResetting = false;

            // Restart cycle
            PlaceInitialOrders();
        }
    }
}