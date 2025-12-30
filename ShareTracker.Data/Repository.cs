using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace ShareTracker.Data;
public record AssetDto(int Id, string Ticker, string? Name);
public record TradeDto(int Id, int AssetId, string Side, DateTime TradeDate, int Quantity, decimal PriceAud, decimal BrokerageAud, bool Drp, DateTime CreatedAt);
public record LotDto(int Id, int AssetId, int BuyTxnId, DateTime AcquiredDate, int QtyOpen, int QtyInitial);
public record AllocationDto(int Id, int SellTxnId, int LotId, int QtyUsed);
public record PortfolioRow(string Ticker, int QtyOpen, decimal AvgPrice, decimal? LastPrice = null, decimal? MarketValue = null, decimal? ProfitLossPercent = null, decimal? ProfitLossAmount = null, decimal? ProfitLossDrpAmount = null, decimal? ProfitLossDrpPercent = null);
public record LotDetailDto(int LotId, DateTime AcquiredDate, int QtyOpen, int QtyInitial, decimal BuyPrice, decimal BuyBrokerage, decimal CostPerShare, bool Drp);
public record AllocationAuditDto(int AllocationId, int SellTxnId, int LotId, int QtyUsed, string Ticker, DateTime BuyDate, DateTime SellDate, decimal BuyPrice, decimal SellPrice, decimal BuyBrokerage, decimal SellBrokerage, decimal CostPerShare, decimal SellBrokerageAllocated, decimal RealizedPnl, int HoldingDays, DateTime CreatedAt);

public class Repository : IRepository
{
    private readonly string _connectionString;
    private readonly SqliteConnection _conn;
    private readonly ILogger _logger;
    private SqliteTransaction? _transaction;
    private bool _disposed;

    public Repository(string connectionString, ILogger logger)
    {
        _connectionString = connectionString;
        _logger = logger;
        
        try
        {
            _logger.LogInformation("Opening database connection: {ConnectionString}", connectionString);
            _conn = new SqliteConnection(_connectionString);
            _conn.Open();

            // Ensure foreign key constraints are enforced
            using (var pragma = _conn.CreateCommand())
            {
                pragma.CommandText = "PRAGMA foreign_keys = ON;";
                pragma.ExecuteNonQuery();
            }
            _logger.LogInformation("Database connection opened successfully");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to open database connection: {ConnectionString}", connectionString);
                throw;
            }
        }

    public async Task<int> CreateAllocationAsync(int sellTxnId, int lotId, int qtyUsed, System.Threading.CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Creating allocation: SellTxnId={SellTxnId}, LotId={LotId}, QtyUsed={QtyUsed}", sellTxnId, lotId, qtyUsed);
        try
        {
            using var cmd = _conn.CreateCommand();
            cmd.Transaction = _transaction;
            cmd.CommandText = "INSERT INTO allocation (selltxnid, lotid, qtyused) VALUES ($selltxnid, $lotid, $qtyused);";
            cmd.Parameters.AddWithValue("$selltxnid", sellTxnId);
            cmd.Parameters.AddWithValue("$lotid", lotId);
            cmd.Parameters.AddWithValue("$qtyused", qtyUsed);
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            cmd.CommandText = "SELECT last_insert_rowid();";
            cmd.Parameters.Clear();
            var idObj = await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            var id = Convert.ToInt32(idObj);
            _logger.LogInformation("Allocation created successfully: AllocationId={AllocationId}, SellTxnId={SellTxnId}, LotId={LotId}, QtyUsed={QtyUsed}", id, sellTxnId, lotId, qtyUsed);
            return id;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to create allocation: SellTxnId={SellTxnId}, LotId={LotId}", sellTxnId, lotId);
            throw;
        }
    }

    public async Task DeleteTradeAsync(int tradeId, System.Threading.CancellationToken cancellationToken = default)
    {
        // We'll run the synchronous logic on a background thread as the implementation uses connection/transaction objects tied to this instance.
        await Task.Run(() => DeleteTradeAndRevertAllocations(tradeId), cancellationToken).ConfigureAwait(false);
    }

    public async Task<List<LotDto>> GetOpenLotsAsync(int assetId, System.Threading.CancellationToken cancellationToken = default)
    {
        var list = new List<LotDto>();
        using var cmd = _conn.CreateCommand();
        cmd.Transaction = _transaction;
        cmd.CommandText = "SELECT id, assetid, buytxnid, acquireddate, qtyopen, qtyinitial FROM lot WHERE assetid = $assetid AND qtyopen > 0 ORDER BY acquireddate ASC, id ASC;";
        cmd.Parameters.AddWithValue("$assetid", assetId);
        using var rdr = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await rdr.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            list.Add(new LotDto(rdr.GetInt32(0), rdr.GetInt32(1), rdr.GetInt32(2), DateTime.Parse(rdr.GetString(3)), rdr.GetInt32(4), rdr.GetInt32(5)));
        }

        return list;
    }

    public async Task<int> GetAvailableQuantityAsync(int assetId, System.Threading.CancellationToken cancellationToken = default)
    {
        using var cmd = _conn.CreateCommand();
        cmd.Transaction = _transaction;
        cmd.CommandText = "SELECT COALESCE(SUM(qtyopen),0) FROM lot WHERE assetid = $assetid;";
        cmd.Parameters.AddWithValue("$assetid", assetId);
        var res = await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return Convert.ToInt32(res);
    }

    public async Task<int> CreateTradeAsync(int assetId, string side, DateTime tradeDate, int quantity, decimal priceAud, decimal brokerageAud, bool drp = false, System.Threading.CancellationToken cancellationToken = default)
    {
        using var cmd = _conn.CreateCommand();
        cmd.Transaction = _transaction;
        cmd.CommandText = @"INSERT INTO trade (assetid, side, tradedate, quantity, priceaud, brokerageaud, drp) 
VALUES ($assetid, $side, $tradedate, $quantity, $priceaud, $brokerageaud, $drp); SELECT last_insert_rowid();";
        cmd.Parameters.AddWithValue("$assetid", assetId);
        cmd.Parameters.AddWithValue("$side", side);
        cmd.Parameters.AddWithValue("$tradedate", tradeDate.ToString("yyyy-MM-dd"));
        cmd.Parameters.AddWithValue("$quantity", quantity);
        cmd.Parameters.AddWithValue("$priceaud", priceAud);
        cmd.Parameters.AddWithValue("$brokerageaud", brokerageAud);
        cmd.Parameters.AddWithValue("$drp", drp ? 1 : 0);
        var idObj = await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return Convert.ToInt32(idObj);
    }

    public async Task UpdateLotQtyOpenAsync(int lotId, int newQtyOpen, System.Threading.CancellationToken cancellationToken = default)
    {
        using var cmd = _conn.CreateCommand();
        cmd.Transaction = _transaction;
        cmd.CommandText = "UPDATE lot SET qtyopen = $qtyopen WHERE id = $id;";
        cmd.Parameters.AddWithValue("$qtyopen", newQtyOpen);
        cmd.Parameters.AddWithValue("$id", lotId);
        await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<int> CreateAssetAsync(string ticker, string? name, System.Threading.CancellationToken cancellationToken = default)
    {
        using var cmd = _conn.CreateCommand();
        cmd.Transaction = _transaction;
        cmd.CommandText = "INSERT INTO asset (ticker, name) VALUES ($ticker, $name); SELECT last_insert_rowid();";
        cmd.Parameters.AddWithValue("$ticker", ticker);
        cmd.Parameters.AddWithValue("$name", (object?)name ?? DBNull.Value);
        var idObj = await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return Convert.ToInt32(idObj);
    }

    public async Task<int> CreateLotAsync(int assetId, int buyTxnId, DateTime acquiredDate, int qtyInitial, System.Threading.CancellationToken cancellationToken = default)
    {
        using var cmd = _conn.CreateCommand();
        cmd.Transaction = _transaction;
        cmd.CommandText = @"INSERT INTO lot (assetid, buytxnid, acquireddate, qtyopen, qtyinitial) 
VALUES ($assetid, $buytxnid, $acquireddate, $qtyopen, $qtyinitial); SELECT last_insert_rowid();";
        cmd.Parameters.AddWithValue("$assetid", assetId);
        cmd.Parameters.AddWithValue("$buytxnid", buyTxnId);
        cmd.Parameters.AddWithValue("$acquireddate", acquiredDate.ToString("yyyy-MM-dd"));
        cmd.Parameters.AddWithValue("$qtyopen", qtyInitial);
        cmd.Parameters.AddWithValue("$qtyinitial", qtyInitial);
        var idObj = await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return Convert.ToInt32(idObj);
    }

    public async Task<int?> GetAssetIdByTickerAsync(string ticker, System.Threading.CancellationToken cancellationToken = default)
    {
        using var cmd = _conn.CreateCommand();
        cmd.Transaction = _transaction;
        cmd.CommandText = "SELECT id FROM asset WHERE ticker = $ticker LIMIT 1;";
        cmd.Parameters.AddWithValue("$ticker", ticker);
        var res = await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        if (res == null) return null;
        return Convert.ToInt32(res);
    }

    public List<LotDetailDto> GetLotDetailsByTicker(string ticker)
    {
        _logger.LogDebug("Getting lot details for ticker: {Ticker}", ticker);
        var list = new List<LotDetailDto>();
        try
        {
            using var cmd = _conn.CreateCommand();
        cmd.Transaction = _transaction;
        cmd.CommandText = @"SELECT l.id, l.acquireddate, l.qtyopen, l.qtyinitial, bt.priceaud, bt.brokerageaud, bt.quantity, bt.drp
FROM lot l
JOIN trade bt ON bt.id = l.buytxnid
JOIN asset a ON a.id = l.assetid
WHERE a.ticker = $ticker
ORDER BY l.acquireddate ASC, l.id ASC;";
        cmd.Parameters.AddWithValue("$ticker", ticker);
        using var rdr = cmd.ExecuteReader();
        while (rdr.Read())
        {
            var lotId = rdr.GetInt32(0);
            var acquired = DateTime.Parse(rdr.GetString(1));
            var qtyopen = rdr.GetInt32(2);
            var qtyinitial = rdr.GetInt32(3);
            var buyPrice = rdr.GetDecimal(4);
            var buyBrokerage = rdr.GetDecimal(5);
            var buyQuantity = rdr.GetInt32(6);
            var drpFlag = !rdr.IsDBNull(7) && rdr.GetInt32(7) != 0;
            decimal costPerShare = buyPrice + (buyQuantity > 0 ? buyBrokerage / buyQuantity : 0m);
            list.Add(new LotDetailDto(lotId, acquired, qtyopen, qtyinitial, buyPrice, buyBrokerage, costPerShare, drpFlag));
        }
                _logger.LogDebug("Retrieved {Count} lot details for ticker: {Ticker}", list.Count, ticker);
                return list;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting lot details for ticker: {Ticker}", ticker);
                throw;
            }
        }

        /// <summary>
        /// Async implementation of GetPortfolioSummary using async ADO.NET APIs.
        /// </summary>
        public async Task<List<PortfolioRow>> GetPortfolioSummaryAsync(System.Threading.CancellationToken cancellationToken = default)
        {
            var list = new List<PortfolioRow>();

            using (var cmd = _conn.CreateCommand())
            {
                cmd.Transaction = _transaction;
                cmd.CommandText = @"
SELECT a.ticker,
       COALESCE(SUM(l.qtyopen),0) as total_qty,
       CASE WHEN SUM(l.qtyopen) > 0 
            THEN SUM(l.qtyopen * (t.priceaud + CASE WHEN l.qtyinitial > 0 THEN t.brokerageaud * 1.0 / l.qtyinitial ELSE 0 END)) / SUM(l.qtyopen) 
            ELSE 0 
       END as avg_price
FROM lot l
JOIN trade t ON t.id = l.buytxnid
JOIN asset a ON a.id = l.assetid
WHERE l.qtyopen > 0
GROUP BY a.ticker
ORDER BY a.ticker;
";
                // Use trade-level quantity when allocating brokerage to per-share cost
                cmd.CommandText = cmd.CommandText.Replace("t.brokerageaud * 1.0 / l.qtyinitial", "t.brokerageaud * 1.0 / t.quantity");

                using var rdr = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                while (await rdr.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    var ticker = rdr.GetString(0);
                    var qty = rdr.IsDBNull(1) ? 0 : rdr.GetInt32(1);
                    var avg = rdr.IsDBNull(2) ? 0m : rdr.GetDecimal(2);
                    list.Add(new PortfolioRow(ticker, qty, avg));
                }
            }

            // Enrich with latest price and market value (qty * latest) using async scalar calls
            for (int i = 0; i < list.Count; i++)
            {
                var row = list[i];
                try
                {
                    var latest = await GetLatestPriceForTickerAsync(row.Ticker, cancellationToken).ConfigureAwait(false);
                    decimal? market = null;
                    decimal? pct = null;
                    decimal? plAmount = null;
                    decimal? plDrpAmount = null;
                    if (latest.HasValue)
                    {
                        market = latest.Value * row.QtyOpen;
                        if (row.AvgPrice > 0) pct = (latest.Value - row.AvgPrice) / row.AvgPrice * 100m;
                        plAmount = (latest.Value - row.AvgPrice) * row.QtyOpen;

                        // compute DRP P/L per requested formula:
                        // SUM(current price * quantity1) - SUM(lot cost * quantity2)
                        // where quantity1 includes trades marked DRP and quantity2 excludes DRP trades
                        try
                        {
                            var lots = GetLotDetailsByTicker(row.Ticker);
                            // include all lots in the quantity sum because DRP lots are effectively free
                            var qtyIncludeDrp = lots.Sum(l => l.QtyOpen);
                            var costSumExcludeDrp = lots.Where(l => !l.Drp).Sum(l => l.CostPerShare * l.QtyOpen);
                            plDrpAmount = latest.Value * qtyIncludeDrp - costSumExcludeDrp;
                            // compute percent relative to cost (if cost non-zero)
                            if (costSumExcludeDrp != 0m)
                                list[i] = new PortfolioRow(row.Ticker, row.QtyOpen, row.AvgPrice, latest, market, pct, plAmount, plDrpAmount, plDrpAmount / costSumExcludeDrp * 100m);
                            else
                                list[i] = new PortfolioRow(row.Ticker, row.QtyOpen, row.AvgPrice, latest, market, pct, plAmount, plDrpAmount, null);
                        }
                        catch (Exception ex)
                        {
                            _logger.LogWarning(ex, "Failed to compute DRP P/L for {Ticker}", row.Ticker);
                        }
                    }
                    // If we didn't already set the row with DRP percent above, set it here copying computed values
                    if (list[i] == row)
                        list[i] = new PortfolioRow(row.Ticker, row.QtyOpen, row.AvgPrice, latest, market, pct, plAmount, plDrpAmount, null);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Price lookup failed for ticker {Ticker}", row.Ticker);
                }
            }

            return list;
        }

        /// <summary>
        /// Async scalar lookup for latest trade price for a ticker.
        /// </summary>
        public async Task<decimal?> GetLatestPriceForTickerAsync(string ticker, System.Threading.CancellationToken cancellationToken = default)
        {
            using var cmd = _conn.CreateCommand();
            cmd.Transaction = _transaction;
            cmd.CommandText = @"SELECT priceaud FROM trade t JOIN asset a ON a.id = t.assetid WHERE a.ticker = $ticker ORDER BY tradedate DESC, t.id DESC LIMIT 1;";
            cmd.Parameters.AddWithValue("$ticker", ticker);
            var res = await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            if (res == null) return null;
            return Convert.ToDecimal(res);
        }

    public decimal GetRealizedPnlForTicker(string ticker)
    {
        using var cmd = _conn.CreateCommand();
        cmd.Transaction = _transaction;
        cmd.CommandText = @"
SELECT COALESCE(SUM(
    a.qtyused * (
        st.priceaud
        - (bt.priceaud + CASE WHEN l.qtyinitial > 0 THEN bt.brokerageaud * 1.0 / l.qtyinitial ELSE 0 END)
        - CASE WHEN st.quantity > 0 THEN st.brokerageaud * 1.0 / st.quantity ELSE 0 END
    )
),0) FROM allocation a
JOIN lot l ON l.id = a.lotid
JOIN trade bt ON bt.id = l.buytxnid
JOIN trade st ON st.id = a.selltxnid
JOIN asset ar ON ar.id = l.assetid
WHERE ar.ticker = $ticker;";
        // Use trade-level quantity when allocating brokerage to per-share cost
        cmd.CommandText = cmd.CommandText.Replace("bt.brokerageaud * 1.0 / l.qtyinitial", "bt.brokerageaud * 1.0 / bt.quantity");
        cmd.Parameters.AddWithValue("$ticker", ticker);
        var res = cmd.ExecuteScalar();
        return Convert.ToDecimal(res);
    }

    public List<AllocationAuditDto> GetAllocationsAudit(string? ticker = null, int? sellTxnId = null)
    {
        var list = new List<AllocationAuditDto>();
        using var cmd = _conn.CreateCommand();
        // Do NOT use write transaction for read queries - read committed data only
        // cmd.Transaction = _transaction;
        // Build SQL with optional filters for ticker and/or sell transaction id
        var sql = @"SELECT a.id, a.selltxnid, a.lotid, a.qtyused, ar.ticker, bt.tradedate as buydate, st.tradedate as selldate, bt.priceaud as buyprice, st.priceaud as sellprice, bt.brokerageaud as buybrokerage, st.brokerageaud as sellbrokerage, l.qtyinitial, a.createdat
FROM allocation a
JOIN lot l ON l.id = a.lotid
JOIN trade bt ON bt.id = l.buytxnid
JOIN trade st ON st.id = a.selltxnid
JOIN asset ar ON ar.id = l.assetid
";
        var where = new List<string>();
        if (ticker != null) where.Add("ar.ticker = $ticker");
        if (sellTxnId != null) where.Add("a.selltxnid = $sellTxnId");
        if (where.Count > 0) sql += "WHERE " + string.Join(" AND ", where) + "\n";
        sql += "ORDER BY a.id ASC;";
        cmd.CommandText = sql;
        if (ticker != null) cmd.Parameters.AddWithValue("$ticker", ticker);
        if (sellTxnId != null) cmd.Parameters.AddWithValue("$sellTxnId", sellTxnId.Value);
        using var rdr = cmd.ExecuteReader();
        while (rdr.Read())
        {
            var allocationId = rdr.GetInt32(0);
            var sellTxnIdFromRow = rdr.GetInt32(1);
            var lotId = rdr.GetInt32(2);
            var qtyused = rdr.GetInt32(3);
            var tk = rdr.GetString(4);
            var buyDate = DateTime.Parse(rdr.GetString(5));
            var sellDate = DateTime.Parse(rdr.GetString(6));
            var buyPrice = rdr.GetDecimal(7);
            var sellPrice = rdr.GetDecimal(8);
            var buyBrokerage = rdr.GetDecimal(9);
            var sellBrokerage = rdr.GetDecimal(10);
            var qtyinitial = rdr.GetInt32(11);
            var createdAt = DateTime.Parse(rdr.GetString(12));

            var costPerShare = buyPrice + (qtyinitial > 0 ? buyBrokerage / qtyinitial : 0m);
            // allocate sell brokerage proportionally by quantity within the sell trade
            decimal sellBrokerageAllocated = 0m;
            // Need total sell qty for this sell trade
            using var cmd2 = _conn.CreateCommand();
            // cmd2.Transaction = _transaction;  // read committed data only
            cmd2.CommandText = "SELECT quantity FROM trade WHERE id = $id LIMIT 1;";
            cmd2.Parameters.AddWithValue("$id", sellTxnIdFromRow);
            var totalSellQtyObj = cmd2.ExecuteScalar();
            var totalSellQty = totalSellQtyObj == null ? 0 : Convert.ToInt32(totalSellQtyObj);
            if (totalSellQty > 0) sellBrokerageAllocated = sellBrokerage * qtyused / totalSellQty;

            var realized = qtyused * (sellPrice - costPerShare) - sellBrokerageAllocated;
            var holdingDays = (sellDate - buyDate).Days;

            list.Add(new AllocationAuditDto(allocationId, sellTxnIdFromRow, lotId, qtyused, tk, buyDate, sellDate, buyPrice, sellPrice, buyBrokerage, sellBrokerage, costPerShare, sellBrokerageAllocated, realized, holdingDays, createdAt));
        }
        return list;
    }

    public decimal? GetLatestPriceForTicker(string ticker)
    {
        using var cmd = _conn.CreateCommand();
        cmd.Transaction = _transaction;
        cmd.CommandText = @"SELECT priceaud FROM trade t JOIN asset a ON a.id = t.assetid WHERE a.ticker = $ticker ORDER BY tradedate DESC, t.id DESC LIMIT 1;";
        cmd.Parameters.AddWithValue("$ticker", ticker);
        var res = cmd.ExecuteScalar();
        if (res == null) return null;
        return Convert.ToDecimal(res);
    }

    public decimal GetUnrealizedPnlForTicker(string ticker)
    {
        var latest = GetLatestPriceForTicker(ticker);
        if (latest == null) return 0m;
        using var cmd = _conn.CreateCommand();
        cmd.Transaction = _transaction;
        cmd.CommandText = @"SELECT COALESCE(SUM(l.qtyopen * ( (bt.priceaud + CASE WHEN l.qtyinitial>0 THEN bt.brokerageaud / l.qtyinitial ELSE 0 END) * -1 )),0)
FROM lot l
JOIN trade bt ON bt.id = l.buytxnid
JOIN asset a ON a.id = l.assetid
WHERE a.ticker = $ticker;";
        // The query computes negative cost sum; we'll compute unrealized as latest * qtyopen - cost
        cmd.Parameters.AddWithValue("$ticker", ticker);
        // Instead compute in C# for clarity
        var lots = GetLotDetailsByTicker(ticker);
        decimal unrealized = 0m;
        foreach (var lot in lots)
        {
            unrealized += lot.QtyOpen * (latest.Value - lot.CostPerShare);
        }
        return unrealized;
    }

    public List<PortfolioRow> GetPortfolioSummary()
    {
        var list = new List<PortfolioRow>();
        using var cmd = _conn.CreateCommand();
        cmd.Transaction = _transaction;
        cmd.CommandText = @"
SELECT a.ticker,
       COALESCE(SUM(l.qtyopen),0) as total_qty,
       CASE WHEN SUM(l.qtyopen) > 0 
            THEN SUM(l.qtyopen * (t.priceaud + CASE WHEN l.qtyinitial > 0 THEN t.brokerageaud * 1.0 / l.qtyinitial ELSE 0 END)) / SUM(l.qtyopen) 
            ELSE 0 
       END as avg_price
FROM lot l
JOIN trade t ON t.id = l.buytxnid
JOIN asset a ON a.id = l.assetid
WHERE l.qtyopen > 0
GROUP BY a.ticker
ORDER BY a.ticker;
";
        // Use trade-level quantity when allocating brokerage to per-share cost
        cmd.CommandText = cmd.CommandText.Replace("t.brokerageaud * 1.0 / l.qtyinitial", "t.brokerageaud * 1.0 / t.quantity");
        using var rdr = cmd.ExecuteReader();
        while (rdr.Read())
        {
            var ticker = rdr.GetString(0);
            var qty = rdr.IsDBNull(1) ? 0 : rdr.GetInt32(1);
            var avg = rdr.IsDBNull(2) ? 0m : rdr.GetDecimal(2);
            list.Add(new PortfolioRow(ticker, qty, avg));
        }

        // Enrich with latest price and market value (qty * latest)
        for (int i = 0; i < list.Count; i++)
        {
                var row = list[i];
            try
            {
                var latest = GetLatestPriceForTicker(row.Ticker);
                decimal? market = null;
                decimal? pct = null;
                decimal? plAmount = null;
                decimal? plDrpAmount = null;

                if (latest.HasValue)
                {
                    market = latest.Value * row.QtyOpen;
                    if (row.AvgPrice > 0) 
                        pct = (latest.Value - row.AvgPrice) / row.AvgPrice * 100m;

                    plAmount = (latest.Value - row.AvgPrice) * row.QtyOpen;
                    try
                    {
                        var lots = GetLotDetailsByTicker(row.Ticker);
                        // include all lots in the quantity sum because DRP lots are effectively free
                        var totalQuantity = lots.Sum(l => l.QtyOpen);
                        var costSumExcludeDrp = lots.Where(l => !l.Drp).Sum(l => l.CostPerShare * l.QtyOpen);
                        plDrpAmount = latest.Value * totalQuantity - costSumExcludeDrp;
                    }
                    catch
                    {
                        // ignore
                    }
                }
                list[i] = new PortfolioRow(row.Ticker, row.QtyOpen, row.AvgPrice, latest, market, pct, plAmount, plDrpAmount);
            }
            catch
            {
                // ignore price lookup failures for hobby app
            }
        }

        return list;
    }

    public void Initialize()
    {
        _logger.LogInformation("Initializing database schema");
        try
        {
            using var cmd = _conn.CreateCommand();
        cmd.CommandText = @"
CREATE TABLE IF NOT EXISTS asset (
    id INTEGER PRIMARY KEY,
    ticker TEXT NOT NULL UNIQUE,
    name TEXT
);

CREATE TABLE IF NOT EXISTS trade (
    id INTEGER PRIMARY KEY,
    assetid INTEGER NOT NULL REFERENCES asset(id),
    side TEXT NOT NULL CHECK (side IN ('BUY','SELL')),
    tradedate DATE NOT NULL,
    quantity INTEGER NOT NULL CHECK (quantity > 0),
    priceaud NUMERIC NOT NULL CHECK (priceaud > 0),
    brokerageaud NUMERIC NOT NULL DEFAULT 0 CHECK (brokerageaud >= 0),
    drp INTEGER NOT NULL DEFAULT 0 CHECK (drp IN (0,1) AND (brokerageaud <= 0 OR drp = 0)),
    createdat DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP
);

CREATE TABLE IF NOT EXISTS lot (
    id INTEGER PRIMARY KEY,
    assetid INTEGER NOT NULL REFERENCES asset(id),
    buytxnid INTEGER NOT NULL REFERENCES trade(id),
    acquireddate DATE NOT NULL,
    qtyopen INTEGER NOT NULL,
    qtyinitial INTEGER NOT NULL
);

CREATE TABLE IF NOT EXISTS allocation (
    id INTEGER PRIMARY KEY,
    selltxnid INTEGER NOT NULL REFERENCES trade(id),
    lotid INTEGER NOT NULL REFERENCES lot(id),
    qtyused INTEGER NOT NULL CHECK (qtyused > 0),
    createdat DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP
);
";

        cmd.Transaction = _transaction;
        cmd.ExecuteNonQuery();

        // Migrate existing database: ensure 'drp' column exists and enforce constraint via triggers
        try
        {
            using var check = _conn.CreateCommand();
            check.CommandText = "PRAGMA table_info('trade');";
            check.Transaction = _transaction;
            bool hasDrp = false;
            using (var rdr = check.ExecuteReader())
            {
                while (rdr.Read())
                {
                    var colName = rdr.IsDBNull(1) ? null : rdr.GetString(1);
                    if (string.Equals(colName, "drp", StringComparison.OrdinalIgnoreCase))
                    {
                        hasDrp = true;
                        break;
                    }
                }
            }

            if (!hasDrp)
            {
                _logger.LogInformation("Migrating database: adding 'drp' column to trade table and creating enforcement triggers");
                using var alter = _conn.CreateCommand();
                alter.Transaction = _transaction;
                // Add the drp column with default 0 (false)
                alter.CommandText = "ALTER TABLE trade ADD COLUMN drp INTEGER NOT NULL DEFAULT 0;";
                alter.ExecuteNonQuery();

                // Safety fix: ensure any existing rows with brokerage > 0 have drp = 0
                alter.CommandText = "UPDATE trade SET drp = 0 WHERE brokerageaud > 0 AND (drp IS NULL OR drp != 0);";
                var updated = alter.ExecuteNonQuery();
                if (updated > 0)
                    _logger.LogInformation("Migration: reset {Count} trade.drp rows to 0 because brokerage > 0", updated);

                // Create triggers to enforce: if brokerageaud > 0 then drp must be 0
                alter.CommandText = @"
CREATE TRIGGER IF NOT EXISTS trg_trade_enforce_drp_insert
BEFORE INSERT ON trade
BEGIN
  SELECT CASE WHEN NEW.brokerageaud > 0 AND (NEW.drp IS NOT NULL AND NEW.drp != 0) THEN RAISE(ABORT, 'DRP cannot be true when brokerage > 0') END;
END;";
                alter.ExecuteNonQuery();

                alter.CommandText = @"
CREATE TRIGGER IF NOT EXISTS trg_trade_enforce_drp_update
BEFORE UPDATE ON trade
BEGIN
  SELECT CASE WHEN NEW.brokerageaud > 0 AND (NEW.drp IS NOT NULL AND NEW.drp != 0) THEN RAISE(ABORT, 'DRP cannot be true when brokerage > 0') END;
END;";
                alter.ExecuteNonQuery();
            }
            else
            {
                // Ensure triggers exist for safety even if column already present
                using var trig = _conn.CreateCommand();
                trig.Transaction = _transaction;
                // Safety fix even if column exists: reset any rows where brokerage > 0 and drp != 0
                trig.CommandText = "UPDATE trade SET drp = 0 WHERE brokerageaud > 0 AND (drp IS NULL OR drp != 0);";
                var updatedExisting = trig.ExecuteNonQuery();
                if (updatedExisting > 0)
                    _logger.LogInformation("Migration: reset {Count} existing trade.drp rows to 0 because brokerage > 0", updatedExisting);
                trig.CommandText = @"
CREATE TRIGGER IF NOT EXISTS trg_trade_enforce_drp_insert
BEFORE INSERT ON trade
BEGIN
  SELECT CASE WHEN NEW.brokerageaud > 0 AND (NEW.drp IS NOT NULL AND NEW.drp != 0) THEN RAISE(ABORT, 'DRP cannot be true when brokerage > 0') END;
END;";
                trig.ExecuteNonQuery();
                trig.CommandText = @"
CREATE TRIGGER IF NOT EXISTS trg_trade_enforce_drp_update
BEFORE UPDATE ON trade
BEGIN
  SELECT CASE WHEN NEW.brokerageaud > 0 AND (NEW.drp IS NOT NULL AND NEW.drp != 0) THEN RAISE(ABORT, 'DRP cannot be true when brokerage > 0') END;
END;";
                trig.ExecuteNonQuery();
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to run migration for 'drp' column/triggers; continuing");
        }

        _logger.LogInformation("Database schema initialized successfully");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to initialize database schema");
            throw;
        }
    }

    public void BeginTransaction()
    {
        if (_transaction != null)
        {
            _logger.LogWarning("Attempted to begin transaction while one is already in progress");
            throw new InvalidOperationException("Transaction already in progress");
        }
        _logger.LogDebug("Beginning database transaction");
        _transaction = _conn.BeginTransaction();
    }

    public void CommitTransaction()
    {
        try
        {
            _logger.LogDebug("Committing database transaction");
            _transaction?.Commit();
            _logger.LogInformation("Database transaction committed successfully");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to commit database transaction");
            throw;
        }
        finally
        {
            _transaction?.Dispose();
            _transaction = null;
        }
    }

    public void RollbackTransaction()
    {
        try
        {
            _logger.LogWarning("Rolling back database transaction");
            _transaction?.Rollback();
            _logger.LogInformation("Database transaction rolled back successfully");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to rollback database transaction");
            throw;
        }
        finally
        {
            _transaction?.Dispose();
            _transaction = null;
        }
    }

    public int CreateAsset(string ticker, string? name)
    {
        _logger.LogInformation("Creating asset: Ticker={Ticker}, Name={Name}", ticker, name);
        try
        {
            using var cmd = _conn.CreateCommand();
            cmd.Transaction = _transaction;
            cmd.CommandText = "INSERT INTO asset (ticker, name) VALUES ($ticker, $name); SELECT last_insert_rowid();";
            cmd.Parameters.AddWithValue("$ticker", ticker);
            cmd.Parameters.AddWithValue("$name", (object?)name ?? DBNull.Value);
            var id = (long)cmd.ExecuteScalar()!;
            _logger.LogInformation("Asset created successfully: Id={AssetId}, Ticker={Ticker}", id, ticker);
            return (int)id;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to create asset: Ticker={Ticker}", ticker);
            throw;
        }
    }

    public int? GetAssetIdByTicker(string ticker)
    {
        using var cmd = _conn.CreateCommand();
        cmd.Transaction = _transaction;
        cmd.CommandText = "SELECT id FROM asset WHERE ticker = $ticker LIMIT 1;";
        cmd.Parameters.AddWithValue("$ticker", ticker);
        var res = cmd.ExecuteScalar();
        if (res == null) return null;
        return Convert.ToInt32(res);
    }

    public AssetDto? GetAssetById(int id)
    {
        using var cmd = _conn.CreateCommand();
        cmd.Transaction = _transaction;
        cmd.CommandText = "SELECT id, ticker, name FROM asset WHERE id = $id LIMIT 1;";
        cmd.Parameters.AddWithValue("$id", id);
        using var rdr = cmd.ExecuteReader();
        if (!rdr.Read()) return null;
        var name = rdr.IsDBNull(2) ? null : rdr.GetString(2);
        return new AssetDto(rdr.GetInt32(0), rdr.GetString(1), name);
    }

    public int CreateTrade(int assetId, string side, DateTime tradeDate, int quantity, decimal priceAud, decimal brokerageAud, bool drp = false)
    {
        _logger.LogInformation("Creating trade: AssetId={AssetId}, Side={Side}, Date={TradeDate}, Qty={Quantity}, Price={Price}, Brokerage={Brokerage}", 
            assetId, side, tradeDate, quantity, priceAud, brokerageAud);
        try
        {
            using var cmd = _conn.CreateCommand();
            cmd.Transaction = _transaction;
            cmd.CommandText = @"INSERT INTO trade (assetid, side, tradedate, quantity, priceaud, brokerageaud, drp) 
VALUES ($assetid, $side, $tradedate, $quantity, $priceaud, $brokerageaud, $drp); SELECT last_insert_rowid();";
            cmd.Parameters.AddWithValue("$assetid", assetId);
            cmd.Parameters.AddWithValue("$side", side);
            cmd.Parameters.AddWithValue("$tradedate", tradeDate.ToString("yyyy-MM-dd"));
            cmd.Parameters.AddWithValue("$quantity", quantity);
            cmd.Parameters.AddWithValue("$priceaud", priceAud);
            cmd.Parameters.AddWithValue("$brokerageaud", brokerageAud);
            cmd.Parameters.AddWithValue("$drp", drp ? 1 : 0);
            var id = (long)cmd.ExecuteScalar()!;
            _logger.LogInformation("Trade created successfully: TradeId={TradeId}, Side={Side}", id, side);
            return (int)id;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to create trade: AssetId={AssetId}, Side={Side}", assetId, side);
            throw;
        }
    }

    public int CreateLot(int assetId, int buyTxnId, DateTime acquiredDate, int qtyInitial)
    {
        using var cmd = _conn.CreateCommand();
        cmd.Transaction = _transaction;
        cmd.CommandText = @"INSERT INTO lot (assetid, buytxnid, acquireddate, qtyopen, qtyinitial) 
VALUES ($assetid, $buytxnid, $acquireddate, $qtyopen, $qtyinitial); SELECT last_insert_rowid();";
        cmd.Parameters.AddWithValue("$assetid", assetId);
        cmd.Parameters.AddWithValue("$buytxnid", buyTxnId);
        cmd.Parameters.AddWithValue("$acquireddate", acquiredDate.ToString("yyyy-MM-dd"));
        cmd.Parameters.AddWithValue("$qtyopen", qtyInitial);
        cmd.Parameters.AddWithValue("$qtyinitial", qtyInitial);
        var id = (long)cmd.ExecuteScalar()!;
        return (int)id;
    }

    public List<LotDto> GetOpenLots(int assetId)
    {
        var list = new List<LotDto>();
        using var cmd = _conn.CreateCommand();
        cmd.Transaction = _transaction;
        // Order by acquired date (oldest first) to implement FIFO semantics required for ATO reporting.
        cmd.CommandText = "SELECT id, assetid, buytxnid, acquireddate, qtyopen, qtyinitial FROM lot WHERE assetid = $assetid AND qtyopen > 0 ORDER BY acquireddate ASC, id ASC;";
        cmd.Parameters.AddWithValue("$assetid", assetId);
        using var rdr = cmd.ExecuteReader();
        while (rdr.Read())
        {
            list.Add(new LotDto(rdr.GetInt32(0), rdr.GetInt32(1), rdr.GetInt32(2), DateTime.Parse(rdr.GetString(3)), rdr.GetInt32(4), rdr.GetInt32(5)));
        }
        return list;
    }

    public void UpdateLotQtyOpen(int lotId, int newQtyOpen)
    {
        using var cmd = _conn.CreateCommand();
        cmd.Transaction = _transaction;
        cmd.CommandText = "UPDATE lot SET qtyopen = $qtyopen WHERE id = $id;";
        cmd.Parameters.AddWithValue("$qtyopen", newQtyOpen);
        cmd.Parameters.AddWithValue("$id", lotId);
        cmd.ExecuteNonQuery();
    }

    public int CreateAllocation(int sellTxnId, int lotId, int qtyUsed)
    {
        _logger.LogInformation("Creating allocation: SellTxnId={SellTxnId}, LotId={LotId}, QtyUsed={QtyUsed}", 
            sellTxnId, lotId, qtyUsed);
        try
        {
            using var cmd = _conn.CreateCommand();
            cmd.Transaction = _transaction;
            cmd.CommandText = "INSERT INTO allocation (selltxnid, lotid, qtyused) VALUES ($selltxnid, $lotid, $qtyused);";
            cmd.Parameters.AddWithValue("$selltxnid", sellTxnId);
            cmd.Parameters.AddWithValue("$lotid", lotId);
            cmd.Parameters.AddWithValue("$qtyused", qtyUsed);
            cmd.ExecuteNonQuery();
            // fetch last row id via connection function
            cmd.CommandText = "SELECT last_insert_rowid();";
            cmd.Parameters.Clear();
            var id = (long)cmd.ExecuteScalar()!;
            _logger.LogInformation("Allocation created successfully: AllocationId={AllocationId}, SellTxnId={SellTxnId}, LotId={LotId}, QtyUsed={QtyUsed}", 
                id, sellTxnId, lotId, qtyUsed);
            return (int)id;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to create allocation: SellTxnId={SellTxnId}, LotId={LotId}", sellTxnId, lotId);
            throw;
        }
    }

    public int GetAvailableQuantity(int assetId)
    {
        using var cmd = _conn.CreateCommand();
        cmd.Transaction = _transaction;
        cmd.CommandText = "SELECT COALESCE(SUM(qtyopen),0) FROM lot WHERE assetid = $assetid;";
        cmd.Parameters.AddWithValue("$assetid", assetId);
        var res = cmd.ExecuteScalar();
        return Convert.ToInt32(res);
    }

    public List<TradeDto> GetTradesInRange(DateTime from, DateTime to)
    {
        var list = new List<TradeDto>();
        using var cmd = _conn.CreateCommand();
        cmd.Transaction = _transaction;
        cmd.CommandText = @"SELECT id, assetid, side, tradedate, quantity, priceaud, brokerageaud, drp, createdat 
FROM trade WHERE tradedate >= $from AND tradedate <= $to ORDER BY tradedate ASC;";
        cmd.Parameters.AddWithValue("$from", from.ToString("yyyy-MM-dd"));
        cmd.Parameters.AddWithValue("$to", to.ToString("yyyy-MM-dd"));
        using var rdr = cmd.ExecuteReader();
        while (rdr.Read())
        {
            var created = rdr.IsDBNull(8) ? DateTime.UtcNow : DateTime.Parse(rdr.GetString(8));
            var drp = !rdr.IsDBNull(7) && rdr.GetInt32(7) != 0;
            list.Add(new TradeDto(rdr.GetInt32(0), rdr.GetInt32(1), rdr.GetString(2), DateTime.Parse(rdr.GetString(3)), rdr.GetInt32(4), rdr.GetDecimal(5), rdr.GetDecimal(6), drp, created));
        }
        return list;
    }

    public List<(TradeDto trade, string ticker)> GetTradesWithTickerInRange(DateTime from, DateTime to)
    {
        var list = new List<(TradeDto, string)>();
        using var cmd = _conn.CreateCommand();
        cmd.Transaction = _transaction;
        cmd.CommandText = @"SELECT t.id, t.assetid, t.side, t.tradedate, t.quantity, t.priceaud, t.brokerageaud, t.drp, t.createdat, a.ticker 
FROM trade t JOIN asset a ON a.id = t.assetid 
WHERE t.tradedate >= $from AND t.tradedate <= $to ORDER BY t.tradedate ASC;";
        cmd.Parameters.AddWithValue("$from", from.ToString("yyyy-MM-dd"));
        cmd.Parameters.AddWithValue("$to", to.ToString("yyyy-MM-dd"));
        using var rdr = cmd.ExecuteReader();
        while (rdr.Read())
        {
            var created = rdr.IsDBNull(8) ? DateTime.UtcNow : DateTime.Parse(rdr.GetString(8));
            var drp = !rdr.IsDBNull(7) && rdr.GetInt32(7) != 0;
            var trade = new TradeDto(rdr.GetInt32(0), rdr.GetInt32(1), rdr.GetString(2), DateTime.Parse(rdr.GetString(3)), rdr.GetInt32(4), rdr.GetDecimal(5), rdr.GetDecimal(6), drp, created);
            var ticker = rdr.GetString(9);
            list.Add((trade, ticker));
        }
        return list;
    }

    public List<AllocationDto> GetAllocationsForSellTxn(int sellTxnId)
    {
        var list = new List<AllocationDto>();
        using var cmd = _conn.CreateCommand();
        cmd.Transaction = _transaction;
        cmd.CommandText = "SELECT id, selltxnid, lotid, qtyused FROM allocation WHERE selltxnid = $selltxnid ORDER BY id ASC;";
        cmd.Parameters.AddWithValue("$selltxnid", sellTxnId);
        using var rdr = cmd.ExecuteReader();
        while (rdr.Read())
        {
            list.Add(new AllocationDto(rdr.GetInt32(0), rdr.GetInt32(1), rdr.GetInt32(2), rdr.GetInt32(3)));
        }
        return list;
    }

    public void Dispose()
    {
        if (_disposed) return;
        try
        {
            _logger.LogDebug("Disposing repository and closing database connection");
            _transaction?.Dispose();
            _conn?.Dispose();
            _logger.LogInformation("Repository disposed successfully");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error disposing repository");
        }
        finally
        {
            _disposed = true;
        }
    }

    // Delete a trade and revert any allocations/lots created by it.
    public void DeleteTradeAndRevertAllocations(int tradeId)
    {
        // Ensure we have a transaction before executing any commands so command.Transaction is assigned
        var mustCommit = false;
        if (_transaction == null)
        {
            _transaction = _conn.BeginTransaction();
            mustCommit = true;
        }

        using var cmd = _conn.CreateCommand();
        cmd.Transaction = _transaction;
        try
        {
            // Determine side of trade
            cmd.CommandText = "SELECT side FROM trade WHERE id = $id LIMIT 1;";
            cmd.Parameters.AddWithValue("$id", tradeId);
            var sideObj = cmd.ExecuteScalar();
            if (sideObj == null)
            {
                if (mustCommit)
                {
                    _transaction?.Commit();
                    _transaction?.Dispose();
                    _transaction = null;
                }
                return; // nothing to do
            }
            var side = sideObj.ToString();

            if (string.Equals(side, "SELL", StringComparison.OrdinalIgnoreCase))
            {
                // For sell trades: find allocations, restore lot qtyopen, delete allocations
                cmd.Parameters.Clear();
                cmd.CommandText = "SELECT lotid, qtyused FROM allocation WHERE selltxnid = $id;";
                cmd.Parameters.AddWithValue("$id", tradeId);
                using var rdr = cmd.ExecuteReader();
                var allocations = new System.Collections.Generic.List<(int lotId, int qty)>();
                while (rdr.Read())
                {
                    allocations.Add((rdr.GetInt32(0), rdr.GetInt32(1)));
                }
                rdr.Close();

                foreach (var a in allocations)
                {
                    // restore lot qtyopen
                    cmd.Parameters.Clear();
                    cmd.CommandText = "UPDATE lot SET qtyopen = qtyopen + $qty WHERE id = $id;";
                    cmd.Parameters.AddWithValue("$qty", a.qty);
                    cmd.Parameters.AddWithValue("$id", a.lotId);
                    cmd.ExecuteNonQuery();
                }

                // delete allocations
                cmd.Parameters.Clear();
                cmd.CommandText = "DELETE FROM allocation WHERE selltxnid = $id;";
                cmd.Parameters.AddWithValue("$id", tradeId);
                cmd.ExecuteNonQuery();
            }
            else if (string.Equals(side, "BUY", StringComparison.OrdinalIgnoreCase))
            {
                // For buy trades: delete lot(s) created by this buy trade (assumes one lot per buy)
                cmd.Parameters.Clear();
                cmd.CommandText = "DELETE FROM lot WHERE buytxnid = $id;";
                cmd.Parameters.AddWithValue("$id", tradeId);
                cmd.ExecuteNonQuery();
            }

            // Finally delete the trade row
            cmd.Parameters.Clear();
            cmd.CommandText = "DELETE FROM trade WHERE id = $id;";
            cmd.Parameters.AddWithValue("$id", tradeId);
            cmd.ExecuteNonQuery();

            if (mustCommit)
            {
                _transaction?.Commit();
                _transaction?.Dispose();
                _transaction = null;
            }
        }
        catch
        {
            if (_transaction != null)
            {
                _transaction.Rollback();
                _transaction.Dispose();
                _transaction = null;
            }
            throw;
        }
    }
}
