using System;
using System.Linq;
using cAlgo.API;
using cAlgo.API.Indicators;
using cAlgo.API.Internals;

namespace cAlgo.Robots
{
    [Robot(TimeZone = TimeZones.UTC, AccessRights = AccessRights.None)]
    public class SilverDynamicProtector : Robot
    {
        [Parameter("Step Distance (Pips)", DefaultValue = 250)] 
        public double StepPips { get; set; }

        [Parameter("Max Orders per Side", DefaultValue = 10)]
        public int MaxOrders { get; set; }

        [Parameter("Take Profit (Pips)", DefaultValue = 250)]
        public double TakeProfitPips { get; set; }

        [Parameter("Profit Drop % (to Reset)", DefaultValue = 50)]
        public double DropPercentage { get; set; }

        [Parameter("Markov Period", DefaultValue = 14)]
        public int MarkovPeriod { get; set; }

        [Parameter("Session Start Hour (UTC)", DefaultValue = 0, MinValue = 0, MaxValue = 23)]
        public int SessionStartHour { get; set; }

        [Parameter("Session Start Minute", DefaultValue = 0, MinValue = 0, MaxValue = 59)]
        public int SessionStartMinute { get; set; }

        [Parameter("Session End Hour (UTC)", DefaultValue = 23, MinValue = 0, MaxValue = 23)]
        public int SessionEndHour { get; set; }

        [Parameter("Session End Minute", DefaultValue = 59, MinValue = 0, MaxValue = 59)]
        public int SessionEndMinute { get; set; }

        private const string MyLabel = "XAG_Dynamic_Grid";

        private int _currentRegime = 0; // 0 = Mean Reversion, 1 = Trending
        private AverageTrueRange _atr;
        private double _maxUnrealizedProfit = 0;
        private int _previousManagedPositionCount = 0;
        private DateTime _lastSessionCloseDate = DateTime.MinValue;
        private DateTime _lastSessionResetDate = DateTime.MinValue;

        protected override void OnStart()
        {
            _atr = Indicators.AverageTrueRange(MarkovPeriod, MovingAverageType.Exponential);

            if (IsInSession(Server.Time))
            {
                ResetAndPlaceGrid();
                _lastSessionResetDate = Server.Time.Date;
            }
            else
            {
                Print("Outside session window. Waiting for session open to deploy grid.");
            }
        }

        private void CloseAllManagedExposure()
        {
            var positionsToClose = Positions.FindAll(MyLabel);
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
                double buyTakeProfitPrice = buyLimitPrice + (TakeProfitPips * Symbol.PipSize);
                double sellTakeProfitPrice = sellLimitPrice - (TakeProfitPips * Symbol.PipSize);

                PlaceLimitOrder(TradeType.Buy, SymbolName, scaledVolume, buyLimitPrice, MyLabel, null, buyTakeProfitPrice, ProtectionType.Absolute);
                PlaceLimitOrder(TradeType.Sell, SymbolName, scaledVolume, sellLimitPrice, MyLabel, null, sellTakeProfitPrice, ProtectionType.Absolute);
            }
        }

        private void ResetAndPlaceGrid(bool closeExistingExposure = true)
        {
            if (closeExistingExposure)
                CloseAllManagedExposure();

            _maxUnrealizedProfit = 0;
            _previousManagedPositionCount = 0;

            PlaceMeanReversionLadder();
        }

        private void UpdateMarkovRegime()
        {
            if (Bars.Count < MarkovPeriod + 2) return;
            
            double currentAtr = _atr.Result.LastValue;
            double previousAtr = _atr.Result.Last(1);

            if (previousAtr == 0) return;

            double atrChange = (currentAtr - previousAtr) / previousAtr;

            // Trend Regime Detected (State 1)
            if (atrChange > 0.05)
            {
                if (_currentRegime != 1)
                {
                    _currentRegime = 1;
                    Print("Markov Chain: Trend Regime (State 1) detected. Cancelling pending grid orders.");
                    
                    var ordersToCancel = PendingOrders.Where(o => o.Label == MyLabel).ToList();
                    foreach (var order in ordersToCancel)
                        CancelPendingOrder(order);
                }
            }
            // Mean Reversion Regime Detected (State 0)
            else if (atrChange < -0.05)
            {
                if (_currentRegime != 0)
                {
                    _currentRegime = 0;
                    Print("Markov Chain: Mean Reversion (State 0) - Re-deploying grid.");
                    ResetAndPlaceGrid(false); 
                }
            }
        }

        private bool IsInSession(DateTime now)
        {
            var start = new TimeSpan(SessionStartHour, SessionStartMinute, 0);
            var end = new TimeSpan(SessionEndHour, SessionEndMinute, 0);
            var current = now.TimeOfDay;

            if (start == end)
                return true;

            if (start < end)
                return current >= start && current <= end;

            // Overnight session support (e.g. 22:00 to 06:00)
            return current >= start || current <= end;
        }

        private bool ApplySessionFilter()
        {
            var now = Server.Time;
            bool inSession = IsInSession(now);

            if (!inSession)
            {
                if (_lastSessionCloseDate != now.Date)
                {
                    Print("Session closed. Closing managed exposure and pausing until next session.");
                    CloseAllManagedExposure();
                    _lastSessionCloseDate = now.Date;
                }

                return true;
            }

            if (_lastSessionResetDate != now.Date)
            {
                Print("Session opened. Re-deploying grid.");
                ResetAndPlaceGrid(false);
                _lastSessionResetDate = now.Date;
            }

            return false;
        }

        protected override void OnBar()
        {
            UpdateMarkovRegime();
        }

        protected override void OnTick()
        {
            if (ApplySessionFilter())
                return;

            var managedPositions = Positions.FindAll(MyLabel);
            int currentManagedPositionCount = managedPositions.Length;

            if (_previousManagedPositionCount > 0 && currentManagedPositionCount == 0)
            {
                if (_currentRegime == 0)
                {
                    Print("All managed positions are closed. Re-seeding grid.");
                    ResetAndPlaceGrid(false);
                    return;
                }

                _previousManagedPositionCount = 0;
                _maxUnrealizedProfit = 0;
                return;
            }

            if (currentManagedPositionCount == 0)
            {
                _previousManagedPositionCount = 0;
                _maxUnrealizedProfit = 0;
                return;
            }

            _previousManagedPositionCount = currentManagedPositionCount;

            if (_currentRegime == 1)
                return;

            double currentProfit = managedPositions.Sum(p => p.NetProfit);

            if (currentProfit > _maxUnrealizedProfit)
                _maxUnrealizedProfit = currentProfit;

            if (_maxUnrealizedProfit > 0)
            {
                double dropThreshold = _maxUnrealizedProfit * (1 - (DropPercentage / 100.0));
                if (currentProfit <= dropThreshold)
                {
                    Print("Profit retraced by {0}% or more. Closing positions and resetting grid. Peak: {1}, Current: {2}", DropPercentage, _maxUnrealizedProfit, currentProfit);
                    CloseAllManagedExposure();
                    ResetAndPlaceGrid(false);
                    return;
                }
            }

            // Markov regime handling is performed on bar close in UpdateMarkovRegime.
        }
    }
}