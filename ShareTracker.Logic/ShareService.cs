using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using ShareTracker.Data;

namespace ShareTracker.Logic
{
    public class ShareService
    {
        private readonly Repository _repository;
        private readonly ILogger<ShareService> _logger;
        private readonly IPriceProvider? _priceProvider;

        public ShareService(Repository repository, ILogger<ShareService> logger, IPriceProvider? priceProvider = null)
        {
            _repository = repository;
            _logger = logger;
            _priceProvider = priceProvider;
        }

        public void EnsureDatabase() => _repository.Initialize();

        // Buy: create trade then create lot
        public int Buy(string ticker, DateTime date, int quantity, decimal priceAud, decimal brokerageAud = 29.95m)
        {
            var assetId = _repository.GetAssetIdByTicker(ticker) ?? _repository.CreateAsset(ticker, null);
            var tradeId = _repository.CreateTrade(assetId, "BUY", date, quantity, priceAud, brokerageAud);
            _repository.CreateLot(assetId, tradeId, date, quantity);
            return tradeId;
        }

        // Sell: create trade, then allocate FIFO from lots. Throws InvalidOperationException on oversell.
        public int Sell(string ticker, DateTime date, int quantity, decimal priceAud, decimal brokerageAud = 29.95m)
        {
            var assetId = _repository.GetAssetIdByTicker(ticker) ?? throw new InvalidOperationException("Unknown asset");
            var available = _repository.GetAvailableQuantity(assetId);
            if (quantity > available)
                throw new InvalidOperationException($"Insufficient quantity to sell under FIFO (available: {available}).");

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
            => _repository.GetTradesWithTickerInRange(from, to);
        // Keep a temporary sync shim for callers not yet migrated
        public List<ShareTracker.Data.PortfolioRow> GetPortfolioSummary()
            => GetPortfolioSummaryAsync().GetAwaiter().GetResult();

        public async Task<List<ShareTracker.Data.PortfolioRow>> GetPortfolioSummaryAsync(System.Threading.CancellationToken cancellationToken = default)
        {
            var rows = _repository.GetPortfolioSummary();
            if (_priceProvider == null) return rows;

            try
            {
                var tickers = new List<string>();
                foreach (var r in rows) tickers.Add(r.Ticker);
                var prices = await _priceProvider.GetLatestPricesAsync(tickers, cancellationToken).ConfigureAwait(false);

                if (prices == null || prices.Count == 0)
                {
                    for (int i = 0; i < rows.Count; i++)
                    {
                        var r = rows[i];
                        rows[i] = new ShareTracker.Data.PortfolioRow(r.Ticker, r.QtyOpen, r.AvgPrice, null, null, null);
                    }
                    return rows;
                }

                for (int i = 0; i < rows.Count; i++)
                {
                    var r = rows[i];
                    if (prices.TryGetValue(r.Ticker, out var p) && p.HasValue)
                    {
                        var market = p.Value * r.QtyOpen;
                        decimal? pct = null;
                        if (r.AvgPrice > 0) pct = (p.Value - r.AvgPrice) / r.AvgPrice * 100m;
                        rows[i] = new ShareTracker.Data.PortfolioRow(r.Ticker, r.QtyOpen, r.AvgPrice, p, market, pct);
                    }
                    else
                    {
                        rows[i] = new ShareTracker.Data.PortfolioRow(r.Ticker, r.QtyOpen, r.AvgPrice, null, null, null);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to enrich portfolio with external prices, blanking external columns");
                for (int i = 0; i < rows.Count; i++)
                {
                    var r = rows[i];
                    rows[i] = new ShareTracker.Data.PortfolioRow(r.Ticker, r.QtyOpen, r.AvgPrice, null, null, null);
                }
            }

            return rows;
        }

        public List<ShareTracker.Data.LotDetailDto> GetLotDetailsByTicker(string ticker)
            => _repository.GetLotDetailsByTicker(ticker);

        public decimal GetRealizedPnlForTicker(string ticker)
            => _repository.GetRealizedPnlForTicker(ticker);

        public decimal GetUnrealizedPnlForTicker(string ticker)
            => _repository.GetUnrealizedPnlForTicker(ticker);

        public List<ShareTracker.Data.AllocationAuditDto> GetAllocationsAudit(string? ticker = null, int? sellTxnId = null)
            => _repository.GetAllocationsAudit(ticker, sellTxnId);

        public record PnlSummary(decimal Gross, decimal PostDiscount);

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
            => _repository.GetAllocationsForSellTxn(sellTxnId);

        public void DeleteTrade(int tradeId)
            => _repository.DeleteTradeAndRevertAllocations(tradeId);
    }
}
