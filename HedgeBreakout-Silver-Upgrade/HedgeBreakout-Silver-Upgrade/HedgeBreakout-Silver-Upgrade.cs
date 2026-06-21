using System;
using System.Linq;
using cAlgo.API;
using cAlgo.API.Indicators;
using cAlgo.API.Internals;

namespace cAlgo.Robots
{
    // ================= RISK ENGINE =================
    public class RiskEngine
    {
        private Robot _bot;
        private string _label;

        private double _maxSpread;
        private double _maxDrawdown;
        private double _maxAtr;
        private double _maxExposure;

        private double _peakEquity;
        private bool _spreadSpikeRecovery = false;
        private int _recoveryCounter = 0;
        private int _spreadNormalCounter = 0;
        private int _startHour = 8;
        private int _endHour = 17;
        private const int RecoveryTicks = 10;
        private const int RequiredNormalTicks = 5;  // 5 minutes at m1 timeframe

        public RiskEngine(Robot bot, string label,
            double maxSpread, double maxDrawdown,
            double maxAtr, double maxExposure, int startHour = 8, int endHour = 17)
        {
            _bot = bot;
            _label = label;

            _maxSpread = maxSpread;
            _maxDrawdown = maxDrawdown;
            _maxAtr = maxAtr;
            _maxExposure = maxExposure;

            _startHour = startHour;
            _endHour = endHour;

            _peakEquity = bot.Account.Equity;
        }

        private bool IsWithinTradingHours()
        {
            var h = _bot.Server.Time.Hour;
            return _startHour < _endHour
                ? (h >= _startHour && h < _endHour)
                : (h >= _startHour || h < _endHour);
        }

        public bool CanTrade(AverageTrueRange atr)
        {
            // Don't trade during spread spike recovery
            if (_spreadSpikeRecovery)
                return false;
            
            if (_bot.Symbol.Spread / _bot.Symbol.PipSize > _maxSpread)
                return false;

            if (atr.Result.LastValue > _maxAtr)
                return false;

            double totalVolume = _bot.Positions
                .Where(p => p.Label == _label)
                .Sum(p => p.VolumeInUnits);

            if (totalVolume >= _bot.Symbol.QuantityToVolumeInUnits(_maxExposure))
                return false;

            return true;
        }

        public void Update()
        {
            UpdateDrawdown();
            CheckSpreadSpike();
        }

        private void UpdateDrawdown()
        {
            _peakEquity = Math.Max(_peakEquity, _bot.Account.Equity);

            double dd = (_peakEquity - _bot.Account.Equity) / _peakEquity * 100;

            if (dd >= _maxDrawdown)
            {
                _bot.Print("RISK: Max drawdown hit.");
                EmergencyStop();
            }
        }

        private void CheckSpreadSpike()
        {
            // First filter: don't check spread outside trading hours
            if (!IsWithinTradingHours())
                return;
            
            double currentSpread = _bot.Symbol.Spread / _bot.Symbol.PipSize;
            double spikeThreshold = _maxSpread * 1.5;
            
            // Check if in recovery mode
            if (_spreadSpikeRecovery)
            {
                _recoveryCounter++;
                
                // If spread dropped back below spike threshold, start the wait timer
                if (currentSpread <= spikeThreshold)
                {
                    _spreadNormalCounter++;
                    
                    if (_spreadNormalCounter == 1)
                        _bot.Print($"RISK: Spread improved ({currentSpread:F1} pips). Waiting 5 min before resuming trades...");
                    
                    // Exit recovery mode after 5 minutes of acceptable spread
                    if (_spreadNormalCounter >= RequiredNormalTicks)
                    {
                        _bot.Print("RISK: 5 min elapsed. Resuming trading.");
                        _spreadSpikeRecovery = false;
                        _recoveryCounter = 0;
                        _spreadNormalCounter = 0;
                    }
                }
                // If spread spikes higher during wait, reset counter
                else
                {
                    _bot.Print($"RISK: Spread spiked higher ({currentSpread:F1}). Resetting wait timer.");
                    _spreadNormalCounter = 0;
                }
                
                // If recovery timeout exceeded, reset and try again (never stop during trading hours)
                if (_recoveryCounter > RecoveryTicks * 20)  // Increased from 10 to 20 (200 ticks)
                {
                    _bot.Print("RISK: Spread spike recovery timeout. Resetting to try again.");
                    ResetRecovery();
                }
                
                return;
            }
            
            // 🔥 UPDATED: 1.5x instead of 2x
            if (currentSpread > _maxSpread * 1.5)
            {
                _bot.Print($"RISK: Spread spike ({currentSpread:F1} > {_maxSpread * 1.5:F1}). Entering recovery mode.");
                
                // Close positions and pending orders but don't stop bot
                foreach (var pos in _bot.Positions.Where(p => p.Label == _label))
                    _bot.ClosePosition(pos);
                
                foreach (var order in _bot.PendingOrders.Where(o => o.Label == _label))
                    _bot.CancelPendingOrder(order);
                
                _spreadSpikeRecovery = true;
                _recoveryCounter = 0;
                _spreadNormalCounter = 0;
            }
        }

        public void ResetRecovery()
        {
            _spreadSpikeRecovery = false;
            _recoveryCounter = 0;
            _spreadNormalCounter = 0;
            _bot.Print("RISK: Recovery state reset.");
        }

        public void EmergencyStop()
        {
            foreach (var pos in _bot.Positions.Where(p => p.Label == _label))
                _bot.ClosePosition(pos);

            foreach (var order in _bot.PendingOrders.Where(o => o.Label == _label))
                _bot.CancelPendingOrder(order);

            _bot.Stop();
        }
    }

    // ================= MAIN BOT =================
    [Robot(TimeZone = TimeZones.UTC, AccessRights = AccessRights.None)]
    public class XAG_Pro_Basket_Sniper : Robot
    {
        [Parameter("Start Hour", DefaultValue = 8)]
        public int StartHour { get; set; }

        [Parameter("End Hour", DefaultValue = 17)]
        public int EndHour { get; set; }

        [Parameter("Initial Lot Size", DefaultValue = 0.01)]
        public double InitialLotSize { get; set; }

        [Parameter("ATR Multiplier", DefaultValue = 3.0)]
        public double AtrMultiplier { get; set; }

        [Parameter("Basket Profit ($)", DefaultValue = 0.25)]
        public double MinBasketProfit { get; set; }

        [Parameter("Enable Basket Loss", DefaultValue = false)]
        public bool EnableBasketLoss { get; set; }

        [Parameter("Basket Loss ($)", DefaultValue = 1.0)]
        public double MaxBasketLoss { get; set; }

        [Parameter("Max Spread (Pips)", DefaultValue = 3.5)]
        public double MaxSpread { get; set; }

        [Parameter("Max DD (%)", DefaultValue = 5.0)]
        public double MaxDailyLossPercent { get; set; }

        [Parameter("Max Levels", DefaultValue = 5)]
        public int MaxLevels { get; set; }

        private AverageTrueRange _atr;
        private RiskEngine _risk;

        private double _currentMultiplier = 1;
        private int _currentLevel = 1;

        private string _botLabel = "XAG_Sniper_Final";

        protected override void OnStart()
        {
            _atr = Indicators.AverageTrueRange(
                MarketData.GetBars(TimeFrame.Minute),
                14,
                MovingAverageType.Exponential);

            _risk = new RiskEngine(
                this,
                _botLabel,
                MaxSpread,
                MaxDailyLossPercent,
                0.5,   // ATR cap
                0.1,   // max exposure (lots)
                StartHour,
                EndHour
            );

            if (IsWithinTimeWindow())
                TryPlaceInitialOrders();

            Positions.Opened += OnPositionOpened;
        }

        protected override void OnTick()
        {
            _risk.Update();

            ManageBasketExit();

            if (IsWithinTimeWindow() &&
                !Positions.Any(p => p.Label == _botLabel) &&
                !PendingOrders.Any(o => o.Label == _botLabel))
            {
                TryPlaceInitialOrders();
            }
        }

        private bool IsWithinTimeWindow()
        {
            var h = Server.Time.Hour;
            return StartHour < EndHour
                ? (h >= StartHour && h < EndHour)
                : (h >= StartHour || h < EndHour);
        }

        private void TryPlaceInitialOrders()
        {
            if (!_risk.CanTrade(_atr))
            {
                Print("Blocked by risk engine.");
                return;
            }

            double dist = _atr.Result.LastValue * AtrMultiplier;
            double vol = Symbol.QuantityToVolumeInUnits(InitialLotSize);

            PlaceStopOrder(TradeType.Buy, SymbolName, vol, Symbol.Ask + dist, _botLabel);
            PlaceStopOrder(TradeType.Sell, SymbolName, vol, Symbol.Bid - dist, _botLabel);
        }

        private void OnPositionOpened(PositionOpenedEventArgs args)
        {
            if (args.Position.Label != _botLabel) return;

            CancelAllPending();

            _currentLevel++;

            if (_currentLevel > MaxLevels)
            {
                Print("Max levels reached.");
                return;
            }

            if (!_risk.CanTrade(_atr))
            {
                Print("Risk blocked scaling.");
                return;
            }

            _currentMultiplier *= 2;

            double vol = Symbol.QuantityToVolumeInUnits(
                InitialLotSize * _currentMultiplier);

            double dist = _atr.Result.LastValue * AtrMultiplier;

            if (args.Position.TradeType == TradeType.Buy)
                PlaceStopOrder(TradeType.Sell, SymbolName, vol, Symbol.Bid - dist, _botLabel);
            else
                PlaceStopOrder(TradeType.Buy, SymbolName, vol, Symbol.Ask + dist, _botLabel);
        }

        private void ManageBasketExit()
        {
            var positions = Positions.Where(p => p.Label == _botLabel).ToList();
            if (!positions.Any()) return;

            double profit = positions.Sum(p => p.NetProfit);

            if (profit >= MinBasketProfit)
            {
                foreach (var p in positions)
                    ClosePosition(p);

                ResetSequence();
                return;
            }

            if (EnableBasketLoss && profit <= -MaxBasketLoss)
            {
                Print($"Basket loss limit hit ({profit:F2}). Closing all positions.");
                foreach (var p in positions)
                    ClosePosition(p);

                ResetSequence();
            }
        }

        private void ResetSequence()
        {
            _currentMultiplier = 1;
            _currentLevel = 1;

            CancelAllPending();

            if (IsWithinTimeWindow())
                TryPlaceInitialOrders();
        }

        private void CancelAllPending()
        {
            foreach (var o in PendingOrders.Where(o => o.Label == _botLabel))
                CancelPendingOrder(o);
        }
    }
}