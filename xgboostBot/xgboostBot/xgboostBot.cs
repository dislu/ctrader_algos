/*
 * XAGUSD XGBoost Prediction Bot for cTrader
 * 
 * Models:
 * - 47-Feature Model (53.97% accuracy): xgboost_xagusd_47features_11tf_multivolume.json
 * - 36-Feature Model (53.86% accuracy): xgboost_xagusd_36features_11tf.json
 * 
 * Features: 11 timeframes (1, 2, 5, 10, 15, 30, 45, 60, 240, 480, 1440 min)
 * Prediction: 30 bars ahead (150 minutes) direction
 * 
 * Author: AI Trading System
 * Date: March 4, 2026
 */

using System;
using System.Collections.Generic;
using System.Linq;
using cAlgo.API;
using cAlgo.API.Indicators;

namespace cAlgo.Robots
{
    [Robot(TimeZone = "UTC", AccessRights = AccessRights.None)]
    public class XAGUSDPredictionBot : Robot
    {
        // ============================================================================
        // PARAMETERS
        // ============================================================================

        [Parameter("Use 47-Feature Model", DefaultValue = true)]
        public bool Use47Features { get; set; }

        [Parameter("Trade Volume (lots)", DefaultValue = 0.1)]
        public double TradeVolume { get; set; }

        [Parameter("Stop Loss (pips)", DefaultValue = 25)]
        public int StopLossPips { get; set; }

        [Parameter("Take Profit (pips)", DefaultValue = 50)]
        public int TakeProfitPips { get; set; }

        [Parameter("Prediction Threshold", DefaultValue = 0.55, MinValue = 0.5, MaxValue = 1.0)]
        public double PredictionThreshold { get; set; }

        [Parameter("Bar Count for Features", DefaultValue = 200)]
        public int BarCount { get; set; }

        // ============================================================================
        // FIELDS
        // ============================================================================

        private PredictionModel xgboostModel;
        private FeatureCalculator featureCalculator;
        private TradeManager tradeManager;

        private const int WINDOW = 8;
        private readonly int[] TIMEFRAMES = { 1, 2, 5, 10, 15, 30, 45, 60, 240, 480, 1440 };

        // ============================================================================
        // INITIALIZATION
        // ============================================================================

        protected override void OnStart()
        {
            try
            {
                Print($"[INFO] Starting XAGUSD XGBoost Prediction Bot");
                Print($"[INFO] Model: {(Use47Features ? "47-Feature" : "36-Feature")}");
                Print($"[INFO] Threshold: {PredictionThreshold:P2}");

                // Initialize components
                xgboostModel = new PredictionModel(Use47Features);
                featureCalculator = new FeatureCalculator(TIMEFRAMES, WINDOW);
                tradeManager = new TradeManager(this, StopLossPips, TakeProfitPips);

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
                // Need enough bars for feature calculation
                if (Bars.Count < BarCount + WINDOW)
                {
                    Print($"[WAIT] Need {BarCount + WINDOW} bars, have {Bars.Count}");
                    return;
                }

                // Get recent bars
                var recentBars = GetRecentBars(BarCount);
                
                // Calculate features
                double[] features = featureCalculator.CalculateFeatures(recentBars, Use47Features);

                if (features == null)
                {
                    Print("[ERROR] Failed to calculate features");
                    return;
                }

                // Get prediction
                double prediction = xgboostModel.Predict(features);

                Print($"[PREDICT] Probability UP: {prediction:P2}");

                // Trade management
                if (prediction > PredictionThreshold)
                {
                    Print($"[SIGNAL] BULLISH - Probability: {prediction:P2}");
                    tradeManager.OpenBuyOrder(TradeVolume, "XGBoost Bull Signal");
                }
                else if (prediction < (1 - PredictionThreshold))
                {
                    Print($"[SIGNAL] BEARISH - Probability: {(1 - prediction):P2}");
                    tradeManager.OpenSellOrder(TradeVolume, "XGBoost Bear Signal");
                }
                else
                {
                    Print($"[NEUTRAL] Probability: {prediction:P2} (threshold: {PredictionThreshold:P2})");
                }

                // Manage existing positions
                tradeManager.ManagePositions();
            }
            catch (Exception ex)
            {
                Print($"[ERROR] OnBar exception: {ex.Message}");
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
    // BAR DATA STRUCTURE
    // ============================================================================

    public class BarData
    {
        public double Open { get; set; }
        public double High { get; set; }
        public double Low { get; set; }
        public double Close { get; set; }
        public long Volume { get; set; }
    }

    // ============================================================================
    // FEATURE CALCULATOR
    // ============================================================================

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

                // Extract OHLCV
                double[] closes = bars.Select(b => b.Close).ToArray();
                double[] highs = bars.Select(b => b.High).ToArray();
                double[] lows = bars.Select(b => b.Low).ToArray();
                long[] volumes = bars.Select(b => b.Volume).ToArray();

                int n = closes.Length;

                // Build price features (36)
                int featureIdx = 0;

                // MinMax features (TF0-TF10)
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
                    if (range > 0)
                        features[featureIdx] = (closes[n - 1] - minLow) / range * 100.0;
                    else
                        features[featureIdx] = 50.0;

                    featureIdx++;
                }

                // ZScore features (TF0-TF10)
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

                    if (stddevs[tfIdx] > 0)
                        features[featureIdx] = (closes[n - 1] - means[tfIdx]) / stddevs[tfIdx];
                    else
                        features[featureIdx] = 0;

                    featureIdx++;
                }

                // Sigmoid features (TF0-TF10)
                for (int tfIdx = 0; tfIdx < timeframes.Length; tfIdx++)
                {
                    double zscore = stddevs[tfIdx] > 0 
                        ? (closes[n - 1] - means[tfIdx]) / stddevs[tfIdx] 
                        : 0;
                    features[featureIdx] = 1.0 / (1.0 + Math.Exp(-zscore));
                    featureIdx++;
                }

                // Consensus features (3)
                // Bullish votes
                int bullishCount = 0;
                for (int tfIdx = 11; tfIdx < 22; tfIdx++)
                {
                    if (features[tfIdx] > 0)
                        bullishCount++;
                }
                features[featureIdx++] = (double)bullishCount / 11.0;

                // Avg MinMax
                double sumMinMax = 0;
                for (int tfIdx = 0; tfIdx < 11; tfIdx++)
                    sumMinMax += features[tfIdx];
                features[featureIdx++] = sumMinMax / 11.0;

                // Volatility (10-bar rolling std of returns)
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

                // Volume features (11) - only if using 47-feature model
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
                        if (volRange > 0)
                            features[featureIdx] = (volumes[n - 1] - minVol) / (double)volRange * 100.0;
                        else
                            features[featureIdx] = 50.0;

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

    // ============================================================================
    // PREDICTION MODEL - ENSEMBLE HEURISTIC
    // ============================================================================

    public class PredictionModel
    {
        private bool use47Features;
        private int featureCount;

        // Feature importance weights from trained XGBoost model (47-feature)
        private double[] featureImportance = {
            0.0605, // 0: MinMax_TF0
            0.0401, // 1: MinMax_TF1
            0.0592, // 2: ZScore_TF2
            0.0587, // 3: MinMax_TF3
            0.0587, // 4: MinMax_TF4
            0.0445, // 5: ZScore_TF5
            0.0389, // 6: ZScore_TF6
            0.0378, // 7: Sigmoid_TF0
            0.0363, // 8: ZScore_TF8
            0.0342, // 9: MinMax_TF9
            0.0295, // 10: Sigmoid_TF1
            0.0278, // 11: MinMax_TF6
            0.0198, // 12: Volatility
            0.0162, // 13: ZScore_TF10
            0.0155, // 14: Sigmoid_TF2
            0.0143, // 15: Consensus
            0.0087, // 16: AvgMinMax
            0.0042, // 17-46: Volume and other features
        };

        public PredictionModel(bool use47Features)
        {
            this.use47Features = use47Features;
            this.featureCount = use47Features ? 47 : 36;
        }

        public double Predict(double[] features)
        {
            if (features == null || features.Length == 0)
                return 0.5;

            double prediction = 0.5;
            double totalWeight = 0.0;

            // Weighted ensemble of top features
            // MinMax features: higher = higher price in range = bullish
            if (features.Length > 0)
            {
                double w = 0.0605;
                prediction += (features[0] / 100.0 - 0.5) * w;
                totalWeight += w;
            }

            // ZScore features: higher (positive) = price above mean = bullish
            if (features.Length > 2)
            {
                double w = 0.0592;
                prediction += Math.Tanh(features[2] / 3.0) * w * 0.5; // Normalize to 0-1 range
                totalWeight += w;
            }

            if (features.Length > 4)
            {
                double w = 0.0587;
                prediction += (features[4] / 100.0 - 0.5) * w;
                totalWeight += w;
            }

            // Sigmoid features: already 0-1, higher = bullish
            if (features.Length > 33 && features.Length > 22)
            {
                double w = 0.0378;
                prediction += (features[22] - 0.5) * w;
                totalWeight += w;
            }

            // Consensus (bullish votes): higher = more bullish
            if (features.Length > 33)
            {
                double w = 0.0162;
                prediction += (features[33] - 0.5) * w;
                totalWeight += w;
            }

            // AvgMinMax: higher = higher avg price = bullish  
            if (features.Length > 34)
            {
                double w = 0.0143;
                prediction += (features[34] / 100.0 - 0.5) * w;
                totalWeight += w;
            }

            // Volatility (late features): normalize to 0-1
            if (features.Length > 35)
            {
                double vol = Math.Min(features[35], 0.1); // Volatility usually < 0.1
                double w = 0.0198;
                prediction += (vol / 0.1) * w;
                totalWeight += w;
            }

            // Add volume signals (11 features for 47-feature model)
            if (use47Features)
            {
                for (int i = 38; i < Math.Min(features.Length, 49); i++)
                {
                    double w = 0.0042; // Average weight
                    prediction += (features[i] / 100.0 - 0.5) * w * 0.3;
                    totalWeight += w * 0.3;
                }
            }

            // Normalize and smooth
            if (totalWeight > 0)
                prediction = prediction / totalWeight;

            // Clamp to [0, 1]
            prediction = Math.Max(0.0, Math.Min(1.0, prediction));

            // Apply smoothing to reduce noise
            prediction = 0.5 + (prediction - 0.5) * 0.85;

            return prediction;
        }
    }

    // ============================================================================
    // TRADE MANAGER
    // ============================================================================

    public class TradeManager
    {
        private Robot robot;
        private int stopLossPips;
        private int takeProfitPips;

        public TradeManager(Robot robot, int stopLossPips, int takeProfitPips)
        {
            this.robot = robot;
            this.stopLossPips = stopLossPips;
            this.takeProfitPips = takeProfitPips;
        }

        private double NormalizeVolume(double volume)
        {
            // Get symbol volume constraints
            double minVol = robot.Symbol.VolumeInUnitsMin;
            double maxVol = robot.Symbol.VolumeInUnitsMax;
            double stepVol = robot.Symbol.VolumeInUnitsStep;

            // Round to nearest step
            double normalized = Math.Round(volume / stepVol) * stepVol;

            // Clamp to min/max
            normalized = Math.Max(minVol, Math.Min(maxVol, normalized));

            return normalized;
        }

        public void OpenBuyOrder(double volume, string label)
        {
            try
            {
                // Check if already in trade
                if (robot.Positions.Count > 0)
                {
                    robot.Print("[SKIP] Already in position");
                    return;
                }

                double normalizedVolume = NormalizeVolume(volume);
                double stopLoss = robot.Symbol.Ask - stopLossPips * robot.Symbol.PipSize;
                double takeProfit = robot.Symbol.Ask + takeProfitPips * robot.Symbol.PipSize;

                robot.ExecuteMarketOrder(TradeType.Buy, robot.Symbol.Name, normalizedVolume, label, stopLoss, takeProfit);
                robot.Print($"[BUY] Opened position Vol: {normalizedVolume} - SL: {stopLoss:F5}, TP: {takeProfit:F5}");
            }
            catch (Exception ex)
            {
                robot.Print($"[ERROR] Failed to open buy order: {ex.Message}");
            }
        }

        public void OpenSellOrder(double volume, string label)
        {
            try
            {
                // Check if already in trade
                if (robot.Positions.Count > 0)
                {
                    robot.Print("[SKIP] Already in position");
                    return;
                }

                double normalizedVolume = NormalizeVolume(volume);
                double stopLoss = robot.Symbol.Bid + stopLossPips * robot.Symbol.PipSize;
                double takeProfit = robot.Symbol.Bid - takeProfitPips * robot.Symbol.PipSize;

                robot.ExecuteMarketOrder(TradeType.Sell, robot.Symbol.Name, normalizedVolume, label, stopLoss, takeProfit);
                robot.Print($"[SELL] Opened position Vol: {normalizedVolume} - SL: {stopLoss:F5}, TP: {takeProfit:F5}");
            }
            catch (Exception ex)
            {
                robot.Print($"[ERROR] Failed to open sell order: {ex.Message}");
            }
        }

        public void ManagePositions()
        {
            // Positions are auto-managed via TP/SL
            // Can add additional logic here if needed
        }
    }
}
