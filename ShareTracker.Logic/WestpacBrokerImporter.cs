using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace ShareTracker.Logic
{
    /// <summary>
    /// Importer for Westpac broker statement CSV format
    /// Expected format: Date, Reference, Type, Detail, Debit, Credit, Balance columns
    /// Detail column format: "B 100 BHP @ 45.50" or "S 1000 CBA @ 125.30"
    /// </summary>
    public class WestpacBrokerImporter : IBrokerImporter
    {
        public string ImporterName => "Westpac Broker Statement";
        public string FormatDescription => "Westpac CSV format with Date, Type, and Detail columns. Detail format: 'B 100 BHP @ 45.50'";

        private const string DateColumnName = "Date";
        private const string DetailsColumnName = "Detail";
        private const string TypeColumnName = "Type";

        // Details expected format: S or B, quantity, ticker, price
        // Examples: "B 100 ABC 1.23", "S,50,XYZ,12.34" or "S 1000 GHY @ 0.602080"
        // Allow an optional '@' separator between ticker and price.
        private static readonly Regex _details = new(@"^\s*([SB])\s*[, ]?\s*(\d+)\s+([A-Z0-9\.\-]+)(?:\s*@\s*|\s+)([\d,\.]+)\s*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public List<ImportPreviewRow> ParsePreviewFromFile(string path)
        {
            var results = new List<ImportPreviewRow>();
            using var sr = new StreamReader(path);
            string? headerLine = sr.ReadLine();
            if (headerLine == null) return results;
            var headers = ParseCsvLine(headerLine);
            int dateIdx = Array.IndexOf(headers, DateColumnName);
            int detailsIdx = Array.IndexOf(headers, DetailsColumnName);
            int typeIdx = Array.IndexOf(headers, TypeColumnName);

            string? line;
            int row = 1;
            while ((line = sr.ReadLine()) != null)
            {
                row++;
                try
                {
                    var cols = ParseCsvLine(line);
                    if (dateIdx >= cols.Length || detailsIdx >= cols.Length)
                    {
                        results.Add(new ImportPreviewRow(row, null, null, null, null, null, "Missing expected columns on row"));
                        continue;
                    }
                    // If a Type column exists only process rows where Type == "Contract". Skip Receipt rows.
                    if (typeIdx >= 0)
                    {
                        var typeVal = cols.Length > typeIdx ? cols[typeIdx]?.Trim() : null;
                        if (string.IsNullOrEmpty(typeVal) || !string.Equals(typeVal, "Contract", StringComparison.OrdinalIgnoreCase))
                        {
                            // skip rows that are not contract entries (also skips Receipt)
                            continue;
                        }
                    }
                    var dateText = cols[dateIdx];
                    var detailsText = cols[detailsIdx];

                    if (!DateTime.TryParse(dateText, out var date))
                    {
                        results.Add(new ImportPreviewRow(row, null, null, null, null, null, $"Invalid date: {dateText}"));
                        continue;
                    }

                    var tok = TokenizeDetails(detailsText);
                    if (tok == null)
                    {
                        results.Add(new ImportPreviewRow(row, date, null, null, null, null, $"Details field could not be parsed: '{detailsText}'"));
                        continue;
                    }

                    results.Add(new ImportPreviewRow(row, date, tok.Value.side, tok.Value.quantity > 0 ? tok.Value.ticker : null, tok.Value.quantity, tok.Value.price, null));
                }
                catch (Exception ex)
                {
                    results.Add(new ImportPreviewRow(row, null, null, null, null, null, ex.Message));
                }
            }
            return results;
        }

        // Backwards-compatible synchronous wrapper
        public List<ImportResult> ImportFromFile(string path, ShareService service, decimal defaultBrokerage = 29.95m)
        {
            return ImportFromFileAsync(path, service, defaultBrokerage).GetAwaiter().GetResult();
        }

        public async System.Threading.Tasks.Task<List<ImportResult>> ImportFromFileAsync(string path, ShareService service, decimal defaultBrokerage = 29.95m)
        {
            if (service == null) throw new ArgumentNullException(nameof(service));
            var results = new List<ImportResult>();
            using var sr = new StreamReader(path);
            string? headerLine = sr.ReadLine();
            if (headerLine == null) throw new InvalidDataException("CSV file is empty");
            var headers = ParseCsvLine(headerLine);
            int dateIdx = Array.IndexOf(headers, DateColumnName);
            int detailsIdx = Array.IndexOf(headers, DetailsColumnName);
            int typeIdx = Array.IndexOf(headers, TypeColumnName);
            if (dateIdx < 0 || detailsIdx < 0)
                throw new InvalidDataException($"CSV must contain columns '{DateColumnName}' and '{DetailsColumnName}'");

            string? line;
            int row = 1;
            while ((line = sr.ReadLine()) != null)
            {
                row++;
                try
                {
                    var cols = ParseCsvLine(line);
                    if (dateIdx >= cols.Length || detailsIdx >= cols.Length)
                    {
                        results.Add(new ImportResult(row, false, null, "Missing expected columns on row"));
                        continue;
                    }
                    // If a Type column exists only import rows where Type == "Contract". Skip Receipt rows.
                    if (typeIdx >= 0)
                    {
                        var typeVal = cols.Length > typeIdx ? cols[typeIdx]?.Trim() : null;
                        if (string.IsNullOrEmpty(typeVal) || !string.Equals(typeVal, "Contract", StringComparison.OrdinalIgnoreCase))
                        {
                            // skip rows that are not contract entries (also skips Receipt)
                            continue;
                        }
                    }
                    var dateText = cols[dateIdx];
                    var detailsText = cols[detailsIdx];

                    if (!DateTime.TryParse(dateText, out var date))
                    {
                        results.Add(new ImportResult(row, false, null, $"Invalid date: {dateText}"));
                        continue;
                    }

                    var m = _details.Match(detailsText);
                    if (!m.Success)
                    {
                        results.Add(new ImportResult(row, false, null, $"Details field could not be parsed: '{detailsText}'"));
                        continue;
                    }

                    var sideChar = m.Groups[1].Value.ToUpperInvariant();
                    var qtyText = m.Groups[2].Value;
                    var ticker = m.Groups[3].Value.ToUpperInvariant();
                    var priceText = m.Groups[4].Value.Replace(",", "");

                    if (!int.TryParse(qtyText, out var qty))
                    {
                        results.Add(new ImportResult(row, false, null, $"Invalid quantity: {qtyText}"));
                        continue;
                    }
                    if (!decimal.TryParse(priceText, out var price))
                    {
                        results.Add(new ImportResult(row, false, null, $"Invalid price: {priceText}"));
                        continue;
                    }

                    int tradeId;
                    if (sideChar == "B")
                    {
                        tradeId = await service.BuyAsync(ticker, date, qty, price, defaultBrokerage, System.Threading.CancellationToken.None).ConfigureAwait(false);
                    }
                    else
                    {
                        tradeId = await service.SellAsync(ticker, date, qty, price, defaultBrokerage, System.Threading.CancellationToken.None).ConfigureAwait(false);
                    }

                    results.Add(new ImportResult(row, true, tradeId, null));
                }
                catch (Exception ex)
                {
                    results.Add(new ImportResult(row, false, null, ex.Message));
                }
            }

            return results;
        }

        private static (char side, int quantity, string ticker, decimal price)? TokenizeDetails(string details)
        {
            if (string.IsNullOrWhiteSpace(details)) return null;
            var s = details.Trim();
            // normalize commas to spaces
            s = s.Replace(',', ' ');
            var parts = s.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 3)
            {
                var sideChar = char.ToUpperInvariant(parts[0][0]);
                if (sideChar != 'B' && sideChar != 'S') return null;
                // parts may be: B 100 ABC 1.23 OR B,100,ABC,1.23 OR S 1000 GHY @ 0.602080
                // find quantity at index 1 (common) then find price as last numeric-looking token
                if (!int.TryParse(parts[1], out var qty)) return null;

                // find price token from the end
                int priceIndex = -1;
                decimal priceVal = 0m;
                for (int i = parts.Length - 1; i >= 2; i--)
                {
                    var candidate = parts[i].Replace(",", "");
                    if (decimal.TryParse(candidate, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out priceVal))
                    {
                        priceIndex = i;
                        break;
                    }
                }
                if (priceIndex < 0) return null;

                // ticker is the tokens between qty (index 1) and priceIndex
                var tickerTokens = parts[(1 + 1)..priceIndex];
                // remove any standalone '@' tokens
                var tickerFiltered = System.Linq.Enumerable.Where(tickerTokens, t => t != "@");
                var ticker = string.Join(" ", tickerFiltered).ToUpperInvariant();
                if (string.IsNullOrWhiteSpace(ticker)) return null;

                return (sideChar, qty, ticker, priceVal);
            }

            // fallback to regex
            var m = _details.Match(details);
            if (!m.Success) return null;
            var sChar = char.ToUpperInvariant(m.Groups[1].Value[0]);
            if (!int.TryParse(m.Groups[2].Value, out var q2)) return null;
            var tk = m.Groups[3].Value.ToUpperInvariant();
            var pTxt = m.Groups[4].Value.Replace(",", "");
            if (!decimal.TryParse(pTxt, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var p2)) return null;
            return (sChar, q2, tk, p2);
        }

        private static string[] ParseCsvLine(string line)
        {
            var fields = new List<string>();
            var sb = new StringBuilder();
            bool inQuotes = false;
            for (int i = 0; i < line.Length; i++)
            {
                var c = line[i];
                if (inQuotes)
                {
                    if (c == '"')
                    {
                        // double quote escape
                        if (i + 1 < line.Length && line[i + 1] == '"')
                        {
                            sb.Append('"');
                            i++; // skip next
                        }
                        else
                        {
                            inQuotes = false;
                        }
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }
                else
                {
                    if (c == '"')
                    {
                        inQuotes = true;
                    }
                    else if (c == ',')
                    {
                        fields.Add(sb.ToString());
                        sb.Clear();
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }
            }
            fields.Add(sb.ToString());
            // Trim spaces from unquoted fields
            for (int i = 0; i < fields.Count; i++) fields[i] = fields[i].Trim();
            return fields.ToArray();
        }
    }
}
