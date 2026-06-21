using cAlgo.API;
using System;
using System.Collections.Generic;

namespace cAlgo.Indicators
{
    [Robot(TimeZone = TimeZones.UTC, AccessRights = AccessRights.None)]
    public class GoldSilverSignal : Robot
    {
            [Parameter("Trailing Drop Percent", DefaultValue = 30, MinValue = 10, MaxValue = 1000)]
            public double TrailingDropPercent { get; set; }

            private Dictionary<long, double> profitPeak = new Dictionary<long, double>();

            [Parameter("Take Profit (pips)", DefaultValue = 50, MinValue = 1, MaxValue = 1000)]
            public double TakeProfit { get; set; }

            [Parameter("Stop Loss (pips)", DefaultValue = 30, MinValue = 1, MaxValue = 1000)]
            public double StopLoss { get; set; }

            [Parameter("Buy Threshold", DefaultValue = 0.5, MinValue = 0.01, MaxValue = 2.0)]
            public double BuyThreshold { get; set; }

            [Parameter("Sell Threshold", DefaultValue = -0.5, MinValue = -2.0, MaxValue = -0.01)]
            public double SellThreshold { get; set; }

            [Parameter("Volume", DefaultValue = 50, MinValue = 10, MaxValue = 1000)]
            public double Volume { get; set; }

            [Parameter("Short Mean Period", DefaultValue = 3)]
            public int Period1 { get; set; }

            [Parameter("Long Mean Period", DefaultValue = 7)]
            public int Period2 { get; set; }

            [Parameter("Volatility Period", DefaultValue = 10)]
            public int VolPeriod { get; set; }

            [Parameter("Volume Period", DefaultValue = 7)]
            public int VolumePeriod { get; set; }

            private double[] closeMean1, closeStd1, closeMean2, closeStd2;
            private double[] volRank, rankZ1, rankZ2, decay1, decay2;
            private double[] volumeRank, highLowRank;

            protected override void OnStart()
            {
                int barsCount = Bars.Count;
                closeMean1 = new double[barsCount];
                closeStd1 = new double[barsCount];
                closeMean2 = new double[barsCount];
                closeStd2 = new double[barsCount];

                volRank = new double[barsCount];
                rankZ1 = new double[barsCount];
                rankZ2 = new double[barsCount];

                decay1 = new double[barsCount];
                decay2 = new double[barsCount];

                volumeRank = new double[barsCount];
                highLowRank = new double[barsCount];
            }

            protected override void OnTick()
            {
                int index = Bars.Count - 1;
                int maxPeriod = Math.Max(Math.Max(Period1, Period2), Math.Max(VolPeriod, VolumePeriod));
                if (index < maxPeriod)
                    return;

                var closePricesList = new List<double>(Bars.ClosePrices.Count);
                for (int i = 0; i < Bars.ClosePrices.Count; i++)
                    closePricesList.Add(Bars.ClosePrices[i]);

                var tickVolumesList = new List<double>(Bars.TickVolumes.Count);
                for (int i = 0; i < Bars.TickVolumes.Count; i++)
                    tickVolumesList.Add(Bars.TickVolumes[i]);

                closeMean1[index] = RollingMean(closePricesList, index, Period1);
                closeStd1[index] = RollingStdDev(closePricesList, index, Period1);
                closeMean2[index] = RollingMean(closePricesList, index, Period2);
                closeStd2[index] = RollingStdDev(closePricesList, index, Period2);

                double vol = RollingStdDev(closePricesList, index, VolPeriod);
                volRank[index] = vol;

                double z1 = closeStd1[index] == 0 ? 0 :
                    -(Bars.ClosePrices[index] - closeMean1[index]) / closeStd1[index];
                double z2 = closeStd2[index] == 0 ? 0 :
                    -(Bars.ClosePrices[index] - closeMean2[index]) / closeStd2[index];
                rankZ1[index] = z1;
                rankZ2[index] = z2;

                decay1[index] = DecayLinear(rankZ1, index, 2);
                decay2[index] = DecayLinear(rankZ2, index, 5);

                double avgVolume = RollingMean(tickVolumesList, index, VolumePeriod);
                double volRatio = avgVolume == 0 ? 0 : Bars.TickVolumes[index] / avgVolume;
                volumeRank[index] = volRatio;

                double range = Bars.HighPrices[index] - Bars.LowPrices[index];
                double highLowRatio = range == 0 ? 0 :
                    (Bars.HighPrices[index] - Bars.ClosePrices[index]) / range;
                highLowRank[index] = highLowRatio;

                double[] productSeries = new double[4];
                for (int i = 0; i < 4; i++)
                {
                    int idx = index - i;
                    productSeries[i] = idx < 0 ? 0 : rankZ2[idx] * volumeRank[idx];
                }
                double decay3 = DecayLinear(productSeries);

                double signal =
                    0.4 * (volRank[index] * decay1[index] + (1 - volRank[index]) * decay2[index]) +
                    0.3 * decay3 +
                    0.3 * highLowRank[index];

                Print("Signal: {0}", signal);

                var buyPositions = Positions.FindAll("GoldSilverSignal", SymbolName, TradeType.Buy);
                var sellPositions = Positions.FindAll("GoldSilverSignal", SymbolName, TradeType.Sell);

                if (signal > BuyThreshold && buyPositions.Length == 0)
                {
                    ExecuteMarketOrder(
                        TradeType.Buy,
                        SymbolName,
                        Volume,
                        "GoldSilverSignal",
                        StopLoss,
                        TakeProfit
                    );
                }

                if (signal < SellThreshold && sellPositions.Length == 0)
                {
                    ExecuteMarketOrder(
                        TradeType.Sell,
                        SymbolName,
                        Volume,
                        "GoldSilverSignal",
                        StopLoss,
                        TakeProfit
                    );
                }

                if (signal < 0 && buyPositions.Length > 0)
                {
                    foreach (var pos in buyPositions)
                        ClosePosition(pos);
                }

                if (signal > 0 && sellPositions.Length > 0)
                {
                    foreach (var pos in sellPositions)
                        ClosePosition(pos);
                }

                foreach (var pos in Positions.FindAll("GoldSilverSignal", SymbolName))
                {
                    double currentProfit = pos.GrossProfit;
                    double peak = profitPeak.ContainsKey(pos.Id) ? profitPeak[pos.Id] : currentProfit;
                    if (currentProfit > peak)
                    {
                        profitPeak[pos.Id] = currentProfit;
                        peak = currentProfit;
                    }
                    if (peak > 0 && currentProfit < peak * (1 - TrailingDropPercent / 100.0))
                    {
                        double newStopLoss = pos.EntryPrice + (Symbol.PipSize * (pos.TradeType == TradeType.Buy ? (Symbol.Bid - pos.EntryPrice) / Symbol.PipSize : (pos.EntryPrice - Symbol.Ask) / Symbol.PipSize));
                        ModifyPosition(pos, newStopLoss, pos.TakeProfit);
                        profitPeak[pos.Id] = currentProfit;
                    }
                }
            }

            protected override void OnStop()
            {
                // Cleanup or final actions if needed
            }

            private double RollingMean(IReadOnlyList<double> series, int index, int period)
            {
                if (index < period - 1)
                    return 0;
                double sum = 0;
                for (int i = index - period + 1; i <= index; i++)
                    sum += series[i];
                return sum / period;
            }

            private double RollingStdDev(IReadOnlyList<double> series, int index, int period)
            {
                if (index < period - 1)
                    return 0;
                double mean = RollingMean(series, index, period);
                double sumSq = 0;
                for (int i = index - period + 1; i <= index; i++)
                    sumSq += Math.Pow(series[i] - mean, 2);
                return Math.Sqrt(sumSq / period);
            }

            private double DecayLinear(double[] series, int index, int period)
            {
                if (index < period - 1)
                    return series[index];
                double weightedSum = 0;
                double weightTotal = 0;
                for (int i = 0; i < period; i++)
                {
                    int idx = index - i;
                    double weight = period - i;
                    weightedSum += series[idx] * weight;
                    weightTotal += weight;
                }
                return weightedSum / weightTotal;
            }

            private double DecayLinear(double[] values)
            {
                int period = values.Length;
                double weightedSum = 0;
                double weightTotal = 0;
                for (int i = 0; i < period; i++)
                {
                    double weight = period - i;
                    weightedSum += values[i] * weight;
                    weightTotal += weight;
                }
                return weightedSum / weightTotal;
            }
        }
    }