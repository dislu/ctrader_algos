using System;
using System.Linq;
using cAlgo.API;
using cAlgo.API.Collections;
using cAlgo.API.Indicators;
using cAlgo.API.Internals;

namespace cAlgo.Robots;

[Robot(AccessRights = AccessRights.None, AddIndicators = true)]
public class atr3silver : Robot
{
    [Parameter(DefaultValue = 14, MinValue = 1, MaxValue = 100, Step = 1)]
    public int AtrPeriod { get; set; }

    [Parameter(DefaultValue = 2.0, MinValue = 0.5, MaxValue = 10.0, Step = 0.5)]
    public double AtrMultiplier { get; set; }

    [Parameter(DefaultValue = 0.01, MinValue = 0.001, MaxValue = 1.0, Step = 0.001)]
    public double Volume { get; set; }

    private Bars _bars;
    private AverageTrueRange _atr;
    private bool _gridActive = true;

    protected override void OnStart()
    {
        _bars = MarketData.GetBars(TimeFrame.Daily);
        _atr = Indicators.AverageTrueRange(_bars, AtrPeriod, MovingAverageType.Simple);

        Print("ATR3 Silver Grid Strategy Started");
        Print($"ATR Period: {AtrPeriod}, ATR Multiplier: {AtrMultiplier}");
    }

    protected override void OnTick()
    {
        // Check if any open positions are profitable and close them
        CheckAndClosePositions();

        // If grid is inactive or we have open positions, don't place new orders
        if (!_gridActive || HasOpenPositions())
        {
            return;
        }

        // Place new grid orders
        PlaceGridOrders();
    }

    protected override void OnStop()
    {
        // Close all pending orders
        ClosePendingOrders();
        
        // Close all open positions
        CloseAllPositions();
    }

    /// <summary>
    /// Place two pending stop-limit orders (long and short) at ATR distance from current price
    /// </summary>
    private void PlaceGridOrders()
    {
        double currentPrice = Symbol.Bid;
        double atrValue = _atr.Result.LastValue;
        double distance = atrValue * AtrMultiplier;

        // Long order: below current price
        double longStopPrice = currentPrice - distance;

        // Short order: above current price
        double shortStopPrice = currentPrice + distance;

        double normalizedVolume = Symbol.NormalizeVolumeInUnits(Volume);

        // Place long pending stop order
        var longOrder = PlaceStopOrder(TradeType.Buy, Symbol.Name, normalizedVolume, longStopPrice, "ATR3_Long");

        // Place short pending stop order
        var shortOrder = PlaceStopOrder(TradeType.Sell, Symbol.Name, normalizedVolume, shortStopPrice, "ATR3_Short");

        if (longOrder.IsSuccessful && shortOrder.IsSuccessful)
        {
            Print($"Grid placed: Long at {longStopPrice:F5}, Short at {shortStopPrice:F5}, Distance: {distance:F5}");
        }
        else
        {
            Print("Failed to place grid orders");
        }
    }

    /// <summary>
    /// Check all open positions and close them if net profit > 0
    /// </summary>
    private void CheckAndClosePositions()
    {
        var openPositions = Positions.Where(p => p.NetProfit > 0).ToList();

        foreach (var position in openPositions)
        {
            ClosePosition(position);
            Print($"Position closed with profit: {position.NetProfit}");
        }

        // If we closed positions, reset the grid
        if (openPositions.Count > 0)
        {
            ResetGrid();
        }
    }

    /// <summary>
    /// Check if there are any open positions
    /// </summary>
    private bool HasOpenPositions()
    {
        return Positions.Count > 0;
    }

    /// <summary>
    /// Close all pending orders
    /// </summary>
    private void ClosePendingOrders()
    {
        var pendingOrders = PendingOrders.Where(o => o.Label.Contains("ATR3")).ToList();

        foreach (var order in pendingOrders)
        {
            CancelPendingOrder(order);
        }

        if (pendingOrders.Count > 0)
        {
            Print($"Closed {pendingOrders.Count} pending orders");
        }
    }

    /// <summary>
    /// Close all open positions
    /// </summary>
    private void CloseAllPositions()
    {
        foreach (var position in Positions)
        {
            ClosePosition(position);
        }
    }

    /// <summary>
    /// Reset the grid by closing all pending orders
    /// </summary>
    private void ResetGrid()
    {
        ClosePendingOrders();
        _gridActive = true;
        Print("Grid reset - ready for new orders");
    }
}