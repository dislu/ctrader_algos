using System;
using System.Linq;
using cAlgo.API;
using cAlgo.API.Indicators;
using cAlgo.API.Internals;

namespace cAlgo.Robots
{
    [Robot(TimeZone = TimeZones.UTC, AccessRights = AccessRights.None)]
    public class SilverTrendBreakoutGridV5 : Robot
    {
        #region Parameters - Grid Strategy
        [Parameter("Max Orders per Side", DefaultValue = 10, MinValue = 1, Group = "Grid")]
        public int MaxOrders { get; set; }

        [Parameter("Grid Step (Price Units)", DefaultValue = 0.20, Group = "Grid")]
        public double GridStep { get; set; }

        [Parameter("Volume Multiplier", DefaultValue = 1.3, MinValue = 1.0, Group = "Grid")]
        public double VolMultiplier { get; set; }

        [Parameter("Enable Session Filter", DefaultValue = true, Group = "Filters")]
        public bool UseSession { get; set; }

        [Parameter("Start UTC (HH:mm)", DefaultValue = "07:00", Group = "Filters")]
        public string StartTimeStr { get; set; }

        [Parameter("End UTC (HH:mm)", DefaultValue = "20:00", Group = "Filters")]
        public string EndTimeStr { get; set; }

        [Parameter("Enable RSI Momentum", DefaultValue = true, Group = "Filters")]
        public bool UseRsi { get; set; }
        
        [Parameter("RSI Overbought (No Buy)", DefaultValue = 75, Group = "Filters")]
        public double RsiOB { get; set; }

        [Parameter("RSI Oversold (No Sell)", DefaultValue = 25, Group = "Filters")]
        public double RsiOS { get; set; }
        #endregion

        #region Parameters - Profit/Loss Protection
        [Parameter("Trail Start ($)", DefaultValue = 20, Group = "Protection")]
        public double TrailStart { get; set; }

        [Parameter("Profit Drop % (to Reset)", DefaultValue = 50, Group = "Protection")]
        public double DropPercent { get; set; }

        [Parameter("Hard Loss Limit ($)", DefaultValue = 100, Group = "Protection")]
        public double LossLimit { get; set; }
        #endregion

        private double _baselineEquity;
        private double _peakGain;
        private bool _isEngaged;
        private RelativeStrengthIndex _rsi;
        private TimeSpan _startTime;
        private TimeSpan _endTime;
        private const string Label = "SilverBreakout_V5";

        protected override void OnStart()
        {
            _rsi = Indicators.RelativeStrengthIndex(Bars.ClosePrices, 14);
            _startTime = TimeSpan.Parse(StartTimeStr);
            _endTime = TimeSpan.Parse(EndTimeStr);
            
            ResetCycleAndEquity();
        }

        protected override void OnTick()
        {
            var positions = Positions.Where(p => p.Label == Label).ToArray();
            var pendingOrders = PendingOrders.Where(o => o.Label == Label).ToArray();
            double currentGain = Account.Equity - _baselineEquity;

            // 1. Mark the cycle as "In Trade" if any position opens
            if (positions.Length > 0) _isEngaged = true;

            // 2. SAFETY: Hard Loss Reset
            if (currentGain <= -LossLimit)
            {
                FullCleanupAndReset("Hard Loss Threshold Hit");
                return;
            }

            // 3. PROFIT PROTECTION: Peak tracking + Drop check
            if (currentGain >= TrailStart)
            {
                if (currentGain > _peakGain) 
                {
                    _peakGain = currentGain;
                    Print("New Cycle Peak: ${0:F2}. Drop exit set at: ${1:F2}", _peakGain, GetDropThreshold());
                }

                if (currentGain <= GetDropThreshold())
                {
                    FullCleanupAndReset(string.Format("Profit Drop Trigger: Gain ${0:F2} fell from Peak ${1:F2}", currentGain, _peakGain));
                    return;
                }
            }

            // 4. CYCLE COMPLETE: If we were in a trade and now we are flat, clear the pending "ghost" orders
            if (_isEngaged && positions.Length == 0)
            {
                FullCleanupAndReset("Trade cycle finished (TP/SL/Manual Close).");
                return;
            }

            // 5. INITIALIZATION: Only place a fresh grid if Session and Momentum are healthy
            if (!_isEngaged && positions.Length == 0 && pendingOrders.Length == 0)
            {
                if (IsSessionActive() && IsMomentumSafe())
                {
                    InitializeBreakoutGrid();
                }
            }
        }

        private bool IsSessionActive()
        {
            if (!UseSession) return true;
            var now = Server.Time.TimeOfDay;
            return _startTime < _endTime 
                ? (now >= _startTime && now <= _endTime)
                : (now >= _startTime || now <= _endTime);
        }

        private bool IsMomentumSafe()
        {
            if (!UseRsi) return true;
            double rsiVal = _rsi.Result.LastValue;
            // Prevent entering at extremes where reversals are likely
            return rsiVal > RsiOS && rsiVal < RsiOB;
        }

        private double GetDropThreshold() => _peakGain * (1 - (DropPercent / 100.0));

        private void FullCleanupAndReset(string reason)
        {
            Print("Resetting Bot: {0}", reason);
            
            foreach (var p in Positions.Where(pos => pos.Label == Label)) ClosePosition(p);
            foreach (var o in PendingOrders.Where(ord => ord.Label == Label)) CancelPendingOrder(o);
            
            ResetCycleAndEquity();
        }

        private void ResetCycleAndEquity()
        {
            _isEngaged = false;
            _peakGain = 0;
            _baselineEquity = Account.Equity;
        }

        private void InitializeBreakoutGrid()
        {
            Print("Initializing Breakout Grid. RSI: {0:F2}", _rsi.Result.LastValue);
            
            double baseVol = Symbol.VolumeInUnitsMin;

            for (int i = 1; i <= MaxOrders; i++)
            {
                double dist = i * GridStep;
                double vol = Symbol.NormalizeVolumeInUnits(baseVol * Math.Pow(VolMultiplier, i - 1));

                // BREAKOUT LOGIC:
                // Buy STOPS above current price (Trend Following)
                // Sell STOPS below current price (Trend Following)
                PlaceStopOrder(TradeType.Buy, SymbolName, vol, Symbol.Ask + dist, Label);
                PlaceStopOrder(TradeType.Sell, SymbolName, vol, Symbol.Bid - dist, Label);
            }
        }
    }
}