using System;
using System.Linq;
using cAlgo.API;
using cAlgo.API.Indicators;

namespace cAlgo.Robots
{
    [Robot(TimeZone = TimeZones.UTC, AccessRights = AccessRights.None)]
    public class SmartSilverGrid : Robot
    {
        [Parameter("Max Orders per Side", DefaultValue = 10)]
        public int MaxOrders { get; set; }

        [Parameter("ATR Period", DefaultValue = 14)]
        public int AtrPeriod { get; set; }

        [Parameter("ATR Multiplier", DefaultValue = 1.5)]
        public double AtrMultiplier { get; set; }

        [Parameter("Min Step (Pips)", DefaultValue = 120)]
        public double MinStep { get; set; }

        [Parameter("Max Step (Pips)", DefaultValue = 350)]
        public double MaxStep { get; set; }

        [Parameter("Profit Lock %", DefaultValue = 50)]
        public double ProfitLockPercent { get; set; }

        [Parameter("Min Profit Step ($)", DefaultValue = 10)]
        public double MinProfitStep { get; set; }

        [Parameter("Global Drop %", DefaultValue = 30)]
        public double DropPercentage { get; set; }

        private AverageTrueRange _atr;
        private double _maxUnrealizedProfit = 0;
        private double _lastLockedProfit = 0;
        private double _dynamicTrigger = 0;
        private bool _isResetting = false;

        private const string MyLabel = "Smart_XAG_Grid";

        protected override void OnStart()
        {
            _atr = Indicators.AverageTrueRange(AtrPeriod, MovingAverageType.Simple);
            _dynamicTrigger = (Symbol.VolumeInUnitsMin * (MinStep * Symbol.PipSize)) * 2;
            PlaceGrid();
        }

        private double GetDynamicStepPips()
        {
            double atrInPips = _atr.Result.LastValue / Symbol.PipSize;
            double step = Math.Clamp(atrInPips * AtrMultiplier, MinStep, MaxStep);
            return step;
        }

        private void PlaceGrid()
        {
            double minVol = Symbol.VolumeInUnitsMin;
            double step = GetDynamicStepPips();

            double meanPriceBuy = Symbol.Ask;
            double meanPriceSell = Symbol.Bid;

            for (int i = 1; i <= MaxOrders; i++)
            {
                double offset = i * step * Symbol.PipSize;
                double volume = Symbol.NormalizeVolumeInUnits((minVol * i) / (step / MinStep));

                if (i == 1)
                {
                    // Level 1: Reversion (Limit Orders)
                    PlaceLimitOrder(TradeType.Sell, SymbolName, volume, Symbol.Ask + offset, MyLabel, null, meanPriceSell);
                    PlaceLimitOrder(TradeType.Buy, SymbolName, volume, Symbol.Bid - offset, MyLabel, null, meanPriceBuy);
                }
                else
                {
                    // Level 2+: Trend (Stop Orders)
                    PlaceStopOrder(TradeType.Buy, SymbolName, volume, Symbol.Ask + offset, MyLabel);
                    PlaceStopOrder(TradeType.Sell, SymbolName, volume, Symbol.Bid - offset, MyLabel);
                }
            }
        }

        protected override void OnTick()
        {
            var positions = Positions.Where(p => p.Label == MyLabel).ToList();
            if (!positions.Any()) return;

            double currentProfit = positions.Sum(p => p.NetProfit);

            if (currentProfit >= _dynamicTrigger && currentProfit > _maxUnrealizedProfit)
                _maxUnrealizedProfit = currentProfit;

            if (_maxUnrealizedProfit >= _lastLockedProfit + MinProfitStep)
            {
                _lastLockedProfit = _maxUnrealizedProfit;
                double targetLock = _maxUnrealizedProfit * (ProfitLockPercent / 100.0);
                double totalVolume = positions.Sum(p => p.VolumeInUnits);

                foreach (var pos in positions)
                {
                    if (pos.TakeProfit != null) continue; // Skip Level 1

                    double lockProfit = targetLock * (pos.VolumeInUnits / totalVolume);
                    double priceMove = lockProfit / pos.VolumeInUnits;
                    double newSL = (pos.TradeType == TradeType.Buy) ? Symbol.Bid - priceMove : Symbol.Ask + priceMove;

                    // Modern Instance-based Modification
                    if (pos.TradeType == TradeType.Buy && (pos.StopLoss == null || newSL > pos.StopLoss))
                        pos.ModifyStopLossPrice(newSL);
                    else if (pos.TradeType == TradeType.Sell && (pos.StopLoss == null || newSL < pos.StopLoss))
                        pos.ModifyStopLossPrice(newSL);
                }
            }

            // Global Kill Switch
            if (_maxUnrealizedProfit > 0 && !_isResetting && currentProfit <= (_maxUnrealizedProfit * (1 - DropPercentage / 100.0)))
            {
                _isResetting = true;
                foreach (var pos in positions) pos.Close();
                foreach (var order in PendingOrders.Where(o => o.Label == MyLabel)) order.Cancel();
                Timer.Start(1);
            }
        }

        protected override void OnTimer()
        {
            if (Positions.Any(p => p.Label == MyLabel)) return;
            Timer.Stop();
            _maxUnrealizedProfit = 0;
            _lastLockedProfit = 0;
            PlaceGrid();
            _isResetting = false;
        }
    }
}