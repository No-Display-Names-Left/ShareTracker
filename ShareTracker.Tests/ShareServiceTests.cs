using System;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ShareTracker.Logic;
using ShareTracker.Data;
using Xunit;
using System.Threading.Tasks;

namespace ShareTracker.Tests;

public class ShareServiceTests
{
    private Repository CreateRepo()
    {
        var cs = "Data Source=:memory:";
        var logger = NullLogger<Repository>.Instance;
        var repo = new Repository(cs, logger);
        repo.Initialize();
        return repo;
    }

    [Fact]
    public async Task BasicBuySellFifo_LotOrderingIsFIFO()
    {
        using var repo = CreateRepo();
        var serviceLogger = NullLogger<ShareService>.Instance;
        var svc = new ShareService(repo, serviceLogger);

        // BUY 100 BHP @ $40 on 2025-07-10
        await svc.BuyAsync("BHP", new DateTime(2025,7,10), 100, 40m);
        // BUY 50 BHP @ $42 on 2025-09-01
        await svc.BuyAsync("BHP", new DateTime(2025,9,1), 50, 42m);

        var assetId = repo.GetAssetIdByTicker("BHP")!.Value;
        var openBefore = repo.GetOpenLots(assetId);
        Assert.Equal(2, openBefore.Count);
        var lot1 = openBefore[0];
        var lot2 = openBefore[1];

        // SELL 120 BHP
        var sellId = await svc.SellAsync("BHP", new DateTime(2026,2,15), 120, 45m);

        var allocs = repo.GetAllocationsForSellTxn(sellId);
        // allocations should reference lot1 then lot2
        Assert.Equal(lot1.Id, allocs[0].LotId);
        Assert.Equal(lot2.Id, allocs[1].LotId);
        Assert.Equal(100, allocs[0].QtyUsed);
        Assert.Equal(20, allocs[1].QtyUsed);
    }

    [Fact]
    public async Task PnlCalculations_BasicRealizedUnrealized()
    {
        using var repo = CreateRepo();
        var serviceLogger = NullLogger<ShareService>.Instance;
        var svc = new ShareService(repo, serviceLogger);

        // Buy 100 @ 10
        await svc.BuyAsync("ABC", new DateTime(2025,1,1), 100, 10m, 2m);
        // Sell 50 @ 15
        await svc.SellAsync("ABC", new DateTime(2025,6,1), 50, 15m, 1m);

        var realized = svc.GetRealizedPnlForTicker("ABC");
        // Realized should be approx (15 - 10 - allocation of brokerage) * 50
        Assert.True(realized > 0);

        var summary = svc.GetRealizedPnlSummary("ABC");
        // gross should be greater or equal post-discount
        Assert.True(summary.Gross >= summary.PostDiscount);

        var unrealized = svc.GetUnrealizedPnlForTicker("ABC");
        Assert.True(unrealized >= 0);
    }

    [Fact]
    public async Task BasicBuySellFifo_AllocationsAndRemainingLot()
    {
        using var repo = CreateRepo();
        var serviceLogger = NullLogger<ShareService>.Instance;
        var svc = new ShareService(repo, serviceLogger);

        // BUY 100 BHP @ $40 on 2025-07-10
        await svc.BuyAsync("BHP", new DateTime(2025,7,10), 100, 40m);
        // BUY 50 BHP @ $42 on 2025-09-01
        await svc.BuyAsync("BHP", new DateTime(2025,9,1), 50, 42m);
        // SELL 120 BHP @ $45 on 2026-02-15
        var sellId = await svc.SellAsync("BHP", new DateTime(2026,2,15), 120, 45m);

        // allocations: 100 from lot1 + 20 from lot2
        var allocs = repo.GetAllocationsForSellTxn(sellId);
        Assert.Equal(2, allocs.Count);
        Assert.Equal(100, allocs[0].QtyUsed);
        Assert.Equal(20, allocs[1].QtyUsed);

        // remaining lot2 qty_open = 30
        var assetId = repo.GetAssetIdByTicker("BHP")!;
        var openLots = repo.GetOpenLots((int)assetId);
        // there should be one open lot (lot2) with qtyopen 30
        Assert.Single(openLots);
        Assert.Equal(30, openLots[0].QtyOpen);
    }

    [Fact]
    public async Task OversellGuard_ThrowsOnInsufficientQuantity()
    {
        using var repo = CreateRepo();
        var serviceLogger = NullLogger<ShareService>.Instance;
        var svc = new ShareService(repo, serviceLogger);

        // BUY 30 BHP
        await svc.BuyAsync("BHP", DateTime.Today, 30, 10m);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(async() => await svc.SellAsync("BHP", DateTime.Today, 50, 12m));
        Assert.Contains("Insufficient quantity to sell under FIFO", ex.Message);
    }

    [Fact]
    public async Task CsvExportRange_ReturnsTradesWithinFiscalYear()
    {
        using var repo = CreateRepo();
        var serviceLogger = NullLogger<ShareService>.Instance;
        var svc = new ShareService(repo, serviceLogger);

        // trades across FY boundaries
        await svc.BuyAsync("BHP", new DateTime(2025,6,30), 10, 10m);
        await svc.BuyAsync("BHP", new DateTime(2025,7,1), 20, 10m);
        await svc.BuyAsync("BHP", new DateTime(2026,6,30), 30, 10m);
        await svc.BuyAsync("BHP", new DateTime(2026,7,1), 40, 10m);

        var from = new DateTime(2025,7,1);
        var to = new DateTime(2026,6,30);
        var trades = repo.GetTradesInRange(from, to);
        Assert.Equal(2, trades.Count);
        Assert.All(trades, t => Assert.InRange(t.TradeDate, from, to));
    }
}
