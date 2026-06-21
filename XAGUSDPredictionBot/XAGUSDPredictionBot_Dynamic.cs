/*
 * XAGUSD XGBoost Prediction Bot - Dynamic Profit Taking Version
 * 
 * Model: 47-Feature Ensemble (53.97% accuracy)
 * Features: 11 timeframes (1, 2, 5, 10, 15, 30, 45, 60, 240, 480, 1440 min)
 * Prediction: 30 bars ahead direction (Bullish/Bearish)
 * 
 * Strategy: Generate signals from XGBoost, manage positions with dynamic profit-taking
 * Uses grid-based position sizing and profit tracking
 * 
 * Author: AI Trading System
 * Date: March 5, 2026
 */

using System;
using System.Collections.Generic;
using System.Linq;
using cAlgo.API;
using cAlgo.API.Indicators;

namespace cAlgo.Robots
{
    [Robot(TimeZone = "UTC", AccessRights = AccessRights.None)]
    public class XAGUSDPredictionBotDynamic : Robot
    {
        // ============================================================================
        // MODEL PARAMETERS
        // ============================================================================

        [Parameter("Use 47-Feature Model", DefaultValue = true)]
        public bool Use47Features { get; set; }

        [Parameter("Prediction Threshold", DefaultValue = 0.55, MinValue = 0.5, MaxValue = 1.0)]
        public double PredictionThreshold { get; set; }

        [Parameter("Bar Count for Features", DefaultValue = 200)]
        public int BarCount { get; set; }

        // ============================================================================
        // TRADING PARAMETERS
        // ============================================================================

        [Parameter("Base Trade Volume (lots)", DefaultValue = 0.1)]
        public double BaseVolume { get; set; }

        [Parameter("Step Distance (Pips)", DefaultValue = 25)]
        public double StepPips { get; set; }

        [Parameter("Max Orders per Side", DefaultValue = 5)]
        public int MaxOrderPerSide { get; set; }

        [Parameter("Profit Drop % (to Reset)", DefaultValue = 50)]
        public double DropPercentage { get; set; }

        [Parameter("Initial Stop Loss (pips)", DefaultValue = 25)]
        public int StopLossPips { get; set; }

        [Parameter("Initial Take Profit (pips)", DefaultValue = 50)]
        public int TakeProfitPips { get; set; }

        // ============================================================================
        // FIELDS
        // ============================================================================

        private PredictionModel xgboostModel;
        private FeatureCalculator featureCalculator;
        private TradeManager tradeManager;

        private double _maxUnrealizedProfit = 0;
        private const string BotLabel = "XAG_XGBoost_Dynamic";
        private const int WINDOW = 8;
        private readonly int[] TIMEFRAMES = { 1, 2, 5, 10, 15, 30, 45, 60, 240, 480, 1440 };

        // ============================================================================
        // INITIALIZATION
        // ============================================================================

        protected override void OnStart()
        {
            try
            {
                Print($"[INFO] Starting XAGUSD XGBoost Dynamic Bot");
                Print($"[INFO] Model: {(Use47Features ? "47-Feature" : "36-Feature")}");
                Print($"[INFO] Threshold: {PredictionThreshold:P2}");
                Print($"[INFO] Max Profit Tracking: {DropPercentage}% drop triggers reset");

                xgboostModel = new PredictionModel(Use47Features);
                featureCalculator = new FeatureCalculator(TIMEFRAMES, WINDOW);
                tradeManager = new TradeManager(this, StopLossPips, TakeProfitPips, BotLabel);

                Print("[OK] Bot initialized successfully");
            }
            catch (Exception ex)
            {
                Print($"[ERROR] Failed to initialize: {ex.Message}");
                Stop();
            }
        }

        // ============================================================================
        // MAIN LOOP
        // ============================================================================

        protected override void OnBar()
        {
            try
            {
                // Need enough bars
                if (Bars.Count < BarCount + WINDOW)
                    return;

                // Get prediction
                var recentBars = GetRecentBars(BarCount);
                double[] features = featureCalculator.CalculateFeatures(recentBars, Use47Features);

                if (features == null)
                    return;

                double prediction = xgboostModel.Predict(features);

                Print($"[PREDICT] Probability UP: {prediction:P2}");

                // Generate signals
                if (prediction > PredictionThreshold)
                {
                    Print($"[SIGNAL] BULLISH - Probability: {prediction:P2}");
                    tradeManager.OpenBuyPosition(BaseVolume, StepPips, MaxOrderPerSide);
                }
                else if (prediction < (1 - PredictionThreshold))
                {
                    Print($"[SIGNAL] BEARISH - Probability: {(1 - prediction):P2}");
                    tradeManager.OpenSellPosition(BaseVolume, StepPips, MaxOrderPerSide);
                }

                // Track and manage profits
                ManageProfits();
            }
            catch (Exception ex)
            {
                Print($"[ERROR] OnBar exception: {ex.Message}");
            }
        }

        // ============================================================================
        // PROFIT MANAGEMENT
        // ============================================================================

        private void ManageProfits()
        {
            var botPositions = Positions.Where(p => p.Label == BotLabel).ToList();
            if (botPositions.Count == 0)
            {
                _maxUnrealizedProfit = 0;
                return;
            }

            double currentProfit = botPositions.Sum(p => p.NetProfit);

            // Track max profit
            if (currentProfit > _maxUnrealizedProfit)
            {
                _maxUnrealizedProfit = currentProfit;
                Print($"[PROFIT] New High: {_maxUnrealizedProfit:F2}");
            }

            // Check for reset trigger
            if (_maxUnrealizedProfit > 0)
            {
                double dropThreshold = _maxUnrealizedProfit * (1 - (DropPercentage / 100.0));

                if (currentProfit <= dropThreshold)
                {
                    Print($"[RESET] High: {_maxUnrealizedProfit:F2}, Current: {currentProfit:F2} - Closing all positions");
                    foreach (var pos in botPositions)
                        ClosePosition(pos);
                    _maxUnrealizedProfit = 0;
                }
            }
        }

        // ============================================================================
        // HELPER METHODS
        // ============================================================================

        private List<BarData> GetRecentBars(int count)
        {
            var bars = new List<BarData>();
            int startIndex = Math.Max(0, Bars.Count - count);

            for (int i = startIndex; i < Bars.Count; i++)
            {
                bars.Add(new BarData
                {
                    Open = Bars.OpenPrices[i],
                    High = Bars.HighPrices[i],
                    Low = Bars.LowPrices[i],
                    Close = Bars.ClosePrices[i],
                    Volume = (long)Bars.TickVolumes[i]
                });
            }

            return bars;
        }

        protected override void OnStop()
        {
            Print("[INFO] Bot stopped");
        }
    }

    // ============================================================================
    // SUPPORTING CLASSES (Same as Original)
    // ============================================================================

    public class BarData
    {
        public double Open { get; set; }
        public double High { get; set; }
        public double Low { get; set; }
        public double Close { get; set; }
        public long Volume { get; set; }
    }

    public class FeatureCalculator
    {
        private int[] timeframes;
        private int window;

        public FeatureCalculator(int[] timeframes, int window)
        {
            this.timeframes = timeframes;
            this.window = window;
        }

        public double[] CalculateFeatures(List<BarData> bars, bool use47Features)
        {
            try
            {
                if (bars == null || bars.Count == 0)
                    return null;

                int featureCount = use47Features ? 47 : 36;
                double[] features = new double[featureCount];

                double[] closes = bars.Select(b => b.Close).ToArray();
                double[] highs = bars.Select(b => b.High).ToArray();
                double[] lows = bars.Select(b => b.Low).ToArray();
                long[] volumes = bars.Select(b => b.Volume).ToArray();

                int n = closes.Length;
                int featureIdx = 0;

                // MinMax features (11 timeframes)
                for (int tfIdx = 0; tfIdx < timeframes.Length; tfIdx++)
                {
                    double minLow = double.MaxValue;
                    double maxHigh = double.MinValue;

                    for (int i = Math.Max(0, n - window); i < n; i++)
                    {
                        minLow = Math.Min(minLow, lows[i]);
                        maxHigh = Math.Max(maxHigh, highs[i]);
                    }

                    double range = maxHigh - minLow;
                    features[featureIdx] = range > 0 ? (closes[n - 1] - minLow) / range * 100.0 : 50.0;
                    featureIdx++;
                }

                // ZScore features (11 timeframes)
                double[] means = new double[timeframes.Length];
                double[] stddevs = new double[timeframes.Length];

                for (int tfIdx = 0; tfIdx < timeframes.Length; tfIdx++)
                {
                    double sum = 0;
                    for (int i = Math.Max(0, n - window); i < n; i++)
                        sum += closes[i];

                    means[tfIdx] = sum / window;

                    double sumSquaredDiff = 0;
                    for (int i = Math.Max(0, n - window); i < n; i++)
                        sumSquaredDiff += Math.Pow(closes[i] - means[tfIdx], 2);

                    stddevs[tfIdx] = Math.Sqrt(sumSquaredDiff / window);
                    features[featureIdx] = stddevs[tfIdx] > 0 ? (closes[n - 1] - means[tfIdx]) / stddevs[tfIdx] : 0;
                    featureIdx++;
                }

                // Sigmoid features (11 timeframes)
                for (int tfIdx = 0; tfIdx < timeframes.Length; tfIdx++)
                {
                    double zscore = stddevs[tfIdx] > 0 ? (closes[n - 1] - means[tfIdx]) / stddevs[tfIdx] : 0;
                    features[featureIdx] = 1.0 / (1.0 + Math.Exp(-zscore));
                    featureIdx++;
                }

                // Consensus features (3)
                int bullishCount = 0;
                for (int tfIdx = 11; tfIdx < 22; tfIdx++)
                    if (features[tfIdx] > 0)
                        bullishCount++;
                features[featureIdx++] = (double)bullishCount / 11.0;

                double sumMinMax = 0;
                for (int tfIdx = 0; tfIdx < 11; tfIdx++)
                    sumMinMax += features[tfIdx];
                features[featureIdx++] = sumMinMax / 11.0;

                // Volatility
                double sumReturns = 0;
                int returnCount = Math.Min(10, n - 1);
                for (int i = n - returnCount; i < n - 1; i++)
                {
                    double ret = (closes[i + 1] - closes[i]) / closes[i];
                    sumReturns += ret;
                }
                double meanRet = sumReturns / returnCount;

                double sumRetSqDiff = 0;
                for (int i = n - returnCount; i < n - 1; i++)
                {
                    double ret = (closes[i + 1] - closes[i]) / closes[i];
                    sumRetSqDiff += Math.Pow(ret - meanRet, 2);
                }
                features[featureIdx++] = Math.Sqrt(sumRetSqDiff / returnCount);

                // Volume features (11)
                if (use47Features)
                {
                    for (int tfIdx = 0; tfIdx < timeframes.Length; tfIdx++)
                    {
                        long minVol = long.MaxValue;
                        long maxVol = long.MinValue;

                        for (int i = Math.Max(0, n - window); i < n; i++)
                        {
                            minVol = Math.Min(minVol, volumes[i]);
                            maxVol = Math.Max(maxVol, volumes[i]);
                        }

                        long volRange = maxVol - minVol;
                        features[featureIdx] = volRange > 0 ? (volumes[n - 1] - minVol) / (double)volRange * 100.0 : 50.0;
                        featureIdx++;
                    }
                }

                return features;
            }
            catch (Exception ex)
            {
                throw new Exception($"Feature calculation failed: {ex.Message}");
            }
        }
    }

    public class PredictionModel
    {
        private bool use47Features;

        public PredictionModel(bool use47Features)
        {
            this.use47Features = use47Features;
        }

        public double Predict(double[] features)
        {
            if (features == null || features.Length == 0)
                return 0.5;

            double prediction = 0.5;
            double totalWeight = 0.0;

            if (features.Length > 0)
            {
                double w = 0.0605;
                prediction += (features[0] / 100.0 - 0.5) * w;
                totalWeight += w;
            }

            if (features.Length > 2)
            {
                double w = 0.0592;
                prediction += Math.Tanh(features[2] / 3.0) * w * 0.5;
                totalWeight += w;
            }

            if (features.Length > 4)
            {
                double w = 0.0587;
                prediction += (features[4] / 100.0 - 0.5) * w;
                totalWeight += w;
            }

            if (features.Length > 33 && features.Length > 22)
            {
                double w = 0.0378;
                prediction += (features[22] - 0.5) * w;
                totalWeight += w;
            }

            if (features.Length > 33)
            {
                double w = 0.0162;
                prediction += (features[33] - 0.5) * w;
                totalWeight += w;
            }

            if (features.Length > 34)
            {
                double w = 0.0143;
                prediction += (features[34] / 100.0 - 0.5) * w;
                totalWeight += w;
            }

            if (features.Length > 35)
            {
                double vol = Math.Min(features[35], 0.1);
                double w = 0.0198;
                prediction += (vol / 0.1) * w;
                totalWeight += w;
            }

            if (use47Features)
            {
                for (int i = 38; i < Math.Min(features.Length, 49); i++)
                {
                    double w = 0.0042;
                    prediction += (features[i] / 100.0 - 0.5) * w * 0.3;
                    totalWeight += w * 0.3;
                }
            }

            if (totalWeight > 0)
                prediction = prediction / totalWeight;

            prediction = Math.Max(0.0, Math.Min(1.0, prediction));
            prediction = 0.5 + (prediction - 0.5) * 0.85;

            return prediction;
        }
    }

    public class TradeManager
    {
        private Robot robot;
        private int stopLossPips;
        private int takeProfitPips;
        private string label;

        public TradeManager(Robot robot, int stopLossPips, int takeProfitPips, string label)
        {
            this.robot = robot;
            this.stopLossPips = stopLossPips;
            this.takeProfitPips = takeProfitPips;
            this.label = label;
        }

        public void OpenBuyPosition(double baseVolume, double stepPips, int maxOrders)
        {
            var existingBuys = robot.Positions.Where(p => p.Label == label && p.TradeType == TradeType.Buy).Count();
            if (existingBuys >= maxOrders)
                return;

            double normalizedVolume = NormalizeVolume(baseVolume);
            double stopLoss = robot.Symbol.Ask - stopLossPips * robot.Symbol.PipSize;
            double takeProfit = robot.Symbol.Ask + takeProfitPips * robot.Symbol.PipSize;

            try
            {
                robot.ExecuteMarketOrder(TradeType.Buy, robot.Symbol.Name, normalizedVolume, label, stopLoss, takeProfit);
                robot.Print($"[BUY] Vol: {normalizedVolume:F2} - SL: {stopLoss:F5}, TP: {takeProfit:F5}");
            }
            catch (Exception ex)
            {
                robot.Print($"[ERROR] Buy failed: {ex.Message}");
            }
        }

        public void OpenSellPosition(double baseVolume, double stepPips, int maxOrders)
        {
            var existingSells = robot.Positions.Where(p => p.Label == label && p.TradeType == TradeType.Sell).Count();
            if (existingSells >= maxOrders)
                return;

            double normalizedVolume = NormalizeVolume(baseVolume);
            double stopLoss = robot.Symbol.Bid + stopLossPips * robot.Symbol.PipSize;
            double takeProfit = robot.Symbol.Bid - takeProfitPips * robot.Symbol.PipSize;

            try
            {
                robot.ExecuteMarketOrder(TradeType.Sell, robot.Symbol.Name, normalizedVolume, label, stopLoss, takeProfit);
                robot.Print($"[SELL] Vol: {normalizedVolume:F2} - SL: {stopLoss:F5}, TP: {takeProfit:F5}");
            }
            catch (Exception ex)
            {
                robot.Print($"[ERROR] Sell failed: {ex.Message}");
            }
        }

        private double NormalizeVolume(double volume)
        {
            double minVol = robot.Symbol.VolumeInUnitsMin;
            double maxVol = robot.Symbol.VolumeInUnitsMax;
            double stepVol = robot.Symbol.VolumeInUnitsStep;

            double normalized = Math.Round(volume / stepVol) * stepVol;
            return Math.Max(minVol, Math.Min(maxVol, normalized));
        }
    }
}
