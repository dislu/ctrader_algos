using cAlgo.API;
using cAlgo.API.Indicators;
using System;

namespace cAlgo.Robots
{
[Robot(TimeZone = TimeZones.UTC, AccessRights = AccessRights.None)]
public class AdvancedSessionBot : Robot
{
// PARAMETERS
[Parameter("Volume", DefaultValue = 10000)]
public int Volume { get; set; }

[Parameter("Risk Percent Per Trade", DefaultValue = 1.0)]
public double RiskPercent { get; set; }

[Parameter("Use Risk Management", DefaultValue = false)]
public bool UseRiskManagement { get; set; }

[Parameter("ATR Period", DefaultValue = 14)]
public int AtrPeriod { get; set; }

[Parameter("ATR Multiplier", DefaultValue = 2.0)]
public double AtrMultiplier { get; set; }

[Parameter("EMA Period", DefaultValue = 50)]
public int EmaPeriod { get; set; }

[Parameter("Max Spread", DefaultValue = 30)]
public double MaxSpread { get; set; }

// --- Optimization Parameters ---
[Parameter("Stop Loss Multiplier", DefaultValue = 2.0)]
public double StopLossMultiplier { get; set; }

[Parameter("Take Profit Multiplier", DefaultValue = 2.0)]
public double TakeProfitMultiplier { get; set; }

private double asianHigh, asianLow;
private bool sweepHigh, sweepLow;
private bool traded;

private AverageTrueRange atr;
private ExponentialMovingAverage ema;

protected override void OnStart()
{
atr = Indicators.AverageTrueRange(AtrPeriod, MovingAverageType.Simple);
ema = Indicators.ExponentialMovingAverage(Bars.ClosePrices, EmaPeriod);

ResetDaily();
}

private void ResetDaily()
{
asianHigh = double.MinValue;
asianLow = double.MaxValue;
sweepHigh = false;
sweepLow = false;
traded = false;
}

protected override void OnBar()
{
var now = Server.Time;

// Reset daily
if (now.Hour == 0 && now.Minute == 0)
ResetDaily();

// Spread filter
if (Symbol.Spread > MaxSpread)
return;

int hour = now.Hour;

// --- 1. Asian Range (adjust to broker time) ---
if (hour >= 0 && hour <= 6)
{
asianHigh = Math.Max(asianHigh, Bars.HighPrices.Last(1));
asianLow = Math.Min(asianLow, Bars.LowPrices.Last(1));
}

// --- 2. Sweep Detection ---
if (hour > 6 && hour < 8)
{
if (Bars.HighPrices.Last(1) > asianHigh)
sweepHigh = true;

if (Bars.LowPrices.Last(1) < asianLow)
sweepLow = true;
}

// --- 3. London / NY Trading Window ---
if ((hour >= 7 && hour <= 10) || (hour >= 13 && hour <= 16))
{
if (traded) return;

double atrValue = atr.Result.LastValue;
double emaValue = ema.Result.LastValue;
double price = Bars.ClosePrices.Last(1);

// Convert ATR from price to pips
double atrPips = atrValue / Symbol.PipSize;

// ===== SELL LOGIC =====
if (sweepHigh &&
		price < emaValue && // trend filter
		Bars.ClosePrices.Last(1) < Bars.LowPrices.Last(2)) // MSS
	{
		double sl = atrPips * StopLossMultiplier;
		double tp = atrPips * TakeProfitMultiplier;
		int tradeVolume = Volume;
		if (UseRiskManagement && sl > 0)
		{
			double riskAmount = Account.Balance * (RiskPercent / 100.0);
			double pipValue = Symbol.PipValue;
			long rawVolume = (long)(riskAmount / (sl * pipValue));
			// Round to nearest step
			long step = (long)Symbol.VolumeInUnitsStep;
			long min = (long)Symbol.VolumeInUnitsMin;
			long max = (long)Symbol.VolumeInUnitsMax;
			long roundedVolume = Math.Max(min, Math.Min(max, (rawVolume / step) * step));
			tradeVolume = (int)roundedVolume;
		}
		Print("SELL: Volume={0}, SL(pips)={1}, TP(pips)={2}, Price={3}, RiskMgmt={4}", tradeVolume, sl, tp, price, UseRiskManagement);
		ExecuteMarketOrder(TradeType.Sell, SymbolName, tradeVolume, "Sell", sl, tp);
		traded = true;
	}

// ===== BUY LOGIC =====
if (sweepLow &&
		price > emaValue &&
		Bars.ClosePrices.Last(1) > Bars.HighPrices.Last(2))
	{
		double sl = atrPips * StopLossMultiplier;
		double tp = atrPips * TakeProfitMultiplier;
		int tradeVolume = Volume;
		if (UseRiskManagement && sl > 0)
		{
			double riskAmount = Account.Balance * (RiskPercent / 100.0);
			double pipValue = Symbol.PipValue;
			long rawVolume = (long)(riskAmount / (sl * pipValue));
			// Round to nearest step
			long step = (long)Symbol.VolumeInUnitsStep;
			long min = (long)Symbol.VolumeInUnitsMin;
			long max = (long)Symbol.VolumeInUnitsMax;
			long roundedVolume = Math.Max(min, Math.Min(max, (rawVolume / step) * step));
			tradeVolume = (int)roundedVolume;
		}
		Print("BUY: Volume={0}, SL(pips)={1}, TP(pips)={2}, Price={3}, RiskMgmt={4}", tradeVolume, sl, tp, price, UseRiskManagement);
		ExecuteMarketOrder(TradeType.Buy, SymbolName, tradeVolume, "Buy", sl, tp);
		traded = true;
	}
}
}

protected override void OnTick()
{
// No break-even or trailing stop logic. All stop loss and take profit are set only at order entry.
}
}
}