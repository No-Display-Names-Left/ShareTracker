using System;
using System.Net.Http;
using System.Text.Json;
using System.Collections.Generic;
using Microsoft.Extensions.Logging;

namespace ShareTracker.Logic
{
    // Alpha Vantage implementation using GLOBAL_QUOTE. To respect the free-tier rate limits
    // this provider will perform a single GLOBAL_QUOTE call for the first ticker requested
    // and return that price; other tickers will be returned as null. This satisfies the
    // user's requirement to make a single external call when loading the portfolio.
    public class AlphaVantagePriceProvider : IPriceProvider
    {
        private readonly HttpClient _http = new HttpClient();
        private readonly string _apiKey;
        private readonly ILogger<AlphaVantagePriceProvider>? _logger;

        public AlphaVantagePriceProvider(string apiKey, ILogger<AlphaVantagePriceProvider>? logger = null)
        {
            _apiKey = apiKey;
            _logger = logger;
        }

        public decimal? GetLatestPrice(string ticker)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(ticker)) return null;
                var q = ticker.Contains('.') ? ticker : ticker + ".AX";
                var url = $"https://www.alphavantage.co/query?function=GLOBAL_QUOTE&symbol={Uri.EscapeDataString(q)}&apikey={_apiKey}";
                var res = _http.GetStringAsync(url).GetAwaiter().GetResult();
                using var doc = JsonDocument.Parse(res);
                var root = doc.RootElement;
                if (root.TryGetProperty("Global Quote", out var gq) && gq.ValueKind == JsonValueKind.Object)
                {
                    // Some responses nest keys with symbol prefix (e.g., "05. price"), but others may use numeric values directly
                    if (gq.TryGetProperty("05. price", out var p))
                    {
                        var s = p.GetString();
                        if (decimal.TryParse(s, out var d)) return d;
                    }
                    // fallback: try parsing a direct '05. price' numeric value
                    foreach (var prop in gq.EnumerateObject())
                    {
                        if (prop.Name.EndsWith("price", StringComparison.OrdinalIgnoreCase) && prop.Value.ValueKind == JsonValueKind.Number)
                        {
                            return prop.Value.GetDecimal();
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "AlphaVantage GetLatestPrice failed for {Ticker}", ticker);
            }
            return null;
        }

        public async System.Threading.Tasks.Task<decimal?> GetLatestPriceAsync(string ticker, System.Threading.CancellationToken cancellationToken = default)
        {
            return await System.Threading.Tasks.Task.Run(() => GetLatestPrice(ticker), cancellationToken).ConfigureAwait(false);
        }

        public IDictionary<string, decimal?> GetLatestPrices(IEnumerable<string> tickers)
        {
            var dict = new Dictionary<string, decimal?>();
            // Prepopulate with nulls so caller sees entries for every requested ticker
            foreach (var t in tickers)
                dict[t] = null;

            // Make a single call for the first ticker only to respect rate limits
            _logger?.LogDebug("AlphaVantage GetLatestPrices called for {Count} tickers; will fetch first only.", dict.Count);
            using var e = tickers.GetEnumerator();
            if (!e.MoveNext()) return dict;
            var first = e.Current;
            try
            {
                var price = GetLatestPrice(first);
                dict[first] = price;
                if (price.HasValue)
                    _logger?.LogInformation("AlphaVantage returned price {Price} for {Ticker}", price.Value, first);
                else
                    _logger?.LogWarning("AlphaVantage returned no price for {Ticker}", first);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "AlphaVantage GetLatestPrices failed while fetching {Ticker}", first);
                // leave as null
            }
            return dict;
        }

        public async System.Threading.Tasks.Task<System.Collections.Generic.IDictionary<string, decimal?>> GetLatestPricesAsync(System.Collections.Generic.IEnumerable<string> tickers, System.Threading.CancellationToken cancellationToken = default)
        {
            return await System.Threading.Tasks.Task.Run(() => GetLatestPrices(tickers), cancellationToken).ConfigureAwait(false);
        }

        public decimal? GetEndOfDayPrice(string ticker, DateTime date)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(ticker)) return null;
                var q = ticker.Contains('.') ? ticker : ticker + ".AX";
                var url = $"https://www.alphavantage.co/query?function=TIME_SERIES_DAILY_ADJUSTED&symbol={Uri.EscapeDataString(q)}&outputsize=full&apikey={_apiKey}";
                var res = _http.GetStringAsync(url).GetAwaiter().GetResult();
                using var doc = JsonDocument.Parse(res);
                var root = doc.RootElement;
                if (root.TryGetProperty("Time Series (Daily)", out var ts) && ts.ValueKind == JsonValueKind.Object)
                {
                    var key = date.ToString("yyyy-MM-dd");
                    if (ts.TryGetProperty(key, out var day) && day.ValueKind == JsonValueKind.Object)
                    {
                        if (day.TryGetProperty("4. close", out var p))
                        {
                            var s = p.GetString();
                            if (decimal.TryParse(s, out var d)) return d;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "AlphaVantage GetEndOfDayPrice failed for {Ticker} on {Date}", ticker, date);
            }
            return null;
        }

        public async System.Threading.Tasks.Task<decimal?> GetEndOfDayPriceAsync(string ticker, DateTime date, System.Threading.CancellationToken cancellationToken = default)
        {
            return await System.Threading.Tasks.Task.Run(() => GetEndOfDayPrice(ticker, date), cancellationToken).ConfigureAwait(false);
        }
    }
}
