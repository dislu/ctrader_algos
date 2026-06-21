# Ladder Strategy Upgrade

## Overview

This robot (`SilverDynamicProtector`) runs a breakout ladder with cycle-level equity management.

Source: `ladder-strategy-upgrade/ladder-strategy-upgrade.cs`

Core ideas:

- Place buy stops above price and sell stops below price.
- Increase volume by ladder level.
- Track cycle equity gain versus a cycle baseline.
- Apply protective drop-reset logic after arming profit protection.

## Current Behavior Summary

1. On each cycle reset, the bot closes its labeled positions/orders, recalculates step width and trigger, and places a fresh ladder.
2. Step width is symbol-fixed:
  - `XAUUSD`: `1.5`
  - `XAGUSD`: `0.20`
  - Any other symbol: defaults to `0.20`
3. Profit protection arms when cycle gain reaches the trigger.
4. Once armed, broker-side protective stops are applied across all open positions in the basket, including positions currently in loss.
5. While protection is armed, stop-loss levels are re-evaluated on every tick and only tightened (never loosened).
6. If gain drops to reset threshold, the bot immediately rebuilds the ladder.

## Parameters

### Width / Ladder Shape

Symbol-fixed width rules:

- `XAUUSD`: `1.5` price units
- `XAGUSD`: `0.20` price units
- Other symbols: `0.20` price units (fallback)

The bot converts these prices to pips internally using `width / PipSize`.

`Max Orders per Side`

- Default: `10`
- Number of buy-stop and sell-stop levels each cycle.

### Cycle Profit Control

`Manual Close All + Reset`

- Default: `false`
- cTrader-visible manual action toggle.
- When switched from `false` to `true`, the bot closes all labeled open positions/orders and rebuilds the ladder.
- To trigger again, toggle back to `false`, then to `true`.

`Profit Drop % (to Reset)`

- Default: `50`
- Determines giveback from peak cycle gain.

`Enable Max Net Loss Reset`

- Default: `true`
- Enables/disables hard-loss cycle reset.

`Max Net Loss Reset ($)`

- Default: `300`
- Used when `Enable Max Net Loss Reset = true`.
- If cycle equity gain drops to `<= -Max Net Loss Reset`, the bot immediately rebuilds the ladder.

`Min Equity Gain Trigger ($)`

- Default: `50`
- Fixed trigger to arm protection.

### Pending Order Handling After Protection Arms

`Protection Pending Mode`

- `OppositeOnly` (default)
- `CancelAll`
- `KeepAll`

### Logging

`Log Verbosity`

- `Quiet`
- `Cycle` (default)
- `Detailed`

`Enable Enhanced Logging`

- Default: `false`
- When enabled, logs additional details for:
  - Position snapshots: all open positions with current P&L, entry/exit prices, SL levels, hedge status
  - Level hedge trigger checks: detailed trigger distance calculations per level
  - Stop-loss calculations: lock ratio, SL price changes, tightening details
  - Cycle transitions: protection arm/disarm with equity details
  - Drawdown tracking: running drawdown % and recovery checks

### Per-Position Stop Loss (NEW)

`Enable Per-Position SL`

- Default: `true`
- When enabled, applies individual SL logic per position instead of cycle-wide SL logic
- **Winning positions** (P&L > 0): SL locks 50% of profit (prevents gains from reversing)
- **Losing positions** (P&L < 0): SL allows 1.5x the loss distance (provides recovery time)

**Example:**
```
Position 1: Entry=100, Current=110, P&L=+10  → SL at 105 (locks +5 profit)
Position 2: Entry=100, Current=95,  P&L=-5   → SL at 92.5 (allows -7.5, recovery buffer)
Position 3: Entry=100, Current=112, P&L=+12  → SL at 106 (locks +6 profit)
```

Benefits:
- Winners automatically exit at breakeven (50% profit locked)
- Losers get extra time to recover before hit
- Eliminates cascading losses when positions reverse

`Per-Position SL Lock % (Profit)`

- Default: `50%`
- Controls percentage of profit to lock on winning positions
- Range: 10% to 90%, step: 5%
- Losing positions automatically get 1.5x this value as recovery buffer

### Cycle Timeout Mechanism (Profit-Based)

The cycle automatically resets based on **P/L drawdown from peak**, not elapsed time.

**How it works:**
1. During a cycle, the bot tracks the **peak equity gain** (`_maxCycleEquityGain`)
2. Once peak is reached, if P/L drops to **50% of that peak**, the cycle auto-resets
3. This is controlled by the `Profit Drop % (to Reset)` parameter (default: 50%)

**Example:**
```
Peak gain reached: +$100
Reset threshold: 50% of $100 = $50
If P/L drops to +$50 or lower: cycle resets automatically
```

**Behavior:**
- Prevents cascading losses on reversal from peak
- Locks in profit at the last moment before momentum fades
- Works intelligently: small peaks trigger faster resets, large peaks are given more room
- No artificial time limits—driven purely by market behavior

**Symbol-specific guidance:**
- M2 timeframe: Peak drops occur quickly (60-120 seconds typical)
- H1 timeframe: Peak drops occur slowly (1800-3600 seconds typical)
- Set `Profit Drop % (to Reset)` based on your cycle's typical volatility

## Level Hedge

`Enable Level Hedge`

- Default: `true`
- When a position at level N exists and price reaches the **opposite-side stop price** for that same level, the bot places a LIMIT order in the opposite direction at the open position's entry price with the same volume.

Behavior detail:
- **Long at level N, price falls to sell-level N:** places a SELL LIMIT at the long's entry price.
- **Short at level N, price rises to buy-level N:** places a BUY LIMIT at the short's entry price.
- Each position is hedged at most once per cycle.
- The hedge order fills if price returns to the original entry → effectively a breakeven exit.
- Hedge orders use the same bot label (`XAG_Dynamic_Grid`) so they are cancelled on any cycle reset.

## Ladder Construction

For each level `i = 1..MaxOrders`:

- Buy stop at `Ask + i * effectiveStepPips * PipSize`
- Sell stop at `Bid - i * effectiveStepPips * PipSize`
- Volume at `NormalizeVolumeInUnits(VolumeInUnitsMin * i)`

## Spacing Guide

For a ladder with per-level volumes `v1, v2, ..., vn`, the net-at-level-`n` condition is:

- `d > S * max((sum(v1..vn)) / (sum((n-k) * vk)))` evaluated over all `n >= 2`

Where:

- `d` = spacing between levels in price units
- `S` = spread in price units
- `vk` = volume at level `k`

In practice, the tightest constraint is usually `Level 2`, so the most important design rule is:

- `d > S * (v1 + v2) / v1`

### Ladder Comparisons

Assuming `XAUUSD` spread is about `0.50` price units:

| Ladder Volumes | Limiting Condition | Minimum Theoretical Spacing | Practical Safer Spacing |
|---|---|---:|---:|
| `1,2,3,4,5,6,7,8,9,10` | `d > 3S` | `1.50` | `1.60-1.80` |
| `1,1,1,1,1,1,1,1,1,1` | `d > 2S` | `1.00` | `1.10-1.25` |
| `1,1,2,2,3,3,4,4,5,5` | `d > 2S` | `1.00` | `1.20-1.40` |
| `1,1,1,1,2,2,3,3,5,5,8,8,13,13,21,21` | `d > 2S` | `1.00` | `1.10-1.25` |

### Recommended Interpretation

- The current ladder `1,2,3,...` needs the widest spacing because `v2` is large relative to `v1`.
- Pair-style growth such as `1,1,2,2,3,3,4,4,5,5` is a good compromise: tighter safe spacing than `1,2,3,...`, but still scales exposure gradually.
- The custom Fibonacci-pair ladder `1,1,1,1,2,2,3,3,5,5,8,8,13,13,21,21` also satisfies the all-level condition with `d > 2S`, because the `Level 2` constraint remains the worst case.
- If you want the smallest safe spacing, keep the first two levels equal.

### Practical Recommendation For XAUUSD

- If using `1,2,3,4,...`: keep spacing around `1.60` or wider.
- If using paired ladders like `1,1,2,2,3,3,4,4,5,5`: spacing around `1.20-1.40` is usually safer.
- If using `1,1,1,1,2,2,3,3,5,5,8,8,13,13,21,21`: start testing around `1.10-1.25`.
- If spread widens materially, recalculate using `d > multiplier * S` rather than fixed XAU values.

## Reset and Exit Logic

### Immediate Drop Reset (active after protection is armed)

When `currentCycleGain <= resetThreshold`:

- Log threshold hit
- Immediately call `ResetAndPlaceGrid()`

This is an immediate rebuild, not just stop-loss tightening.

While protection is active, the bot maintains broker-side stop losses for all open positions and continuously tightens them as the lock ratio improves.

### Max Net Loss Reset

When `Enable Max Net Loss Reset = true` and `currentCycleGain <= -MaxNetLossReset`:

- Log hard-loss threshold hit
- Immediately call `ResetAndPlaceGrid()`

## Status Panel

The chart panel shows:

- Mode (fixed trigger)
- Step width (pips)
- Protection state
- Baseline gain metrics and thresholds
- Open positions and pending count

## Notes

- Bot label scope: `XAG_Dynamic_Grid`
- `OppositeOnly` pending mode can create one-sided exposure in trends.
- No external strategy-level risk cap is included beyond configured cycle exits.

## Custom Reset Method

The robot now includes a helper method you can call from custom logic:

- `CloseAllPositionsAndResetGrid(string reason = "Manual reset requested")`

Behavior:

- Closes all bot-managed open positions/orders via the existing reset routine.
- Resets cycle state (baseline, peak, protection state).
- Places a fresh ladder immediately.

In addition, cTrader parameter UI now exposes this action via `Manual Close All + Reset`.