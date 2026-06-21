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

        [Parameter("Profit Drop % (to Reset)", DefaultValue = 50)]
        public double DropPercentage { get; set; }

        private double _maxUnrealizedProfit = 0;
        private double _dynamicTrigger = 0;
        private const string MyLabel = "XAG_Dynamic_Grid";

        protected override void OnStart()
        {
            // Calculate a trigger based on 2 successful steps of the smallest order
            // This ensures we actually hit the trigger in 2026 volatility
            _dynamicTrigger = (Symbol.VolumeInUnitsMin * (StepPips * Symbol.PipSize)) * 2;
            Print("Dynamic Profit Trigger set to: ${0}", _dynamicTrigger);
            
            ResetAndPlaceGrid();
        }

        private void ResetAndPlaceGrid()
        {
            foreach (var pos in Positions.Where(p => p.Label == MyLabel)) ClosePosition(pos);
            foreach (var order in PendingOrders.Where(o => o.Label == MyLabel)) CancelPendingOrder(order);
            
            _maxUnrealizedProfit = 0;
            double minVol = Symbol.VolumeInUnitsMin;

            for (int i = 1; i <= MaxOrders; i++)
            {
                double offset = i * StepPips * Symbol.PipSize;
                double scaledVolume = Symbol.NormalizeVolumeInUnits(minVol * i);

                PlaceStopOrder(TradeType.Buy, SymbolName, scaledVolume, Symbol.Ask + offset, MyLabel);
                PlaceStopOrder(TradeType.Sell, SymbolName, scaledVolume, Symbol.Bid - offset, MyLabel);
            }
        }

        protected override void OnTick()
        {
            double currentProfit = Positions.Where(p => p.Label == MyLabel).Sum(p => p.NetProfit);

            // Use the dynamic trigger to start the "Max Profit" tracking
            if (currentProfit >= _dynamicTrigger && currentProfit > _maxUnrealizedProfit)
                _maxUnrealizedProfit = currentProfit;

            if (_maxUnrealizedProfit > 0)
            {
                double dropThreshold = _maxUnrealizedProfit * (1 - (DropPercentage / 100.0));
                
                if (currentProfit <= dropThreshold)
                {
                    Print("Dynamic Reset! High: {0}, Current: {1}", _maxUnrealizedProfit, currentProfit);
                    ResetAndPlaceGrid();
                }
            }
        }
    }
}