using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace ShareTracker.Data;

public interface IRepository : IDisposable
{
    // DTO accessors
    List<LotDetailDto> GetLotDetailsByTicker(string ticker);
    decimal GetRealizedPnlForTicker(string ticker);
    List<AllocationAuditDto> GetAllocationsAudit(string? ticker = null, int? sellTxnId = null);
    decimal? GetLatestPriceForTicker(string ticker);
    Task<decimal?> GetLatestPriceForTickerAsync(string ticker, CancellationToken cancellationToken = default);

    decimal GetUnrealizedPnlForTicker(string ticker);

    // Portfolio summary
    List<PortfolioRow> GetPortfolioSummary();
    Task<List<PortfolioRow>> GetPortfolioSummaryAsync(CancellationToken cancellationToken = default);

    // Schema / lifecycle
    void Initialize();

    // Transaction helpers
    void BeginTransaction();
    void CommitTransaction();
    void RollbackTransaction();

    // Asset / trade / lot / allocation operations
    int CreateAsset(string ticker, string? name);
    Task<int> CreateAssetAsync(string ticker, string? name, System.Threading.CancellationToken cancellationToken = default);
    int? GetAssetIdByTicker(string ticker);
    Task<int?> GetAssetIdByTickerAsync(string ticker, System.Threading.CancellationToken cancellationToken = default);
    AssetDto? GetAssetById(int id);
    int CreateTrade(int assetId, string side, DateTime tradeDate, int quantity, decimal priceAud, decimal brokerageAud, bool drp = false);
    Task<int> CreateTradeAsync(int assetId, string side, DateTime tradeDate, int quantity, decimal priceAud, decimal brokerageAud, bool drp = false, System.Threading.CancellationToken cancellationToken = default);
    int CreateLot(int assetId, int buyTxnId, DateTime acquiredDate, int qtyInitial);
    Task<int> CreateLotAsync(int assetId, int buyTxnId, DateTime acquiredDate, int qtyInitial, System.Threading.CancellationToken cancellationToken = default);
    List<LotDto> GetOpenLots(int assetId);
    Task<List<LotDto>> GetOpenLotsAsync(int assetId, System.Threading.CancellationToken cancellationToken = default);
    void UpdateLotQtyOpen(int lotId, int newQtyOpen);
    Task UpdateLotQtyOpenAsync(int lotId, int newQtyOpen, System.Threading.CancellationToken cancellationToken = default);
    int CreateAllocation(int sellTxnId, int lotId, int qtyUsed);
    Task<int> CreateAllocationAsync(int sellTxnId, int lotId, int qtyUsed, System.Threading.CancellationToken cancellationToken = default);
    int GetAvailableQuantity(int assetId);
    Task<int> GetAvailableQuantityAsync(int assetId, System.Threading.CancellationToken cancellationToken = default);
    List<TradeDto> GetTradesInRange(DateTime from, DateTime to);
    List<(TradeDto trade, string ticker)> GetTradesWithTickerInRange(DateTime from, DateTime to);
    List<AllocationDto> GetAllocationsForSellTxn(int sellTxnId);

    // Maintenance
    void DeleteTradeAndRevertAllocations(int tradeId);
    Task DeleteTradeAsync(int tradeId, System.Threading.CancellationToken cancellationToken = default);
}
