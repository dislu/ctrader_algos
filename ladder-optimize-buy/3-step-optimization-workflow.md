# 3-Step Optimization Workflow for SilverBurstProtectorV3Email

To avoid over-fitting (where the bot works perfectly on past data but fails in the future), follow this structured optimization sequence:

---

## 1. The Regime Pass (Genetic Algorithm)
- **Parameters to Optimize:**
  - `MarkovLookback`
  - `PersistenceThreshold`
- **Static Values:**
  - `AtrMultiplier = 1.5`
  - `MaxOrders = 10`
- **Goal:**
  - Find the settings that most accurately ignore "choppy" sideways markets for Silver.

---

## 2. The Spacing Pass
- **Parameters to Optimize:**
  - `AtrMultiplier`
  - `MaxOrders`
- **Static Values:**
  - Use the best `MarkovLookback` and `PersistenceThreshold` found in Step 1.
- **Goal:**
  - Find the "Goldilocks" zone where the grid is wide enough to survive a pullback but tight enough to reach your profit targets.

---

## 3. The Exit Pass
- **Parameters to Optimize:**
  - `TrailingStart`
  - `TrailingDistance`
- **Static Values:**
  - Use the best values from Steps 1 and 2 for all other parameters.
- **Goal:**
  - Maximize the Profit Factor and Sharpe Ratio.
  - Look for the highest "Average Trade" value rather than just the highest Total Profit.

---

**Tip:**
- Always validate your optimized settings on out-of-sample data to ensure robustness and avoid overfitting.
- Document each optimization run and keep track of parameter sets and results for future reference.
