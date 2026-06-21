using System;
using System.Linq;
using cAlgo.API;
using cAlgo.API.Internals;

namespace cAlgo.Robots
{
    [Robot(TimeZone = TimeZones.UTC, AccessRights = AccessRights.None)]
    public class SilverDynamicProtector : Robot
    {
        [Parameter("Step Distance (Pips)", DefaultValue = 250)] // $2.50 move in XAG
        public double StepPips { get; set; }

        [Parameter("Max Orders per Side", DefaultValue = 10)]
        public int MaxOrders { get; set; }

        [Parameter("Take Profit (Pips)", DefaultValue = 250)]
        public double TakeProfitPips { get; set; }

        [Parameter("Profit Drop % (to Reset)", DefaultValue = 50)]
        public double DropPercentage { get; set; }

        private double _maxUnrealizedProfit = 0;
        private double _dynamicTrigger = 0;
        private int _previousManagedPositionCount = 0;
        private const string MyLabel = "XAG_Dynamic_Grid";

        protected override void OnStart()
        {
            _dynamicTrigger = (Symbol.VolumeInUnitsMin * (StepPips * Symbol.PipSize)) * 2;
            Print("Dynamic Profit Trigger set to: ${0}", _dynamicTrigger);

            _previousManagedPositionCount = Positions.Count(p => p.Label == MyLabel);
            
            ResetAndPlaceGrid();
        }

        private void CloseAllManagedExposure()
        {
            // Snapshot first so collection changes during close/cancel do not skip items.
            var positionsToClose = Positions.Where(p => p.Label == MyLabel).ToList();
            var ordersToCancel = PendingOrders.Where(o => o.Label == MyLabel).ToList();

            foreach (var pos in positionsToClose)
                ClosePosition(pos);

            foreach (var order in ordersToCancel)
                CancelPendingOrder(order);
        }

        private void PlaceMeanReversionLadder()
        {
            double minVol = Symbol.VolumeInUnitsMin;
            double stepDistance = StepPips * Symbol.PipSize;

            for (int i = 1; i <= MaxOrders; i++)
            {
                double scaledVolume = Symbol.NormalizeVolumeInUnits(minVol * i);
                double buyLimitPrice = Symbol.Bid - (i * stepDistance);
                double sellLimitPrice = Symbol.Ask + (i * stepDistance);

                PlaceLimitOrder(TradeType.Buy, SymbolName, scaledVolume, buyLimitPrice, MyLabel, null, TakeProfitPips);
                PlaceLimitOrder(TradeType.Sell, SymbolName, scaledVolume, sellLimitPrice, MyLabel, null, TakeProfitPips);
            }
        }

        private void ResetAndPlaceGrid(bool closeExistingExposure = true)
        {
            if (closeExistingExposure)
                CloseAllManagedExposure();

            _previousManagedPositionCount = 0;
            _maxUnrealizedProfit = 0;

            PlaceMeanReversionLadder();
        }

        protected override void OnTick()
        {
            var managedPositions = Positions.Where(p => p.Label == MyLabel).ToList();
            int currentManagedPositionCount = managedPositions.Count;

            if (_previousManagedPositionCount > 0 && currentManagedPositionCount == 0)
            {
                Print("All managed positions were closed manually. Resetting grid immediately.");
                ResetAndPlaceGrid();
                return;
            }

            double currentProfit = managedPositions.Sum(p => p.NetProfit);

            // Use the dynamic trigger to start the "Max Profit" tracking
            if (currentProfit >= _dynamicTrigger && currentProfit > _maxUnrealizedProfit)
                _maxUnrealizedProfit = currentProfit;

            if (_maxUnrealizedProfit > 0)
            {
                double dropThreshold = _maxUnrealizedProfit * (1 - (DropPercentage / 100.0));
                
                if (currentProfit <= dropThreshold)
                {
                    Print("Dynamic Reset! High: {0}, Current: {1}", _maxUnrealizedProfit, currentProfit);
                    CloseAllManagedExposure();
                    ResetAndPlaceGrid(false);
                    return;
                }
            }

            _previousManagedPositionCount = currentManagedPositionCount;
        }
    }
}