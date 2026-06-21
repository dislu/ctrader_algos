using System;
using System.Linq;
using cAlgo.API;
using cAlgo.API.Indicators;
using cAlgo.API.Internals;
using cAlgo.Indicators;

namespace cAlgo_GridFibonacci
{
    [Robot(TimeZone = TimeZones.UTC, AccessRights = AccessRights.None)]
    public class GridFibonacciGlobal : Robot
    {
        [Parameter("Pip Distance", DefaultValue = 10, MinValue = 1)]
        public double PipDistance { get; set; }

        [Parameter("Label Tag", DefaultValue = "FibGrid_XAUUSD")]
        public string LabelTag { get; set; }

        private int _longFibIndex = 0;
        private int _shortFibIndex = 0;

        protected override void OnStart()
        {
            PlaceSideOrder(TradeType.Buy, _longFibIndex);
            PlaceSideOrder(TradeType.Sell, _shortFibIndex);
        }

        protected override void OnTick()
        {
            // 1. Combined Total (Long + Short) Profit Check
            var allPositions = Positions.FindAll(LabelTag, SymbolName);
            
            if (allPositions.Length > 0)
            {
                double globalNetProfit = allPositions.Sum(p => p.NetProfit);

                if (globalNetProfit > 0)
                {
                    Print("Global Net Profit is positive ({0}). Closing ALL Long and Short positions.", globalNetProfit);
                    
                    foreach (var position in allPositions)
                    {
                        ClosePosition(position);
                    }

                    _longFibIndex = 0;
                    _shortFibIndex = 0;

                    PlaceSideOrder(TradeType.Buy, _longFibIndex);
                    PlaceSideOrder(TradeType.Sell, _shortFibIndex);
                    return; 
                }
            }

            // 2. Individual Side Profit Check
            HandleIndividualSideManagement(TradeType.Buy);
            HandleIndividualSideManagement(TradeType.Sell);
        }

        private void HandleIndividualSideManagement(TradeType tradeType)
        {
            var sidePositions = Positions.FindAll(LabelTag, SymbolName, tradeType);

            if (sidePositions.Length > 0)
            {
                double sideNetProfit = sidePositions.Sum(p => p.NetProfit);

                if (sideNetProfit > 0)
                {
                    Print("Individual {0} basket profit is positive ({1}). Closing side positions.", tradeType, sideNetProfit);
                    
                    foreach (var position in sidePositions)
                    {
                        ClosePosition(position);
                    }

                    if (tradeType == TradeType.Buy)
                        _longFibIndex++;
                    else
                        _shortFibIndex++;

                    PlaceSideOrder(tradeType, tradeType == TradeType.Buy ? _longFibIndex : _shortFibIndex);
                }
            }
            else
            {
                var pendingOrders = PendingOrders.Where(o => o.Label == LabelTag && o.TradeType == tradeType);
                if (!pendingOrders.Any())
                {
                    PlaceSideOrder(tradeType, tradeType == TradeType.Buy ? _longFibIndex : _shortFibIndex);
                }
            }
        }

        private void PlaceSideOrder(TradeType tradeType, int fibIndex)
        {
            double rawVolume = CalculateFibVolumeUnits(fibIndex);
            double normalizedVolume = Symbol.NormalizeVolumeInUnits(rawVolume, RoundingMode.ToNearest);

            if (tradeType == TradeType.Buy)
            {
                double targetPrice = Symbol.Bid - (PipDistance * Symbol.PipSize);
                PlaceLimitOrder(TradeType.Buy, SymbolName, normalizedVolume, targetPrice, LabelTag);
            }
            else
            {
                double targetPrice = Symbol.Ask + (PipDistance * Symbol.PipSize);
                PlaceLimitOrder(TradeType.Sell, SymbolName, normalizedVolume, targetPrice, LabelTag);
            }
        }

        private double CalculateFibVolumeUnits(int index)
        {
            if (index == 0) return 1;
            if (index == 1) return 2;

            int prev2 = 1; 
            int prev1 = 2; 
            int current = 3;

            for (int i = 2; i <= index; i++)
            {
                current = prev1 + prev2;
                prev2 = prev1;
                prev1 = current;
            }

            return current;
        }
    }
}