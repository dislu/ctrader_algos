using System;
using System.Collections.Generic;
using System.Linq;
using cAlgo.API;
using cAlgo.API.Indicators;
using cAlgo.API.Internals;

namespace cAlgo
{
    [Robot(AccessRights = AccessRights.None)]
    public class VPINBot : Robot
    {
        // --- Strategy Parameters ---
        [Parameter("Bucket Volume (V)", DefaultValue = 1000, Group = "VPIN Settings")]
        public int BucketVolume { get; set; }

        [Parameter("Rolling Window (N)", DefaultValue = 20, Group = "VPIN Settings")]
        public int WindowSize { get; set; }

        [Parameter("High Toxicity Threshold", DefaultValue = 0.6, MinValue = 0.5, MaxValue = 0.95, Step = 0.05, Group = "VPIN Settings")]
        public double HighToxicityThreshold { get; set; }

        [Parameter("Low Toxicity Threshold", DefaultValue = 0.4, MinValue = 0.05, MaxValue = 0.5, Step = 0.05, Group = "VPIN Settings")]
        public double LowToxicityThreshold { get; set; }

        [Parameter("Volume Lot Size", DefaultValue = 0.1, MinValue = 0.01, Step = 0.01, Group = "Execution")]
        public double Volume { get; set; }

        [Parameter("Stop Loss (Pips)", DefaultValue = 30, MinValue = 1, Group = "Risk Management")]
        public double StopLossPips { get; set; }

        [Parameter("Take Profit (Pips)", DefaultValue = 60, MinValue = 1, Group = "Risk Management")]
        public double TakeProfitPips { get; set; }

        [Parameter("Instance Label", DefaultValue = "VPIN_Alpha", Group = "System")]
        public string InstanceLabel { get; set; }

        // --- VPIN Calculation State ---
        private double _bucketAccumVol;
        private double _bucketAccumBuyVol;
        private readonly Queue<double> _imbalanceHistory = new Queue<double>();
        private double _currentVPIN = double.NaN;
        private double _currentRegime = double.NaN;

        private int _lastProcessedIndex = -1;
        private int _lastSignaledIndex = -1;

        protected override void OnStart()
        {
            Print("Initializing VPIN Regime Bot...");

            // Seed VPIN state from all available historical bars (excluding current forming bar)
            int seedCount = Bars.Count - 1;
            for (int i = 0; i < seedCount; i++)
                ProcessBarForVPIN(i);

            _lastProcessedIndex = seedCount - 1;

            double avgTickVol = seedCount > 0
                ? Enumerable.Range(0, seedCount).Average(i => Bars.TickVolumes[i])
                : 0;
            Print("Seeded {0} bars | Buckets completed: {1}/{2} required | Avg tick vol/bar: {3:F0} | BucketVolume: {4}",
                seedCount, _imbalanceHistory.Count, WindowSize, avgTickVol, BucketVolume);

            if (_imbalanceHistory.Count < WindowSize)
                Print("WARNING: Only {0} buckets completed. Need {1}. " +
                      "Lower BucketVolume (suggested: {2:F0}) or load more history.",
                      _imbalanceHistory.Count, WindowSize, avgTickVol * 5);
        }

        protected override void OnTick()
        {
            // Execution runs on bar closes
        }

        protected override void OnBar()
        {
            int targetIndex = Bars.Count - 2;

            if (targetIndex <= _lastSignaledIndex || targetIndex < WindowSize)
                return;

            // Process any bars not yet fed into the VPIN state
            for (int i = _lastProcessedIndex + 1; i <= targetIndex; i++)
                ProcessBarForVPIN(i);
            _lastProcessedIndex = targetIndex;

            double currentVpin = _currentVPIN;
            double regimeSignal = _currentRegime;

            if (double.IsNaN(currentVpin) || double.IsNaN(regimeSignal))
            {
                Print("Bar {0}: VPIN not ready — buckets so far: {1}/{2}",
                      targetIndex, _imbalanceHistory.Count, WindowSize);
                return;
            }

            Print("Bar {0}: VPIN={1:F4}  Regime={2}  Buckets={3}",
                  targetIndex, currentVpin, regimeSignal, _imbalanceHistory.Count);

            _lastSignaledIndex = targetIndex;

            // Process market execution rules
            ProcessRegimeLogic(regimeSignal, targetIndex);
        }

        private void ProcessRegimeLogic(double signal, int chartIndex)
        {
            var activePosition = Positions.Find(InstanceLabel, SymbolName);

            // --- REGIME 1: High Toxicity / Breakout Momentum ---
            if (signal >= 1.0)
            {
                if (activePosition == null)
                {
                    double priceChange = Bars.ClosePrices[chartIndex] - Bars.OpenPrices[chartIndex];
                    
                    if (priceChange > 0)
                    {
                        ExecuteMarketOrder(TradeType.Buy, "Toxic Flow Bullish Breakout");
                        DrawSignalArrow(true, chartIndex, "High VPIN Long");
                    }
                    else if (priceChange < 0)
                    {
                        ExecuteMarketOrder(TradeType.Sell, "Toxic Flow Bearish Breakout");
                        DrawSignalArrow(false, chartIndex, "High VPIN Short");
                    }
                }
            }
            // --- REGIME 2: Low Toxicity / Mean-Reversion Liquidity ---
            else if (signal <= -1.0)
            {
                if (activePosition != null)
                {
                    Print("Regime shifted to Low Toxicity Equilibrium. Closing position.");
                    ClosePosition(activePosition);
                    Chart.DrawText($"Exit_{chartIndex}", "Low Toxicity Exit", chartIndex, Bars.HighPrices[chartIndex], Color.Yellow);
                }
            }
        }

        private void ExecuteMarketOrder(TradeType tradeType, string comment)
        {
            var volumeInUnits = Symbol.QuantityToVolumeInUnits(Volume);
            var result = ExecuteMarketOrder(tradeType, SymbolName, volumeInUnits, InstanceLabel, StopLossPips, TakeProfitPips, comment);
            
            if (result.IsSuccessful)
            {
                Print("Successfully executed {0} position via VPIN Alpha Engine.", tradeType);
            }
            else
            {
                Print("Execution failed: {0}", result.Error);
            }
        }

        private void DrawSignalArrow(bool isLong, int index, string key)
        {
            string id = $"{key}_{index}";
            
            if (isLong)
            {
                var yValue = Bars.LowPrices[index] - (Symbol.PipSize * 10);
                Chart.DrawIcon(id, ChartIconType.UpArrow, index, yValue, Color.LimeGreen);
            }
            else
            {
                var yValue = Bars.HighPrices[index] + (Symbol.PipSize * 10);
                Chart.DrawIcon(id, ChartIconType.DownArrow, index, yValue, Color.Crimson);
            }
        }

        private void ProcessBarForVPIN(int index)
        {
            double barVolume = Bars.TickVolumes[index];
            double high = Bars.HighPrices[index];
            double low = Bars.LowPrices[index];
            double close = Bars.ClosePrices[index];

            // Classify bar volume as buy/sell using the bar's close position within its range
            double range = high - low;
            double buyFraction = range > 0
                ? Math.Max(0.0, Math.Min(1.0, (close - low) / range))
                : 0.5;

            _bucketAccumBuyVol += barVolume * buyFraction;
            _bucketAccumVol += barVolume;

            // Complete as many full buckets as the accumulated volume allows
            while (_bucketAccumVol >= BucketVolume)
            {
                double bucketBuy = _bucketAccumBuyVol * (BucketVolume / _bucketAccumVol);
                double bucketSell = BucketVolume - bucketBuy;
                double imbalance = Math.Abs(bucketBuy - bucketSell) / BucketVolume;

                _imbalanceHistory.Enqueue(imbalance);
                if (_imbalanceHistory.Count > WindowSize)
                    _imbalanceHistory.Dequeue();

                _bucketAccumVol -= BucketVolume;
                _bucketAccumBuyVol = _bucketAccumVol > 0
                    ? _bucketAccumBuyVol * (_bucketAccumVol / (_bucketAccumVol + BucketVolume))
                    : 0;
            }

            if (_imbalanceHistory.Count >= WindowSize)
            {
                _currentVPIN = _imbalanceHistory.Average();
                _currentRegime = _currentVPIN >= HighToxicityThreshold ? 1.0
                    : _currentVPIN <= LowToxicityThreshold ? -1.0
                    : 0.0;
            }
            else
            {
                _currentVPIN = double.NaN;
                _currentRegime = double.NaN;
            }
        }

        protected override void OnStop()
        {
            Print("Stopping VPIN automated execution module.");
        }
    }
}