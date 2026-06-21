using System;
using System.Linq;
using System.Globalization;
using cAlgo.API;
using cAlgo.API.Indicators;
using cAlgo.API.Internals;

namespace cAlgo.Robots
{
    public enum MarkovState { Trending, MeanReverting, Neutral }
    public enum RobotDirection { Both, BuyOnly, SellOnly }

    [Robot(TimeZone = TimeZones.UTC, AccessRights = AccessRights.FullAccess)]
    public class SilverBurstProtectorV3_Master : Robot
    {
        #region Parameters

        [Parameter("Enable Email Alerts", DefaultValue = false, Group = "0. Notifications")]
        public bool UseEmail { get; set; }

        [Parameter("Alert Email Address", DefaultValue = "yourname@example.com", Group = "0. Notifications")]
        public string AlertEmail { get; set; }

        [Parameter("Enable Session Filter", DefaultValue = true, Group = "1. Session")]
        public bool EnableSessionFilter { get; set; }

        [Parameter("Start Hour (UTC)", DefaultValue = 7, Group = "1. Session")]
        public int StartHour { get; set; }

        [Parameter("End Hour (UTC)", DefaultValue = 20, Group = "1. Session")]
        public int EndHour { get; set; }

        [Parameter("Markov Lookback", DefaultValue = 30, Group = "2. Smart Engine")]
        public int MarkovLookback { get; set; }

        [Parameter("Persistence Threshold", DefaultValue = 0.55, Group = "2. Smart Engine")]
        public double PersistenceThreshold { get; set; }

        [Parameter("Trade Direction", DefaultValue = RobotDirection.Both, Group = "3. Grid")]
        public RobotDirection Direction { get; set; }

        [Parameter("ATR Period", DefaultValue = 14, Group = "3. Grid")]
        public int AtrPeriod { get; set; }

        [Parameter("ATR Multiplier (Step)", DefaultValue = 1.5, Group = "3. Grid")]
        public double AtrMultiplier { get; set; }

        [Parameter("Max Orders per Side", DefaultValue = 10, Group = "3. Grid")]
        public int MaxOrders { get; set; }

        [Parameter("Max Spread (Pips)", DefaultValue = 5.0, Group = "3. Grid")]
        public double MaxAllowedSpread { get; set; }

        [Parameter("MC Simulations", DefaultValue = 1000, Group = "4. Risk")]
        public int MonteCarloSims { get; set; }

        [Parameter("Max Ruin Prob (%)", DefaultValue = 5.0, Group = "4. Risk")]
        public double MaxRuinProb { get; set; }

        [Parameter("Max Account Drawdown %", DefaultValue = 10.0, Group = "4. Risk")]
        public double MaxAccountDrawdown { get; set; }

        [Parameter("Trailing Start ($)", DefaultValue = 50.0, Group = "5. Trailing")]
        public double TrailingStart { get; set; }

        [Parameter("Trailing Distance ($)", DefaultValue = 20.0, Group = "5. Trailing")]
        public double TrailingDistance { get; set; }

        [Parameter("News Event (UTC HH:mm)", DefaultValue = "00:00", Group = "6. News Filter")]
        public string NewsTime { get; set; }

        [Parameter("News Buffer (Mins)", DefaultValue = 30, Group = "6. News Filter")]
        public int NewsBuffer { get; set; }

        [Parameter("Close Grid on News?", DefaultValue = false, Group = "6. News Filter")]
        public bool CloseOnNews { get; set; }

        #endregion

        #region Fields

        private AverageTrueRange _atr;
        private ExponentialMovingAverage _ema;
        private DateTime _lastEmailTime = DateTime.MinValue;
        private double _maxUnrealizedProfit = 0;
        private double _highestSeenProfit = 0;
        private double _dynamicTrigger = 0;
        private double _dynamicVolumeScale = 1.0;
        private double _initialEquity;
        private bool _isGridActive = false;
        private bool _sessionInitialized = false;
        private const string MyLabel = "XAG_Burst_Master_V3";

        #endregion

        protected override void OnStart()
        {
            _initialEquity = Account.Equity;
            _atr = Indicators.AverageTrueRange(Bars, AtrPeriod, MovingAverageType.Exponential);
            _ema = Indicators.ExponentialMovingAverage(Bars.ClosePrices, 200);

            Print("Silver Burst Protector V3 Initialized. System Ready.");
            SendEmailAlert("Bot Initialized", "System is monitoring XAG/USD market regimes.");
        }

        protected override void OnTick()
        {
            CheckGlobalRisk();

            if (_isGridActive)
            {
                MonitorProfitAndTrailing();
            }
        }

        protected override void OnBar()
        {
            ManageSessionLogic();
        }

        #region Logic Core

        private void ManageSessionLogic()
        {
            // 1. News Blackout Check (Always Active)
            if (IsNewsHaltActive())
            {
                if (CloseOnNews && _isGridActive)
                {
                    Print("News Event Detected: Emergency Flattening.");
                    ClearGrid();
                    _isGridActive = false;
                }
                _sessionInitialized = false; // Prevent re-initialization during news
                return;
            }

            // 2. Session Window Check (Conditionally Active)
            if (EnableSessionFilter)
            {
                var currentHour = Server.Time.Hour;
                bool isInWindow = (StartHour <= EndHour)
                    ? (currentHour >= StartHour && currentHour < EndHour)
                    : (currentHour >= StartHour || currentHour < EndHour);

                if (!isInWindow)
                {
                    if (_isGridActive)
                    {
                        ClearGrid();
                        _isGridActive = false;
                        SendEmailAlert("Session Closed", "End of trading window reached. Positions cleared.");
                    }
                    _sessionInitialized = false; // Reset for next session
                    return;
                }
            }

            // 3. New Session/Trade Initialization
            // This runs if we are in the session window OR if the session filter is disabled.
            if (!_sessionInitialized)
            {
                RunMonteCarloAnalysis();
                ResetAndPlaceGrid();
                _sessionInitialized = true;
            }
        }

        private void RunMonteCarloAnalysis()
        {
            int ruinCount = 0;
            double currentAtr = _atr.Result.LastValue;
            if (double.IsNaN(currentAtr) || currentAtr <= 0) return;

            double startingPrice = (Symbol.Ask + Symbol.Bid) / 2.0;
            Random rnd = new Random();

            for (int i = 0; i < MonteCarloSims; i++)
            {
                double simulatedPrice = startingPrice;
                double maxDrawdown = 0;

                for (int step = 0; step < 100; step++)
                {
                    double u1 = 1.0 - rnd.NextDouble();
                    double u2 = 1.0 - rnd.NextDouble();
                    double randStdNormal = Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Sin(2.0 * Math.PI * u2);
                    
                    simulatedPrice += currentAtr * randStdNormal;
                    double distance = Math.Abs(simulatedPrice - startingPrice);
                    if (distance > maxDrawdown) maxDrawdown = distance;
                }
                if (maxDrawdown >= (AtrMultiplier * currentAtr * MaxOrders)) ruinCount++;
            }

            double ruinProb = (double)ruinCount / MonteCarloSims * 100.0;
            _dynamicVolumeScale = (ruinProb < MaxRuinProb) ? 1.5 : 1.0;
            
            Print("MC Analysis: Ruin Prob {0}%. Volume Scale: {1}x", Math.Round(ruinProb, 2), _dynamicVolumeScale);
        }

        private MarkovState GetMarkovRegime()
        {
            if (Bars.Count < MarkovLookback + 2) return MarkovState.Neutral;
            int uu = 0, ud = 0, du = 0, dd = 0;

            for (int i = 0; i < MarkovLookback; i++)
            {
                int idx = Bars.Count - 1 - i;
                bool prevUp = Bars.ClosePrices[idx - 1] > Bars.ClosePrices[idx - 2];
                bool currUp = Bars.ClosePrices[idx] > Bars.ClosePrices[idx - 1];

                if (prevUp && currUp) uu++;
                else if (prevUp && !currUp) ud++;
                else if (!prevUp && currUp) du++;
                else dd++;
            }

            double total = uu + ud + du + dd;
            double persistence = (uu + dd) / total;
            double antiPersistence = (ud + du) / total;

            if (persistence > PersistenceThreshold) return MarkovState.Trending;
            if (antiPersistence > PersistenceThreshold) return MarkovState.MeanReverting;
            return MarkovState.Neutral;
        }

        private void ResetAndPlaceGrid()
        {
            double currentSpread = (Symbol.Ask - Symbol.Bid) / Symbol.PipSize;
            if (currentSpread > MaxAllowedSpread)
            {
                Print("Spread too high ({0}). Waiting for liquidity...", currentSpread);
                return;
            }

            var mState = GetMarkovRegime();
            if (mState == MarkovState.MeanReverting)
            {
                Print("Market is Mean Reverting. Grid activation paused.");
                return;
            }

            ClearGrid();
            _maxUnrealizedProfit = 0;
            _highestSeenProfit = 0;
            _isGridActive = true;

            double baseVol = Symbol.NormalizeVolumeInUnits(Symbol.VolumeInUnitsMin * _dynamicVolumeScale);
            double step = _atr.Result.LastValue * AtrMultiplier;
            _dynamicTrigger = (baseVol * step) * 2;

            for (int i = 1; i <= MaxOrders; i++)
            {
                double offset = i * step;
                double scaledVol = Symbol.NormalizeVolumeInUnits(baseVol * i);

                if (Direction == RobotDirection.Both || Direction == RobotDirection.BuyOnly)
                    PlaceStopOrder(TradeType.Buy, SymbolName, scaledVol, Symbol.Ask + offset, MyLabel);

                if (Direction == RobotDirection.Both || Direction == RobotDirection.SellOnly)
                    PlaceStopOrder(TradeType.Sell, SymbolName, scaledVol, Symbol.Bid - offset, MyLabel);
            }

            SendEmailAlert("Grid Active", $"Regime: {mState} | Vol: {baseVol} | Step: {Math.Round(step / Symbol.PipSize, 1)} Pips");
        }

        private void MonitorProfitAndTrailing()
        {
            var myPositions = Positions.Where(p => p.Label == MyLabel).ToList();
            if (!myPositions.Any()) return;

            double currentProfit = myPositions.Sum(p => p.NetProfit);

            // 1. Trailing Profit Logic
            if (currentProfit > TrailingStart)
            {
                if (currentProfit > _highestSeenProfit) _highestSeenProfit = currentProfit;
                
                if (currentProfit <= (_highestSeenProfit - TrailingDistance))
                {
                    Print("Trailing Stop Triggered. Closing Grid.");
                    ClearGrid();
                    _isGridActive = false;
                    SendEmailAlert("Profit Locked", $"Trailing stop hit at ${Math.Round(currentProfit, 2)}");
                    return;
                }
            }

            // 2. Volatility Reset Logic
            if (currentProfit >= _dynamicTrigger && currentProfit > _maxUnrealizedProfit)
                _maxUnrealizedProfit = currentProfit;

            if (_maxUnrealizedProfit > 0)
            {
                double dropThreshold = _maxUnrealizedProfit * 0.5; // Fixed 50% drop from peak
                if (currentProfit <= dropThreshold)
                {
                    ResetAndPlaceGrid();
                }
            }
        }

        private void CheckGlobalRisk()
        {
            double drawdown = (_initialEquity - Account.Equity) / _initialEquity * 100.0;
            if (drawdown >= MaxAccountDrawdown)
            {
                ClearGrid();
                SendEmailAlert("CRITICAL HALT", $"Equity Guard triggered at {Math.Round(drawdown, 2)}% drawdown.");
                Stop();
            }
        }

        #endregion

        #region Helpers

        private bool IsNewsHaltActive()
        {
            if (string.IsNullOrEmpty(NewsTime) || NewsTime == "00:00") return false;
            if (DateTime.TryParseExact(NewsTime, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime eventTime))
            {
                DateTime todayEvent = Server.Time.Date.Add(eventTime.TimeOfDay);
                return Math.Abs((todayEvent - Server.Time).TotalMinutes) <= NewsBuffer;
            }
            return false;
        }

        private void ClearGrid()
        {
            foreach (var pos in Positions.Where(p => p.Label == MyLabel)) ClosePosition(pos);
            foreach (var order in PendingOrders.Where(o => o.Label == MyLabel)) CancelPendingOrder(order);
        }

        private void SendEmailAlert(string subject, string body)
        {
            if (!UseEmail || string.IsNullOrEmpty(AlertEmail)) return;
            if ((Server.Time - _lastEmailTime).TotalMinutes < 5) return;

            Notifications.SendEmail(AlertEmail, AlertEmail, $"[cBot] {SymbolName} - {subject}", body);
            _lastEmailTime = Server.Time;
        }

        #endregion
    }
}