# VPINBot — VPIN Regime Trading Bot

A cTrader cBot that uses the **Volume-synchronized Probability of Informed Trading (VPIN)** metric to classify market regimes and execute trend or exit trades accordingly.

---

## Strategy Overview

VPIN measures the imbalance between buyer-initiated and seller-initiated volume within fixed-size volume buckets. A high VPIN indicates elevated toxic (informed) order flow and is associated with directional momentum. A low VPIN indicates balanced, uninformed flow and is associated with mean-reversion or equilibrium conditions.

The bot classifies every completed bar into one of three regimes:

| Regime | VPIN Value | Signal | Action |
|--------|-----------|--------|--------|
| High Toxicity | ≥ 0.70 | `+1` | Open a directional position if none is active |
| Neutral | 0.30 – 0.70 | `0` | Hold — no action taken |
| Low Toxicity | ≤ 0.30 | `−1` | Close any active position |

Entry direction within the High Toxicity regime is determined by the bar's own price change (`close − open`): bullish bars trigger a Buy, bearish bars trigger a Sell.

---

## VPIN Calculation

$$\text{VPIN} = \frac{1}{N} \sum_{i=1}^{N} \frac{|V^B_i - V^S_i|}{V}$$

where:
- $V$ = bucket volume (fixed tick-volume threshold per bucket)
- $V^B_i$, $V^S_i$ = buy and sell volume within bucket $i$, estimated by the bar's close position within its high–low range
- $N$ = rolling window of completed buckets

**Buy fraction per bar:**

$$\text{buyFraction} = \frac{\text{close} - \text{low}}{\text{high} - \text{low}} \quad \text{(clamped to } [0, 1]\text{)}$$

Volume accumulates across bars until it reaches the bucket threshold $V$, at which point the bucket imbalance is recorded and the residual volume carries over to the next bucket.

---

## Parameters

### VPIN Settings
| Parameter | Default | Description |
|-----------|---------|-------------|
| Bucket Volume (V) | `50000` | Fixed tick-volume size of each bucket. Larger values produce smoother, slower-reacting VPIN. |
| Rolling Window (N) | `50` | Number of completed buckets used in the rolling VPIN average. Minimum bars needed before signals are emitted. |

### Execution
| Parameter | Default | Description |
|-----------|---------|-------------|
| Volume Lot Size | `0.1` | Trade size in lots. Converted to units via `Symbol.QuantityToVolumeInUnits`. |

### Risk Management
| Parameter | Default | Description |
|-----------|---------|-------------|
| Stop Loss (Pips) | `30` | Stop loss distance in pips, applied to every market order. |
| Take Profit (Pips) | `60` | Take profit distance in pips, applied to every market order. |

### System
| Parameter | Default | Description |
|-----------|---------|-------------|
| Instance Label | `VPIN_Alpha` | Unique label used to track positions belonging to this bot instance. Allows multiple instances on different symbols/timeframes without collision. |

---

## Execution Logic

```
OnBar (each completed bar)
│
├─ targetIndex = Bars.Count − 2  (last closed bar)
├─ Feed bar into VPIN accumulator → update _currentVPIN, _currentRegime
│
├─ regime == +1 (High Toxicity) AND no open position
│   ├─ bar bullish → ExecuteMarketOrder(Buy)  + UpArrow (lime green)
│   └─ bar bearish → ExecuteMarketOrder(Sell) + DownArrow (crimson)
│
└─ regime == −1 (Low Toxicity) AND position exists
    └─ ClosePosition + "Low Toxicity Exit" text label (yellow)
```

- Only one position per instance label is held at a time.
- A signal is emitted at most once per bar index (`_lastSignaledIndex` guard).
- No action is taken while the imbalance history has fewer than `WindowSize` completed buckets.

---

## Chart Annotations

| Annotation | Condition | Appearance |
|------------|-----------|------------|
| Up arrow | High-toxicity bullish entry | Lime green, 10 pips below bar low |
| Down arrow | High-toxicity bearish entry | Crimson, 10 pips above bar high |
| "Low Toxicity Exit" text | Position closed on regime shift | Yellow, at bar high |

---

## File Structure

```
VPINBot/
├── VPINBot.sln
└── VPINBot/
    ├── VPINBot.cs        # Robot class + VPIN calculation
    └── VPINBot.csproj    # Targets net6.0, references cTrader.Automate
```

---

## Build

```bash
dotnet build
```

Produces `VPINBot.algo` in `bin/Debug/net6.0/`, ready to import into cTrader.

---

## Notes

- **Timeframe independence:** VPIN is volume-synchronized, not time-synchronized. The bot produces consistent signals regardless of the chart timeframe as long as `BucketVolume` is scaled appropriately relative to the instrument's typical daily volume.
- **Warm-up period:** The bot requires at least `WindowSize` completed buckets before emitting any signal. On instruments with thin volume, this may take many bars.
- **Single position model:** The bot manages one directional position per instance. To run simultaneous long/short positions, deploy two instances with different `Instance Label` values.
- **Risk disclaimer:** This bot is provided for educational and research purposes. Past performance does not guarantee future results.
