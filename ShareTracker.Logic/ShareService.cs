using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using ShareTracker.Data;

namespace ShareTracker.Logic
{
    public class ShareService
    {
        private readonly ShareTracker.Data.IRepository _repository;
        private readonly ILogger<ShareService> _logger;
        private readonly IPriceProvider? _priceProvider;

        public ShareService(ShareTracker.Data.IRepository repository, ILogger<ShareService> logger, IPriceProvider? priceProvider = null)
        {
            _repository = repository;
            _logger = logger;
            _priceProvider = priceProvider;
        }

        public void EnsureDatabase() => _repository.Initialize();

        // Buy: create trade then create lot
        public async Task<int> BuyAsync(string ticker, DateTime date, int quantity, decimal priceAud, decimal brokerageAud = 29.95m, System.Threading.CancellationToken cancellationToken = default)
        {
            var assetId = await _repository.GetAssetIdByTickerAsync(ticker, cancellationToken).ConfigureAwait(false) ?? await _repository.CreateAssetAsync(ticker, null, cancellationToken).ConfigureAwait(false);
            var tradeId = await _repository.CreateTradeAsync(assetId, "BUY", date, quantity, priceAud, brokerageAud, cancellationToken).ConfigureAwait(false);
            await _repository.CreateLotAsync(assetId, tradeId, date, quantity, cancellationToken).ConfigureAwait(false);
            return tradeId;
        }

        // Sell: create trade, then allocate FIFO from lots. Throws InvalidOperationException on oversell.
        public async Task<int> SellAsync(string ticker, DateTime date, int quantity, decimal priceAud, decimal brokerageAud = 29.95m, System.Threading.CancellationToken cancellationToken = default)
        {
            var assetId = await _repository.GetAssetIdByTickerAsync(ticker, cancellationToken).ConfigureAwait(false) ?? throw new InvalidOperationException("Unknown asset");
            var available = await _repository.GetAvailableQuantityAsync(assetId, cancellationToken).ConfigureAwait(false);
            if (quantity > available)
                throw new InvalidOperationException($"Insufficient quantity to sell under FIFO (available: {available}).");

            try
            {
                _repository.BeginTransaction();
                var sellTxnId = await _repository.CreateTradeAsync(assetId, "SELL", date, quantity, priceAud, brokerageAud, cancellationToken).ConfigureAwait(false);

                var remaining = quantity;
                var lots = await _repository.GetOpenLotsAsync(assetId, cancellationToken).ConfigureAwait(false);
                foreach (var lot in lots)
                {
                    if (remaining <= 0) break;
                    var take = Math.Min(remaining, lot.QtyOpen);
                    await _repository.CreateAllocationAsync(sellTxnId, lot.Id, take, cancellationToken).ConfigureAwait(false);
                    await _repository.UpdateLotQtyOpenAsync(lot.Id, lot.QtyOpen - take, cancellationToken).ConfigureAwait(false);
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
        // Remove sync shim; prefer async-first API
        public async Task<List<ShareTracker.Data.PortfolioRow>> GetPortfolioSummaryAsync(System.Threading.CancellationToken cancellationToken = default)
        {
            var rows = await _repository.GetPortfolioSummaryAsync(cancellationToken).ConfigureAwait(false);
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
                        decimal? plAmount = (p.Value - r.AvgPrice) * r.QtyOpen;
                        rows[i] = new ShareTracker.Data.PortfolioRow(r.Ticker, r.QtyOpen, r.AvgPrice, p, market, pct, plAmount);
                    }
                    else
                    {
                        rows[i] = new ShareTracker.Data.PortfolioRow(r.Ticker, r.QtyOpen, r.AvgPrice, null, null, null, null);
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

        public Task DeleteTradeAsync(int tradeId, System.Threading.CancellationToken cancellationToken = default)
            => _repository.DeleteTradeAsync(tradeId, cancellationToken);

        // Keep only the Async methods; callers should use BuyAsync/SellAsync directly.
    }
}
