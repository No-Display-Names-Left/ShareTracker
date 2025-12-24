using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Microsoft.Extensions.Logging;
using YahooFinanceApi;

namespace ShareTracker.Logic
{
    // Provider that uses the YahooFinanceApi NuGet package for multi-symbol quotes.
    public class YahooFinanceApiProvider : IPriceProvider
    {
        private readonly ILogger<YahooFinanceApiProvider>? _logger;

        public YahooFinanceApiProvider(ILogger<YahooFinanceApiProvider>? logger = null)
        {
            _logger = logger;
        }

        public decimal? GetLatestPrice(string ticker)
        {
            try
            {
                var dict = GetLatestPricesAsync(new[] { ticker }).GetAwaiter().GetResult();
                if (dict != null && dict.TryGetValue(ticker, out var v)) return v;
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "YahooFinanceApiProvider GetLatestPrice failed for {Ticker}", ticker);
            }
            return null;
        }

        public async System.Threading.Tasks.Task<decimal?> GetLatestPriceAsync(string ticker, System.Threading.CancellationToken cancellationToken = default)
        {
            var dict = await GetLatestPricesAsync(new[] { ticker }, cancellationToken).ConfigureAwait(false);
            if (dict != null && dict.TryGetValue(ticker, out var v)) return v;
            return null;
        }

        public IDictionary<string, decimal?> GetLatestPrices(IEnumerable<string> tickers)
        {
            var result = new Dictionary<string, decimal?>();
            try
            {
                var inputs = tickers?.ToArray() ?? Array.Empty<string>();
                foreach (var t in inputs) result[t] = null;

                var symbols = inputs
                    .Where(t => !string.IsNullOrWhiteSpace(t))
                    .Select(t => t.Contains('.') ? t : t + ".AX")
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray();

                if (symbols.Length == 0) return result;

                // Query via YahooFinanceApi package
                var quotes = GetLatestPricesAsync(symbols).GetAwaiter().GetResult();
                foreach (var t in inputs)
                {
                    if (quotes != null && quotes.TryGetValue(t, out var val) && val.HasValue)
                        result[t] = val.Value;
                    else
                        result[t] = null;
                }
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "YahooFinanceApiProvider GetLatestPrices failed");
                // return mapping with nulls
                foreach (var t in tickers) result[t] = null;
            }
            return result;
        }

        public async System.Threading.Tasks.Task<System.Collections.Generic.IDictionary<string, decimal?>> GetLatestPricesAsync(System.Collections.Generic.IEnumerable<string> tickers, System.Threading.CancellationToken cancellationToken = default)
        {
            var result = new Dictionary<string, decimal?>();
            try
            {
                var inputs = tickers?.ToArray() ?? Array.Empty<string>();
                foreach (var t in inputs) result[t] = null;

                var symbols = inputs
                    .Where(t => !string.IsNullOrWhiteSpace(t))
                    .Select(t => t.Contains('.') ? t : t + ".AX")
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray();

                if (symbols.Length == 0) return result;

                // perform a single query with cancellation support
                var quotes = await Yahoo.Symbols(symbols).QueryAsync().ConfigureAwait(false);

                foreach (var t in inputs)
                {
                    var sym = t.Contains('.') ? t : t + ".AX";
                    if (quotes != null && quotes.TryGetValue(sym, out var secObj) && secObj != null)
                    {
                        var price = ExtractPriceFromSecurity(secObj);
                        result[t] = price;
                    }
                    else
                    {
                        result[t] = null;
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "YahooFinanceApiProvider GetLatestPricesAsync failed");
                foreach (var t in tickers) result[t] = null;
            }
            return result;
        }

        public decimal? GetEndOfDayPrice(string ticker, DateTime date)
        {
            // The YahooFinanceApi package focuses on quotes; reuse the direct HTTP implementation for historical EOD prices.
            try
            {
                var direct = new YahooPriceProvider(_logger as ILogger<YahooPriceProvider>);
                return direct.GetEndOfDayPrice(ticker, date);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "YahooFinanceApiProvider GetEndOfDayPrice fallback failed for {Ticker} on {Date}", ticker, date);
                return null;
            }
        }

        public async System.Threading.Tasks.Task<decimal?> GetEndOfDayPriceAsync(string ticker, DateTime date, System.Threading.CancellationToken cancellationToken = default)
        {
            try
            {
                var direct = new YahooPriceProvider(_logger as ILogger<YahooPriceProvider>);
                return await System.Threading.Tasks.Task.Run(() => direct.GetEndOfDayPrice(ticker, date), cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "YahooFinanceApiProvider GetEndOfDayPriceAsync fallback failed for {Ticker} on {Date}", ticker, date);
                return null;
            }
        }

        private decimal? ExtractPriceFromSecurity(object secObj)
        {
            if (secObj == null) return null;
            try
            {
                var type = secObj.GetType();
                // try common property names
                var propNames = new[] { "RegularMarketPrice", "RegularMarketOpen", "RegularMarketPreviousClose", "Price", "LastPrice" };
                foreach (var name in propNames)
                {
                    var p = type.GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
                    if (p != null)
                    {
                        var val = p.GetValue(secObj);
                        if (val is decimal dm) return dm;
                        if (val is double db) return Convert.ToDecimal(db);
                        if (val is float f) return Convert.ToDecimal(f);
                        if (val is long l) return Convert.ToDecimal(l);
                        if (val is string s && decimal.TryParse(s, out var d)) return d;
                    }
                }

                // try indexer-like access for dynamic objects (check for property FinalPrice)
                var pFinal = type.GetProperty("FinalPrice", BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
                if (pFinal != null)
                {
                    var v = pFinal.GetValue(secObj);
                    if (v is decimal dv) return dv;
                    if (v is double dd) return Convert.ToDecimal(dd);
                }
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "Failed to extract price from security object");
            }
            return null;
        }
    }
}
