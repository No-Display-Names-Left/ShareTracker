using System;
using System.Collections.Generic;
using Microsoft.Extensions.Logging;
using ShareTracker.Data;

namespace ShareTracker.Logic;

public class ShareService
{
    private readonly Repository _repository;
    private readonly ILogger<ShareService> _logger;

    public ShareService(Repository repository, ILogger<ShareService> logger)
    {
        _repository = repository;
        _logger = logger;
    }

    public void EnsureDatabase()
    {
        _repository.Initialize();
    }

    // Buy: create trade then create lot
    public int Buy(string ticker, DateTime date, int quantity, decimal priceAud, decimal brokerageAud = 29.95m)
    {
        var assetId = _repository.GetAssetIdByTicker(ticker) ?? _repository.CreateAsset(ticker, null);
        var tradeId = _repository.CreateTrade(assetId, "BUY", date, quantity, priceAud, brokerageAud);
        var lotId = _repository.CreateLot(assetId, tradeId, date, quantity);
        return tradeId;
    }

    // Sell: create trade, then allocate FIFO from lots. Throws InvalidOperationException on oversell.
    public int Sell(string ticker, DateTime date, int quantity, decimal priceAud, decimal brokerageAud = 29.95m)
    {
        var assetId = _repository.GetAssetIdByTicker(ticker) ?? throw new InvalidOperationException("Unknown asset");
        var available = _repository.GetAvailableQuantity(assetId);
        if (quantity > available)
            throw new InvalidOperationException($"Insufficient quantity to sell under FIFO (available: {available}).");

        // perform sell inside a DB transaction
        try
        {
            _repository.BeginTransaction();
            var sellTxnId = _repository.CreateTrade(assetId, "SELL", date, quantity, priceAud, brokerageAud);

            var remaining = quantity;
            var lots = _repository.GetOpenLots(assetId);
            foreach (var lot in lots)
            {
                if (remaining <= 0) break;
                var take = Math.Min(remaining, lot.QtyOpen);
                _repository.CreateAllocation(sellTxnId, lot.Id, take);
                _repository.UpdateLotQtyOpen(lot.Id, lot.QtyOpen - take);
                remaining -= take;
            }

            _repository.CommitTransaction();
            return sellTxnId;
        }
        catch
        {
            _repository.RollbackTransaction();
            throw;
        }
    }

    public List<(TradeDto trade, string ticker)> GetTradesWithTickerInRange(DateTime from, DateTime to)
    {
        return _repository.GetTradesWithTickerInRange(from, to);
    }

    public List<ShareTracker.Data.PortfolioRow> GetPortfolioSummary()
    {
        return _repository.GetPortfolioSummary();
    }

    public List<ShareTracker.Data.LotDetailDto> GetLotDetailsByTicker(string ticker)
    {
        return _repository.GetLotDetailsByTicker(ticker);
    }

    public decimal GetRealizedPnlForTicker(string ticker)
    {
        return _repository.GetRealizedPnlForTicker(ticker);
    }

    public decimal GetUnrealizedPnlForTicker(string ticker)
    {
        return _repository.GetUnrealizedPnlForTicker(ticker);
    }

    public List<ShareTracker.Data.AllocationAuditDto> GetAllocationsAudit(string? ticker = null, int? sellTxnId = null)
    {
        return _repository.GetAllocationsAudit(ticker, sellTxnId);
    }

    public record PnlSummary(decimal Gross, decimal PostDiscount);

    // Returns total realized PnL gross and after CGT discount (50% for holdings > 365 days)
    public PnlSummary GetRealizedPnlSummary(string ticker)
    {
        var allocs = _repository.GetAllocationsAudit(ticker);
        decimal gross = 0m;
        decimal post = 0m;
        foreach (var a in allocs)
        {
            gross += a.RealizedPnl;
            if (a.HoldingDays > 365)
                post += a.RealizedPnl * 0.5m;
            else
                post += a.RealizedPnl;
        }
        return new PnlSummary(gross, post);
    }

    public List<ShareTracker.Data.AllocationDto> GetAllocationsForSellTxn(int sellTxnId)
    {
        return _repository.GetAllocationsForSellTxn(sellTxnId);
    }

    public void DeleteTrade(int tradeId)
    {
        _repository.DeleteTradeAndRevertAllocations(tradeId);
    }

}
