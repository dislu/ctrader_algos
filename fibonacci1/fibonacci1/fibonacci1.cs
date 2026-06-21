using System;
using System.Linq;
using cAlgo.API;
using cAlgo.API.Indicators;
using cAlgo.API.Internals;
using cAlgo.Indicators;

namespace cAlgo_GridFibonacci
{
    // Define the evaluation frequencies for the optimization parameter
    public enum EvaluationFrequency
    {
        OnEveryTick,
        Every5Seconds,
        Every15Seconds,
        Every30Seconds,
        Every1Minute,
        Every2Minutes,
        Every3Minutes,
        Every5Minutes
    }

    [Robot(TimeZone = TimeZones.UTC, AccessRights = AccessRights.None)]
    public class GridFibonacciGlobal : Robot
    {
        [Parameter("Base Lots", DefaultValue = 0.01, MinValue = 0.01, Step = 0.01)]
        public double BaseLots { get; set; }

        [Parameter("Max Basket Loss (Daily ATR Multiplier)", DefaultValue = 1.5, MinValue = 0.1, Step = 0.1)]
        public double MaxBasketLossMultiplier { get; set; }

        [Parameter("Evaluation Frequency", DefaultValue = EvaluationFrequency.OnEveryTick)]
        public EvaluationFrequency EvalFrequency { get; set; }

        [Parameter("Grid Distance (ATR Multiplier)", DefaultValue = 1.0, MinValue = 0.1, Step = 0.1)]
        public double AtrGridMultiplier { get; set; }

        [Parameter("Label Tag", DefaultValue = "FibGrid_XAUUSD")]
        public string LabelTag { get; set; }

        private int _longFibIndex = 0;
        private int _shortFibIndex = 0;
        private bool _isProcessingCycle = false;
        
        // Indicators & Timing
        private AverageTrueRange _atrGrid;
        private AverageTrueRange _atrDaily;
        private Bars _gridSeries;
        private Bars _dailySeries;
        private DateTime _lastExecutionTime;

        protected override void OnStart()
        {
            _lastExecutionTime = Time;

            // 1. Initialize ATR for Grid Spacing (Uses 1-Hour chart to establish steady structural volatility)
            _gridSeries = MarketData.GetBars(TimeFrame.Hour, SymbolName);
            _atrGrid = Indicators.AverageTrueRange(_gridSeries, 14, MovingAverageType.Exponential);

            // 2. Initialize ATR for Maximum Basket Loss (Uses Daily chart to capture structural daily volatility)
            _dailySeries = MarketData.GetBars(TimeFrame.Daily, SymbolName);
            _atrDaily = Indicators.AverageTrueRange(_dailySeries, 14, MovingAverageType.Exponential);

            // Seed initial market orders to activate both sides
            CheckAndReplenishGrid(TradeType.Buy);
            CheckAndReplenishGrid(TradeType.Sell);
        }

        protected override void OnTick()
        {
            if (_isProcessingCycle) return;

            // Check if the user-defined evaluation window has passed
            if (!IsEvaluationTime()) return;

            var allPositions = Positions.FindAll(LabelTag, SymbolName);
            if (allPositions.Length == 0) 
            {
                CheckAndReplenishGrid(TradeType.Buy);
                CheckAndReplenishGrid(TradeType.Sell);
                return;
            }

            double globalNetProfit = allPositions.Sum(p => p.NetProfit);

            // 1. Dynamic Maximum Basket Loss Check (Based on Daily Volatility)
            double maxAllowedLossMoney = CalculateDynamicMaxLossEquity();
            
            if (globalNetProfit <= -maxAllowedLossMoney)
            {
                _isProcessingCycle = true;
                Print("CRITICAL: Dynamic Max Basket Loss breached (-{0:C2}). Closing all positions.", maxAllowedLossMoney);
                CloseAllPositionsAndPending();
                _longFibIndex = 0;
                _shortFibIndex = 0;
                _isProcessingCycle = false;
                return;
            }

            // 2. Combined Global Profit Take Check
            if (globalNetProfit > 0)
            {
                _isProcessingCycle = true;
                Print("Global Net Profit is positive ({0:C2}). Resetting all grids.", globalNetProfit);
                CloseAllPositionsAndPending();
                _longFibIndex = 0;
                _shortFibIndex = 0;
                _isProcessingCycle = false;
                return; 
            }

            // 3. Individual Side Profit Check
            HandleSideManagement(TradeType.Buy, ref _longFibIndex);
            HandleSideManagement(TradeType.Sell, ref _shortFibIndex);
        }

        private void HandleSideManagement(TradeType tradeType, ref int fibIndex)
        {
            var sidePositions = Positions.FindAll(LabelTag, SymbolName, tradeType);

            if (sidePositions.Length > 0)
            {
                double sideNetProfit = sidePositions.Sum(p => p.NetProfit);

                if (sideNetProfit > 0)
                {
                    _isProcessingCycle = true;
                    Print("Side {0} basket profit positive ({1:C2}). Closing side.", tradeType, sideNetProfit);
                    
                    CancelPendingOrders(tradeType);
                    foreach (var position in sidePositions)
                    {
                        ClosePosition(position);
                    }

                    fibIndex = 0; 
                    _isProcessingCycle = false;
                }
            }
            
            CheckAndReplenishGrid(tradeType);
        }

        private void CheckAndReplenishGrid(TradeType tradeType)
        {
            if (_isProcessingCycle) return;

            var sidePositions = Positions.FindAll(LabelTag, SymbolName, tradeType);
            var pendingOrders = PendingOrders.Where(o => o.Label == LabelTag && o.SymbolName == SymbolName && o.TradeType == tradeType);

            if (sidePositions.Length == 0 && !pendingOrders.Any())
            {
                double volume = CalculateFibVolumeUnits(tradeType == TradeType.Buy ? _longFibIndex : _shortFibIndex);
                ExecuteMarketOrder(tradeType, SymbolName, volume, LabelTag);
                return;
            }

            if (sidePositions.Length > 0 && !pendingOrders.Any())
            {
                if (tradeType == TradeType.Buy) _longFibIndex++;
                else _shortFibIndex++;

                PlaceGridLimitOrder(tradeType, tradeType == TradeType.Buy ? _longFibIndex : _shortFibIndex);
            }
        }

        private void PlaceGridLimitOrder(TradeType tradeType, int fibIndex)
        {
            double volume = CalculateFibVolumeUnits(fibIndex);
            
            // Calculate dynamic pip distance based on ATR value converted to Pips
            double dynamicPipDistance = (_atrGrid.Result.LastValue / Symbol.PipSize) * AtrGridMultiplier;
            
            if (tradeType == TradeType.Buy)
            {
                double targetPrice = Symbol.Bid - (dynamicPipDistance * Symbol.PipSize);
                PlaceLimitOrder(TradeType.Buy, SymbolName, volume, targetPrice, LabelTag);
            }
            else
            {
                double targetPrice = Symbol.Ask + (dynamicPipDistance * Symbol.PipSize);
                PlaceLimitOrder(TradeType.Sell, SymbolName, volume, targetPrice, LabelTag);
            }
        }

        private double CalculateDynamicMaxLossEquity()
        {
            // Converts Daily ATR volatility into a monetary value adjusted to base lot allocation size
            double atrInPips = _atrDaily.Result.LastValue / Symbol.PipSize;
            double monetaryValuePerPip = Symbol.PipValue * Symbol.QuantityToVolumeInUnits(BaseLots);
            
            return atrInPips * monetaryValuePerPip * MaxBasketLossMultiplier;
        }

        private bool IsEvaluationTime()
        {
            if (EvalFrequency == EvaluationFrequency.OnEveryTick) return true;

            TimeSpan elapsed = Time - _lastExecutionTime;
            double secondsRequired = 0;

            switch (EvalFrequency)
            {
                case EvaluationFrequency.Every5Seconds: secondsRequired = 5; break;
                case EvaluationFrequency.Every15Seconds: secondsRequired = 15; break;
                case EvaluationFrequency.Every30Seconds: secondsRequired = 30; break;
                case EvaluationFrequency.Every1Minute: secondsRequired = 60; break;
                case EvaluationFrequency.Every2Minutes: secondsRequired = 120; break;
                case EvaluationFrequency.Every3Minutes: secondsRequired = 180; break;
                case EvaluationFrequency.Every5Minutes: secondsRequired = 300; break;
            }

            if (elapsed.TotalSeconds >= secondsRequired)
            {
                _lastExecutionTime = Time;
                return true;
            }

            return false;
        }

        private double CalculateFibVolumeUnits(int index)
        {
            double factor = 1;
            if (index > 0)
            {
                if (index == 1) factor = 2;
                else
                {
                    int prev2 = 1; int prev1 = 2; int current = 3;
                    for (int i = 2; i <= index; i++)
                    {
                        current = prev1 + prev2;
                        prev2 = prev1; prev1 = current;
                    }
                    factor = current;
                }
            }
            double rawUnits = Symbol.QuantityToVolumeInUnits(BaseLots * factor);
            return Symbol.NormalizeVolumeInUnits(rawUnits, RoundingMode.ToNearest);
        }

        private void CancelPendingOrders(TradeType tradeType)
        {
            var targets = PendingOrders.Where(o => o.Label == LabelTag && o.SymbolName == SymbolName && o.TradeType == tradeType).ToList();
            foreach (var order in targets) CancelPendingOrder(order);
        }

        private void CloseAllPositionsAndPending()
        {
            var pOrders = PendingOrders.Where(o => o.Label == LabelTag && o.SymbolName == SymbolName).ToList();
            foreach (var order in pOrders) CancelPendingOrder(order);

            var positions = Positions.FindAll(LabelTag, SymbolName);
            foreach (var pos in positions) ClosePosition(pos);
        }
    }
}