using System;
using System.Linq;
using cAlgo.API;
using cAlgo.API.Indicators;
using cAlgo.API.Internals;

namespace cAlgo.Robots
{
    [Robot(TimeZone = TimeZones.UTC, AccessRights = AccessRights.FullAccess)]
    public class SilverBurstProtectorV3Email : Robot
    {
        // --- 1. Email Settings ---
        [Parameter("Enable Email Alerts", DefaultValue = false, Group = "0. Notifications")]
        public bool UseEmail { get; set; }

        [Parameter("Alert Email Address", DefaultValue = "yourname@example.com", Group = "0. Notifications")]
        public string AlertEmail { get; set; }

        // --- 2. Session Management ---
        [Parameter("Start Hour (UTC)", DefaultValue = 7, Group = "1. Session")]
        public int StartHour { get; set; }

        [Parameter("End Hour (UTC)", DefaultValue = 20, Group = "1. Session")]
        public int EndHour { get; set; }

        // --- 3. Market Regime (Markov) ---
        [Parameter("Markov Lookback", DefaultValue = 30, MinValue = 10, Group = "2. Smart Engine")]
        public int MarkovLookback { get; set; }

        [Parameter("Persistence Threshold", DefaultValue = 0.55, Group = "2. Smart Engine")]
        public double PersistenceThreshold { get; set; }

        // --- 4. Volatility & Grid ---
        [Parameter("ATR Period", DefaultValue = 14, Group = "3. Grid")]
        public int AtrPeriod { get; set; }

        [Parameter("ATR Multiplier (Step)", DefaultValue = 1.5, Group = "3. Grid")]
        public double AtrMultiplier { get; set; }

        [Parameter("Max Orders per Side", DefaultValue = 10, Group = "3. Grid")]
        public int MaxOrders { get; set; }

        // --- 5. Risk & Monte Carlo ---
        [Parameter("MC Simulations", DefaultValue = 1000, Group = "4. Risk")]
        public int MonteCarloSims { get; set; }

        [Parameter("Max Ruin Probability (%)", DefaultValue = 5.0, Group = "4. Risk")]
        public double MaxRuinProb { get; set; }

        [Parameter("Max Vol Multiplier", DefaultValue = 3.0, MinValue = 1.0, Group = "4. Risk")]
        public double MaxVolMultiplier { get; set; }

        [Parameter("Profit Drop % (to Reset)", DefaultValue = 50, Group = "4. Risk")]
        public double DropPercentage { get; set; }

        private AverageTrueRange _atr;
        private RelativeStrengthIndex _rsi;
        private ExponentialMovingAverage _ema;
        
        private double _maxUnrealizedProfit = 0;
        private double _dynamicTrigger = 0;
        private double _dynamicVolumeScale = 1.0;
        private bool _isGridActive = false;
        private const string MyLabel = "XAG_Burst_V3_Email";

        private enum MarkovState { Trending, MeanReverting, Neutral }

        protected override void OnStart()
        {
            _atr = Indicators.AverageTrueRange(Bars, AtrPeriod, MovingAverageType.Exponential);
            _rsi = Indicators.RelativeStrengthIndex(Bars.ClosePrices, 14);
            _ema = Indicators.ExponentialMovingAverage(Bars.ClosePrices, 200);

            SendEmailAlert("Bot Initialized", "The Silver Burst Protector V3 has started and is monitoring market regimes.");
        }

        protected override void OnTick()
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
                    SendEmailAlert("Session End", "Trading window closed. All pending orders and positions cleared.");
                }
                return;
            }

            if (isInWindow && !_isGridActive)
            {
                RunMonteCarloAnalysis(); 
                ResetAndPlaceGrid();
            }

            MonitorProfitAndReset();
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
            _dynamicVolumeScale = (ruinProb < MaxRuinProb) 
                ? 1.0 + (MaxVolMultiplier - 1.0) * (1 - (ruinProb / MaxRuinProb)) 
                : 1.0;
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
            var mState = GetMarkovRegime();

            if (mState == MarkovState.MeanReverting)
            {
                _isGridActive = false;
                return; 
            }

            ClearGrid();
            _maxUnrealizedProfit = 0;
            _isGridActive = true;

            bool placeBuys = true, placeSells = true;

            if (mState == MarkovState.Trending)
            {
                placeBuys = Symbol.Bid > _ema.Result.LastValue;
               // placeSells = !placeBuys;
                placeSells = Symbol.Ask < _ema.Result.LastValue;
            }

            double baseVol = Symbol.NormalizeVolumeInUnits(Symbol.VolumeInUnitsMin * _dynamicVolumeScale);
            double step = _atr.Result.LastValue * AtrMultiplier;
            _dynamicTrigger = (baseVol * step) * 2;

            for (int i = 1; i <= MaxOrders; i++)
            {
                double offset = i * step;
                double scaledVol = Symbol.NormalizeVolumeInUnits(baseVol * i);
                if (placeBuys) PlaceStopOrder(TradeType.Buy, SymbolName, scaledVol, Symbol.Ask + offset, MyLabel);
                if (placeSells) PlaceStopOrder(TradeType.Sell, SymbolName, scaledVol, Symbol.Bid - offset, MyLabel);
            }

            string details = $"Regime: {mState}, Vol Scale: {Math.Round(_dynamicVolumeScale, 1)}x, ATR Step: {Math.Round(step / Symbol.PipSize, 1)} Pips";
            SendEmailAlert("Grid Activated", details);
        }

        private void MonitorProfitAndReset()
        {
            var myPositions = Positions.Where(p => p.Label == MyLabel).ToList();
            if (!myPositions.Any()) return;

            double currentProfit = myPositions.Sum(p => p.NetProfit);
            if (currentProfit >= _dynamicTrigger && currentProfit > _maxUnrealizedProfit)
                _maxUnrealizedProfit = currentProfit;

            if (_maxUnrealizedProfit > 0)
            {
                double dropThreshold = _maxUnrealizedProfit * (1 - (DropPercentage / 100.0));
                if (currentProfit <= dropThreshold)
                {
                    SendEmailAlert("Profit Reset", $"Grid reset at ${Math.Round(currentProfit, 2)} after dropping from high of ${Math.Round(_maxUnrealizedProfit, 2)}");
                    ResetAndPlaceGrid();
                }
            }
        }

        private void SendEmailAlert(string subject, string body)
        {
            if (!UseEmail || string.IsNullOrEmpty(AlertEmail)) return;
            
            string fullSubject = $"[cBot Alert] {SymbolName} - {subject}";
            Notifications.SendEmail(AlertEmail, AlertEmail, fullSubject, body);
        }

        private void ClearGrid()
        {
            foreach (var pos in Positions.Where(p => p.Label == MyLabel)) ClosePositionAsync(pos);
            foreach (var order in PendingOrders.Where(o => o.Label == MyLabel)) CancelPendingOrderAsync(order);
        }
    }
}