using System;
using System.Linq;
using cAlgo.API;
using cAlgo.API.Indicators;
using cAlgo.API.Internals;
using cAlgo.Indicators;

namespace cAlgo.Robots
{
    [Robot(TimeZone = TimeZones.UTC, AccessRights = AccessRights.None)]
    public class XAG_Pro_Basket_Sniper : Robot
    {
        [Parameter("Start Hour", DefaultValue = 8, MinValue = 0, MaxValue = 23)]
        public int StartHour { get; set; }

        [Parameter("End Hour", DefaultValue = 17, MinValue = 0, MaxValue = 23)]
        public int EndHour { get; set; }

        [Parameter("Initial Lot Size", DefaultValue = 0.01)]
        public double InitialLotSize { get; set; }

        [Parameter("ATR Spacing Multiplier", DefaultValue = 3.0)]
        public double AtrMultiplier { get; set; }

        [Parameter("Basket Profit Target ($)", DefaultValue = 0.25)]
        public double MinBasketProfit { get; set; }

        [Parameter("Max Spread (Pips)", DefaultValue = 3.5)]
        public double MaxSpread { get; set; }

        [Parameter("Daily Loss Limit (%)", DefaultValue = 5.0)]
        public double MaxDailyLossPercent { get; set; }

        private AverageTrueRange _atr;
        private double _initialBalance;
        private double _currentMultiplier = 1;
        private string _botLabel = "XAG_Sniper_Final";
        private DateTime _lastResetDate;
        private bool _dailyLossTriggered = false;

        protected override void OnStart()
        {
            _initialBalance = Account.Balance;
            _lastResetDate = Server.Time.Date;
            _dailyLossTriggered = false;
            _atr = Indicators.AverageTrueRange(MarketData.GetBars(TimeFrame.Minute), 14, MovingAverageType.Exponential);
            
            if (IsWithinTimeWindow()) TryPlaceInitialOrders();
            
            Positions.Opened += OnPositionOpened;
        }

        protected override void OnTick()
        {
            // Check if date has changed and reset daily loss tracking
            if (Server.Time.Date > _lastResetDate)
            {
                _lastResetDate = Server.Time.Date;
                _initialBalance = Account.Equity;
                _dailyLossTriggered = false;
                Print("New day detected. Daily loss limit reset. Starting fresh.");
            }

            CheckGlobalRisk();
            ManageBasketExit();

            // Auto-start if we enter the time window and have no active trades/orders
            if (IsWithinTimeWindow() && !Positions.Any(p => p.Label == _botLabel) && !PendingOrders.Any(o => o.Label == _botLabel))
            {
                TryPlaceInitialOrders();
            }
        }

        private bool IsWithinTimeWindow()
        {
            var currentHour = Server.Time.Hour;
            // Standard window check
            if (StartHour < EndHour)
                return currentHour >= StartHour && currentHour < EndHour;
            // Overnight window check (if applicable)
            return currentHour >= StartHour || currentHour < EndHour;
        }

        private void ManageBasketExit()
        {
            var botPositions = Positions.Where(p => p.Label == _botLabel).ToList();
            if (!botPositions.Any()) return;

            double totalNetProfit = botPositions.Sum(p => p.NetProfit);

            if (totalNetProfit >= MinBasketProfit)
            {
                Print("Basket Profit Target Reached: {0}. Closing sequence.", totalNetProfit);
                foreach (var pos in botPositions) ClosePosition(pos);
                ResetSequence();
            }
        }

        private void OnPositionOpened(PositionOpenedEventArgs args)
        {
            if (args.Position.Label != _botLabel) return;
            CancelAllPending();

            // Prepare the next reversal in the chain
            _currentMultiplier *= 2; 
            double nextVolume = Symbol.QuantityToVolumeInUnits(InitialLotSize * _currentMultiplier);
            double dist = MaxSpread * AtrMultiplier * Symbol.PipSize;

            if (args.Position.TradeType == TradeType.Buy)
                PlaceStopOrder(TradeType.Sell, SymbolName, nextVolume, Symbol.Bid - dist, _botLabel);
            else
                PlaceStopOrder(TradeType.Buy, SymbolName, nextVolume, Symbol.Ask + dist, _botLabel);
        }

        private void TryPlaceInitialOrders()
        {
            // Don't place orders if daily loss limit has been triggered
            if (_dailyLossTriggered) return;
            
            // Spread Filter: Don't start a sequence if the cost of entry is too high
            if (Symbol.Spread / Symbol.PipSize > MaxSpread) return;

            double dist = MaxSpread * AtrMultiplier * Symbol.PipSize;
            double volume = Symbol.QuantityToVolumeInUnits(InitialLotSize);

            PlaceStopOrder(TradeType.Buy, SymbolName, volume, Symbol.Ask + dist, _botLabel);
            PlaceStopOrder(TradeType.Sell, SymbolName, volume, Symbol.Bid - dist, _botLabel);
        }

        private void CheckGlobalRisk()
        {
            if (_dailyLossTriggered) return; // Already triggered, wait for next day reset

            double lossPercent = ((_initialBalance - Account.Equity) / _initialBalance) * 100;
            if (lossPercent >= MaxDailyLossPercent)
            {
                Print("Daily Loss Limit Hit ({0}%). Stopping trades for today.", lossPercent.ToString("F2"));
                _dailyLossTriggered = true;
                foreach (var pos in Positions.Where(p => p.Label == _botLabel)) ClosePosition(pos);
                CancelAllPending();
                // Don't call Stop() - let the bot continue running so it can restart tomorrow
            }
        }

        private void ResetSequence()
        {
            _currentMultiplier = 1;
            CancelAllPending();
            if (IsWithinTimeWindow()) TryPlaceInitialOrders();
        }

        private void CancelAllPending() 
        { 
            foreach (var o in PendingOrders.Where(x => x.Label == _botLabel)) CancelPendingOrder(o); 
        }
    }
}