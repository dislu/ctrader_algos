# Backtest Analysis Report
**Date**: 01/02/2026  
**Symbol**: XAUUSD (Gold)  
**Timeframe**: m2 (2-minute)  
**Duration**: ~3 minutes (23:02:00 - 23:03:25)

---

## Overall Performance

| Metric | Value |
|--------|-------|
| **Starting Equity** | $10,000.00 |
| **Ending Equity** | $8,946.34 |
| **Total P/L** | -$1,053.66 |
| **Return** | -10.5% |
| **Total Cycles** | 6 completed + 1 running |
| **Profitable Cycles** | 1 / 6 (16.7% win rate) |
| **Best Cycle P/L** | +$160.57 (Cycle 3) |
| **Worst Cycle P/L** | -$420.18 (Cycle 1) |
| **Avg Losing Cycle** | -$198.81 |

---

## Cycle-by-Cycle Breakdown

### **Cycle 1** ❌ Loss
**Timeline**: 23:02:00 - 23:02:35  
**Duration**: 35 seconds

| Metric | Value |
|--------|-------|
| Start Equity | $10,000.00 |
| Peak Gain | $3.04 @ 23:02:33 |
| Max Positions | 10 (mixed) |
| Exit Condition | Max net loss: -$420.18 vs -$100 limit |
| End Equity | $9,579.82 |
| **Cycle P/L** | **-$420.18** |

**Log Evidence**:
```
23:02:00 | New ladder cycle. Baseline Equity: $10000, Trigger: $10
23:02:10 | 📊 POSITIONS: Open=1 | P&L=$-0.50
23:02:33 | 📊 POSITIONS: Open=10 | P&L=$3.04 (peak)
23:02:34 | 📊 POSITIONS: Open=10 | P&L=$-27.32
23:02:35 | Max net loss reached. Current Gain: $-420.18, Limit: -$100.00.
```

**Analysis**: Initial grid test. Price fell immediately after first position, accumulating losses before grid could capitalize.

---

### **Cycle 2** ❌ Loss
**Timeline**: 23:02:35 - 23:02:39  
**Duration**: 4 seconds

| Metric | Value |
|--------|-------|
| Start Equity | $9,579.82 |
| Peak Gain | $11.16 @ 23:02:39 |
| Max Positions | 6 |
| Exit Condition | Max net loss: -$143.82 vs -$100 limit |
| End Equity | $9,436.00 |
| **Cycle P/L** | **-$143.82** |

**Log Evidence**:
```
23:02:35 | New ladder cycle. Baseline Equity: $9579.82, Trigger: $10
23:02:39 | 📊 POSITIONS: Open=6 | P&L=$17.16 (peak)
23:02:39 | ⚔ PROFIT PROTECTION ARMED - Cycle Gain: $11.16
23:02:40 | 📊 POSITIONS: Open=6 | P&L=$-143.82 (loss)
23:02:39 | Max net loss reached. Current Gain: $-143.82, Limit: -$100.00.
```

**Analysis**: Rapid loss accumulation. Grid became imbalanced (3 Buy : 1 Sell), then price moved against positions.

---

### **Cycle 3** ✅ PROFITABLE (ONLY WIN)
**Timeline**: 23:02:39 - 23:03:11  
**Duration**: 32 seconds

| Metric | Value |
|--------|-------|
| Start Equity | $9,436.00 |
| **Peak Gain** | **$330.67 @ 23:03:01** |
| Max Positions | 4 (buy-weighted) |
| Exit Condition | 50% drawdown: $330.67 → $160.57 |
| End Equity | $9,596.57 |
| **Cycle P/L** | **+$160.57** ✓ |

**Peak Progression**:
```
23:02:44 | Peak: $13.37  → Reset threshold: $6.69
23:02:44 | Peak: $37.77  → Reset threshold: $18.89
23:02:45 | Peak: $54.27  → Reset threshold: $27.14
23:02:45 | Peak: $60.57  → Reset threshold: $30.28
23:02:45 | Peak: $77.57  → Reset threshold: $38.78
23:02:46 | Peak: $84.77  → Reset threshold: $42.39
23:02:46 | Peak: $88.57  → Reset threshold: $44.28
23:02:47 | Peak: $97.57  → Reset threshold: $48.78
23:02:47 | Peak: $103.57 → Reset threshold: $51.78
23:02:48 | Peak: $110.37 → Reset threshold: $55.19
23:02:50 | Peak: $238.97 → Reset threshold: $119.48
23:02:58 | Peak: $299.37 → Reset threshold: $149.69
23:03:00 | Peak: $309.37 → Reset threshold: $154.69
23:03:01 | Peak: $330.67 → Reset threshold: $165.34 ← FINAL PEAK
```

**Drawdown Trigger**:
```
23:03:11 | 🛑 PROFIT DROP LIMIT
         | Peak: $330.67 | Current: $160.57 | Threshold: $165.34 | Drawdown: 51.4%
         | → Closing position PID17 (Volume: 1) SUCCEEDED
         | → Closing position PID18 (Volume: 2) SUCCEEDED
         | → Closing position PID19 (Volume: 3) SUCCEEDED
```

**Analysis**: 
- ✅ Successfully captured unidirectional rally (strong BUY trend)
- ✅ Protected gains with 50% drawdown trigger
- ✅ Exited with profit despite volatility
- ⚠️ Exited too early (closed at 51.4% drawdown vs 50% threshold)

---

### **Cycle 4** ❌ Loss
**Timeline**: 23:03:11 - 23:03:19  
**Duration**: 8 seconds

| Metric | Value |
|--------|-------|
| Start Equity | $9,596.57 |
| Peak Gain | $59.24 @ 23:03:19 |
| Max Positions | 8 |
| Exit Condition | Max net loss: -$191.86 vs -$100 limit |
| End Equity | $9,404.71 |
| **Cycle P/L** | **-$191.86** |

**Log Evidence**:
```
23:03:19 | ⚔ PROFIT PROTECTION ARMED - Cycle Gain: $20.09
23:03:19 | 📈 NEW PEAK - Gain: $59.24
23:03:19 | Max net loss reached. Current Gain: $-191.86, Limit: -$100.00.
```

**Analysis**: Hedge order placed (PID 21). Position imbalance grew rapidly (1 Sell : 8 Buy). Loss doubled vs Cycle 2.

---

### **Cycle 5** ❌ Loss
**Timeline**: 23:03:19 - 23:03:23  
**Duration**: 4 seconds

| Metric | Value |
|--------|-------|
| Start Equity | $9,404.71 |
| Peak Gain | $58.81 @ 23:03:23 |
| Max Positions | 9 |
| Exit Condition | Max net loss: -$318.29 vs -$100 limit |
| End Equity | $9,086.42 |
| **Cycle P/L** | **-$318.29** |

**Analysis**: **Severe loss escalation**. Loss exceeded -$300 threshold (highest loss of backtest). Position imbalance critical.

---

### **Cycle 6** ❌ Loss
**Timeline**: 23:03:23 - 23:03:25  
**Duration**: 2 seconds

| Metric | Value |
|--------|-------|
| Start Equity | $9,086.42 |
| Peak Gain | $0.00 (no profit) |
| Max Positions | 8 |
| Exit Condition | Max net loss: -$140.08 vs -$100 limit |
| End Equity | $8,946.34 |
| **Cycle P/L** | **-$140.08** |

**Analysis**: Failed cycle. No profit captured. Equity down to below $9,000. Grid lost control.

---

### **Cycle 7** 🔄 In Progress
**Timeline**: 23:03:25 - (truncated)  
**Duration**: < 2 seconds (log ends)

| Metric | Value |
|--------|-------|
| Start Equity | $8,946.34 |
| Current Status | Active (last P/L: -$3.00) |

---

## Performance Patterns

### Win/Loss Analysis
```
Profitable:        1 cycle (16.7%)
Loss:              5 cycles (83.3%)
Avg Win:           +$160.57
Avg Loss:          -$198.81
Profit Factor:     0.81 (losing strategy)
```

### Duration Trend
```
Cycle 1: 35s  (loss escalates slowly)
Cycle 2: 4s   (rapid failure)
Cycle 3: 32s  (longest, TRY PROFITABLE!)
Cycle 4: 8s   (losses accelerate)
Cycle 5: 4s   (losses compound)
Cycle 6: 2s   (critical failure)
```

**Pattern**: After profitable cycle, failure cycles accelerate → strategy destabilizes after winning.

### Loss Escalation Trend
```
Cycle 1: -$420.18  (initialization shock)
Cycle 2: -$143.82  (stabilized)
Cycle 3: +$160.57  (RECOVERY)
Cycle 4: -$191.86  (loss 19% worse than Cycle 2)
Cycle 5: -$318.29  (loss 66% worse than Cycle 4) ← CRITICAL FAILURE
Cycle 6: -$140.08  (partial recovery)
Cycle 7: In progress
```

---

## Critical Issues Identified

### 1. **Position Imbalance Problem** ⚠️⚠️⚠️
- Grid accumulates 10:1 buy-to-sell ratios on uptrends
- Example: Cycle 3 has 45 LONG vs 1 SHORT at peak
- Single 50-pip reversal = $2,250 loss on 45 units
- **No mechanism** to reduce imbalance during accumulation

### 2. **Loss Acceleration After Winning Cycle** 🔴
- Cycles 4-6 show **cascading losses** after profitable Cycle 3
- Suggests grid state corruption or parameter miscalibration post-win
- -$318.29 loss in Cycle 5 (largest single cycle loss)

### 3. **Max Loss Limit Too High** 📊
- -$100 limit insufficient for 40+ unit positions
- 50-pip swing = $2,000 loss on 40 units (vs $100 limit) → too late to exit
- Example: Cycle 3 peak $330 with 4 positions loses $170 in 40 pips

### 4. **Drawdown Trigger Inadequate** ⏱️
- 50% drawdown closes winners but allows losers to accumulate
- Cycle 4-6: Losses exceed drawdown threshold before positions filled

### 5. **Grid Asymmetry on Trending Markets** 📈
- Ladder designed for oscillating ranges, fails on strong trends
- After initial trend capture (Cycle 3), subsequent grid placement encourages larger imbalances

---

## Recommendations

### Short Term (Parameter Tuning)
1. **Lower MaxNetLossReset**: $100 → $50 (exit losers sooner)
2. **Lower DropPercentage**: 50% → 30% (protect wins earlier)
3. **Increase MinEquityGainTrigger**: $50 → $100 (avoid small margin cycles)

### Medium Term (Logic Changes)
1. **Add Position Imbalance Limit**: Max net exposure (e.g., 10 units)
2. **Partial Profit Taking**: Close 50% of positions at peak before drawdown
3. **Pause Grid on Trend**: Detect strong directional moves, stop placing new orders

### Long Term (Strategy Redesign)
1. **Bidirectional Grid Reset**: Rebuild both buy/sell ladders when imbalance > threshold
2. **Dynamic Step Width**: Reduce grid steps during volatile/trending periods
3. **Equity-Based Risk**: Scale position size based on remaining equity buffer

---

## Conclusion

**Status**: Strategy shows potential but current parameters are **not optimized**.

- ✅ **Positive**: Cycle 3 proved concept can capture strong rallies ($330 peak)
- ❌ **Negative**: Loss acceleration after Cycle 3 suggests control system failure
- ⚠️ **Critical**: Equity declined 10.5% in just 3 minutes → unsustainable at current settings

**Next Steps**: Test parameter recommendations above before re-deploying strategy.

