using System;
using System.Net.Http;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace ShareTracker.Logic
{
    // Very small Yahoo finance JSON pull for quote summary -> regularMarketPrice
    // This is intentionally simple for a hobby app; no retries/caching implemented here.
    public class YahooPriceProvider : IPriceProvider
    {
        private readonly HttpClient _http = new HttpClient();
        private readonly ILogger<YahooPriceProvider>? _logger;

        public YahooPriceProvider(ILogger<YahooPriceProvider>? logger = null)
        {
            _logger = logger;
        }

        public decimal? GetLatestPrice(string ticker)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(ticker)) return null;
                // Yahoo expects tickers like BHP.AX for ASX; assume user uses plain ticker and append .AX
                var q = ticker.Contains(".") ? ticker : ticker + ".AX";
                var uri = $"https://query1.finance.yahoo.com/v7/finance/quote?symbols={Uri.EscapeDataString(q)}";
                var res = _http.GetStringAsync(uri).GetAwaiter().GetResult();
                using var doc = JsonDocument.Parse(res);
                var root = doc.RootElement;
                if (root.TryGetProperty("quoteResponse", out var qr) && qr.TryGetProperty("result", out var arr) && arr.GetArrayLength() > 0)
                {
                    var itm = arr[0];
                    if (itm.TryGetProperty("regularMarketPrice", out var p) && p.ValueKind == JsonValueKind.Number)
                    {
                        return p.GetDecimal();
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Yahoo price lookup failed for {Ticker}", ticker);
            }
            return null;
        }

        public async System.Threading.Tasks.Task<decimal?> GetLatestPriceAsync(string ticker, System.Threading.CancellationToken cancellationToken = default)
        {
            return await System.Threading.Tasks.Task.Run(() => GetLatestPrice(ticker), cancellationToken).ConfigureAwait(false);
        }

        public System.Collections.Generic.IDictionary<string, decimal?> GetLatestPrices(System.Collections.Generic.IEnumerable<string> tickers)
        {
            var dict = new System.Collections.Generic.Dictionary<string, decimal?>();
            try
            {
                var list = new System.Collections.Generic.List<string>();
                foreach (var t in tickers)
                {
                    if (string.IsNullOrWhiteSpace(t)) continue;
                    list.Add(t.Contains(".") ? t : t + ".AX");
                }
                if (list.Count == 0) return dict;
                var joined = string.Join(',', list);
                var uri = $"https://query1.finance.yahoo.com/v7/finance/quote?symbols={Uri.EscapeDataString(joined)}";
                var res = _http.GetStringAsync(uri).GetAwaiter().GetResult();
                using var doc = JsonDocument.Parse(res);
                var root = doc.RootElement;
                if (root.TryGetProperty("quoteResponse", out var qr) && qr.TryGetProperty("result", out var arr))
                {
                    foreach (var itm in arr.EnumerateArray())
                    {
                        try
                        {
                            var symbol = itm.GetProperty("symbol").GetString() ?? "";
                            decimal? price = null;
                            if (itm.TryGetProperty("regularMarketPrice", out var p) && p.ValueKind == JsonValueKind.Number)
                                price = p.GetDecimal();
                            // normalize symbol back to input shape (strip .AX)
                            var key = symbol.EndsWith(".AX") ? symbol.Substring(0, symbol.Length - 3) : symbol;
                            dict[key] = price;
                        }
                        catch { }
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Yahoo bulk price lookup failed");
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
                // Yahoo provides historical data through a different endpoint; use chart with period1/period2 covering the date
                var from = new DateTimeOffset(date.Date).ToUnixTimeSeconds();
                var to = new DateTimeOffset(date.Date.AddDays(1)).ToUnixTimeSeconds();
                var uri = $"https://query1.finance.yahoo.com/v8/finance/chart/{Uri.EscapeDataString(q)}?period1={from}&period2={to}&interval=1d";
                var res = _http.GetStringAsync(uri).GetAwaiter().GetResult();
                using var doc = JsonDocument.Parse(res);
                var root = doc.RootElement;
                if (root.TryGetProperty("chart", out var chart) && chart.TryGetProperty("result", out var result) && result.GetArrayLength() > 0)
                {
                    var first = result[0];
                    if (first.TryGetProperty("indicators", out var ind) && ind.TryGetProperty("adjclose", out var adj))
                    {
                        // try alternative path
                    }
                    if (first.TryGetProperty("indicators", out var ind2) && ind2.TryGetProperty("quote", out var quote))
                    {
                        var qarr = quote[0];
                        if (qarr.TryGetProperty("close", out var closes) && closes.ValueKind == JsonValueKind.Array && closes.GetArrayLength() > 0)
                        {
                            var c = closes[0];
                            if (c.ValueKind == JsonValueKind.Number) return c.GetDecimal();
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Yahoo GetEndOfDayPrice failed for {Ticker} on {Date}", ticker, date);
            }
            return null;
        }

        public async System.Threading.Tasks.Task<decimal?> GetEndOfDayPriceAsync(string ticker, DateTime date, System.Threading.CancellationToken cancellationToken = default)
        {
            return await System.Threading.Tasks.Task.Run(() => GetEndOfDayPrice(ticker, date), cancellationToken).ConfigureAwait(false);
        }
    }
}
