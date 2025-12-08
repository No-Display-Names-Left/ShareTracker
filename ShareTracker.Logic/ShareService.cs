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
        _logger.LogInformation("ShareService initialized");
    }

    public void EnsureDatabase()
    {
        _logger.LogInformation("Ensuring database is initialized");
        try
        {
            _repository.Initialize();
            _logger.LogInformation("Database ensured successfully");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to ensure database");
            throw;
        }
    }

    // Buy: create trade then create lot
    public int Buy(string ticker, DateTime date, int quantity, decimal priceAud, decimal brokerageAud = 0)
    {
        _logger.LogInformation("Processing BUY: Ticker={Ticker}, Date={Date}, Quantity={Quantity}, Price={Price}, Brokerage={Brokerage}", 
            ticker, date, quantity, priceAud, brokerageAud);
        try
        {
            var assetId = _repository.GetAssetIdByTicker(ticker) ?? _repository.CreateAsset(ticker, null);
            var tradeId = _repository.CreateTrade(assetId, "BUY", date, quantity, priceAud, brokerageAud);
            var lotId = _repository.CreateLot(assetId, tradeId, date, quantity);
            _logger.LogInformation("BUY completed successfully: TradeId={TradeId}, LotId={LotId}, Ticker={Ticker}", 
                tradeId, lotId, ticker);
            return tradeId;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to process BUY: Ticker={Ticker}, Quantity={Quantity}", ticker, quantity);
            throw;
        }
    }

    // Sell: create trade, then allocate FIFO from lots. Throws InvalidOperationException on oversell.
    public int Sell(string ticker, DateTime date, int quantity, decimal priceAud, decimal brokerageAud = 0)
    {
        _logger.LogInformation("Processing SELL: Ticker={Ticker}, Date={Date}, Quantity={Quantity}, Price={Price}, Brokerage={Brokerage}", 
            ticker, date, quantity, priceAud, brokerageAud);
        try
        {
            var assetId = _repository.GetAssetIdByTicker(ticker);
            if (assetId == null)
            {
                _logger.LogWarning("Attempted to sell unknown asset: Ticker={Ticker}", ticker);
                throw new InvalidOperationException("Unknown asset");
            }
            
            var available = _repository.GetAvailableQuantity(assetId.Value);
            if (quantity > available)
            {
                _logger.LogWarning("Insufficient quantity to sell: Ticker={Ticker}, Requested={Requested}, Available={Available}", 
                    ticker, quantity, available);
                throw new InvalidOperationException($"Insufficient quantity to sell under FIFO (available: {available}).");
            }

            // perform sell inside a DB transaction
            try
            {
                _repository.BeginTransaction();
                var sellTxnId = _repository.CreateTrade(assetId.Value, "SELL", date, quantity, priceAud, brokerageAud);

                var remaining = quantity;
                var lots = _repository.GetOpenLots(assetId.Value);
                _logger.LogDebug("Allocating {Quantity} shares from {LotCount} open lots using FIFO", quantity, lots.Count);
                
                foreach (var lot in lots)
                {
                    if (remaining <= 0) break;
                    var take = Math.Min(remaining, lot.QtyOpen);
                    _repository.CreateAllocation(sellTxnId, lot.Id, take);
                    _repository.UpdateLotQtyOpen(lot.Id, lot.QtyOpen - take);
                    _logger.LogDebug("Allocated {Quantity} shares from LotId={LotId}, Remaining={Remaining}", 
                        take, lot.Id, lot.QtyOpen - take);
                    remaining -= take;
                }

                _repository.CommitTransaction();
                _logger.LogInformation("SELL completed successfully: TradeId={TradeId}, Ticker={Ticker}, Quantity={Quantity}", 
                    sellTxnId, ticker, quantity);
                return sellTxnId;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error during SELL transaction, rolling back: Ticker={Ticker}", ticker);
                _repository.RollbackTransaction();
                throw;
            }
        }
        catch (Exception ex) when (ex is not InvalidOperationException)
        {
            _logger.LogError(ex, "Failed to process SELL: Ticker={Ticker}, Quantity={Quantity}", ticker, quantity);
            throw;
        }
    }

    public List<(TradeDto trade, string ticker)> GetTradesWithTickerInRange(DateTime from, DateTime to)
    {
        _logger.LogDebug("Getting trades with ticker in range: From={From}, To={To}", from, to);
        try
        {
            var result = _repository.GetTradesWithTickerInRange(from, to);
            _logger.LogDebug("Retrieved {Count} trades", result.Count);
            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get trades in range: From={From}, To={To}", from, to);
            throw;
        }
    }

    public List<ShareTracker.Data.PortfolioRow> GetPortfolioSummary()
    {
        _logger.LogDebug("Getting portfolio summary");
        try
        {
            var result = _repository.GetPortfolioSummary();
            _logger.LogDebug("Retrieved portfolio summary with {Count} positions", result.Count);
            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get portfolio summary");
            throw;
        }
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
        _logger.LogDebug("Getting allocations audit: Ticker={Ticker}, SellTxnId={SellTxnId}", ticker, sellTxnId);
        try
        {
            var result = _repository.GetAllocationsAudit(ticker, sellTxnId);
            _logger.LogDebug("Retrieved {Count} allocation audit records", result.Count);
            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get allocations audit: Ticker={Ticker}, SellTxnId={SellTxnId}", ticker, sellTxnId);
            throw;
        }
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

}
