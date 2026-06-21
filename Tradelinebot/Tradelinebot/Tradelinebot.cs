using System;
using System.Linq;
using cAlgo.API;
using cAlgo.API.Indicators;
using cAlgo.API.Internals;

namespace cAlgo.Robots
{
    [Robot(TimeZone = TimeZones.UTC)]
    public class TradelineBot : Robot
    {
        [Parameter("Quantity (Lots)", DefaultValue = 0.01, MinValue = 0.01, Step = 0.01, Group = "Risk")]
        public double Quantity { get; set; }

        [Parameter("Use Virtual (Hidden) SL/TP", DefaultValue = true, Group = "Risk")]
        public bool UseVirtualExits { get; set; }

        [Parameter("SL Offset (Pips)", DefaultValue = 2, MinValue = 0, Group = "Risk")]
        public double SlOffset { get; set; }

        [Parameter("Use Trailing Stop", DefaultValue = true, Group = "Risk")]
        public bool UseTrailing { get; set; }

        [Parameter("Trigger Trailing (Pips)", DefaultValue = 2.0, MinValue = 0.1, Group = "Risk")]
        public double TriggerPips { get; set; }

        [Parameter("Trailing Level (Pips)", DefaultValue = 1.0, MinValue = 0.1, Group = "Risk")]
        public double TrailingPips { get; set; }

        [Parameter("Pivot Period", DefaultValue = 5, MinValue = 3, MaxValue = 15, Group = "Strict Logic")]
        public int PivotPeriod { get; set; }

        [Parameter("Z-Score Threshold", DefaultValue = 2.1, MinValue = 1.5, MaxValue = 3.5, Step = 0.1, Group = "Monte Carlo")]
        public double ZThreshold { get; set; }

        [Parameter("Max ATR Multiplier", DefaultValue = 2.5, MinValue = 1.0, MaxValue = 4.0, Step = 0.1, Group = "Volatility")]
        public double MaxAtrMultiplier { get; set; }

        [Parameter("Start Hour (UTC)", DefaultValue = 8, Group = "Time")]
        public int StartHour { get; set; }

        [Parameter("End Hour (UTC)", DefaultValue = 20, Group = "Time")]
        public int EndHour { get; set; }

        private SimpleMovingAverage _sma;
        private StandardDeviation _sd;
        private AverageTrueRange _atr;

        protected override void OnStart()
        {
            _sma = Indicators.SimpleMovingAverage(Bars.ClosePrices, 20);
            _sd = Indicators.StandardDeviation(Bars.ClosePrices, 20, MovingAverageType.Simple);
            _atr = Indicators.AverageTrueRange(14, MovingAverageType.Simple);
        }

        protected override void OnTick()
        {
            foreach (var pos in Positions.FindAll("StrictMC"))
            {
                // 1. Trailing Stop Logic (Using standard ModifyPosition)
                if (UseTrailing)
                {
                    double currentPips = pos.Pips;
                    if (currentPips >= TriggerPips)
                    {
                        double newSl = (pos.TradeType == TradeType.Buy) 
                            ? pos.EntryPrice + (TrailingPips * Symbol.PipSize) 
                            : pos.EntryPrice - (TrailingPips * Symbol.PipSize);

                        if (pos.TradeType == TradeType.Buy && (!pos.StopLoss.HasValue || newSl > pos.StopLoss.Value))
                        {
                            ModifyPosition(pos, newSl, pos.TakeProfit);
                        }
                        else if (pos.TradeType == TradeType.Sell && (!pos.StopLoss.HasValue || newSl < pos.StopLoss.Value))
                        {
                            ModifyPosition(pos, newSl, pos.TakeProfit);
                        }
                    }
                }

                // 2. Virtual Exit Monitoring
                if (UseVirtualExits)
                {
                    bool shouldClose = false;
                    double currentPrice = (pos.TradeType == TradeType.Buy) ? Symbol.Bid : Symbol.Ask;

                    if (pos.TradeType == TradeType.Buy && pos.StopLoss.HasValue && currentPrice <= pos.StopLoss.Value) shouldClose = true;
                    if (pos.TradeType == TradeType.Sell && pos.StopLoss.HasValue && currentPrice >= pos.StopLoss.Value) shouldClose = true;

                    double currentMean = _sma.Result.Last(0);
                    if (pos.TradeType == TradeType.Buy && currentPrice >= currentMean) shouldClose = true;
                    if (pos.TradeType == TradeType.Sell && currentPrice <= currentMean) shouldClose = true;

                    if (shouldClose) ClosePosition(pos);
                }
            }
        }

        protected override void OnBar()
        {
            if (HandleFridayFlattening()) return;
            if (Server.Time.Hour < StartHour || Server.Time.Hour >= EndHour) return;
            if (Positions.Count > 0) return;

            int signalIndex = Bars.Count - 1 - PivotPeriod;
            
            if (CheckSignal(signalIndex, true)) 
                ExecuteOrder(TradeType.Sell, signalIndex);
            else if (CheckSignal(signalIndex, false)) 
                ExecuteOrder(TradeType.Buy, signalIndex);
        }

        private bool CheckSignal(int index, bool isHigh)
        {
            if (index <= 20 || index >= Bars.Count) return false;

            double price = isHigh ? Bars.HighPrices[index] : Bars.LowPrices[index];
            double zScore = (price - _sma.Result[index]) / _sd.Result[index];
            double barRange = Bars.HighPrices[index] - Bars.LowPrices[index];
            
            bool isPivot = IsStrictPivot(index, isHigh);
            bool isVolatilitySafe = barRange <= (_atr.Result[index] * MaxAtrMultiplier);

            return isHigh ? (isPivot && zScore >= ZThreshold && isVolatilitySafe) 
                          : (isPivot && zScore <= -ZThreshold && isVolatilitySafe);
        }

        private void ExecuteOrder(TradeType type, int index)
        {
            double pivotPrice = type == TradeType.Sell ? Bars.HighPrices[index] : Bars.LowPrices[index];
            double sl = type == TradeType.Sell ? pivotPrice + (SlOffset * Symbol.PipSize) : pivotPrice - (SlOffset * Symbol.PipSize);
            double tp = _sma.Result.Last(0);

            ExecuteMarketOrder(type, SymbolName, Symbol.QuantityToVolumeInUnits(Quantity), "StrictMC", sl, tp);
        }

        private bool HandleFridayFlattening()
        {
            if (Server.Time.DayOfWeek == DayOfWeek.Friday && Server.Time.Hour >= 19)
            {
                foreach (var pos in Positions.FindAll("StrictMC")) ClosePosition(pos);
                return true;
            }
            return false;
        }

        private bool IsStrictPivot(int index, bool isHigh)
        {
            for (int j = 1; j <= PivotPeriod; j++)
            {
                if (isHigh && (Bars.HighPrices[index] < Bars.HighPrices[index - j] || Bars.HighPrices[index] < Bars.HighPrices[index + j])) return false;
                if (!isHigh && (Bars.LowPrices[index] > Bars.LowPrices[index - j] || Bars.LowPrices[index] > Bars.LowPrices[index + j])) return false;
            }
            return true;
        }

        protected override double GetFitness(GetFitnessArgs args)
        {
            if (args.TotalTrades < 30 || args.MaxEquityDrawdownPercentages > 10.0) return double.MinValue;
            return args.NetProfit * args.ProfitFactor;
        }
    }
}