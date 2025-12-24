using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace ShareTracker.Logic
{
    /// <summary>
    /// Importer for simple CSV format with direct columns
    /// Expected format: Date, Side, Ticker, Quantity, Price, Brokerage
    /// </summary>
    public class SimpleBrokerImporter : IBrokerImporter
    {
        public string ImporterName => "Simple CSV Format";
        public string FormatDescription => "Simple CSV with columns: Date, Side, Ticker, Quantity, Price, Brokerage";

        private const string DateColumnName = "Date";
        private const string SideColumnName = "Side";
        private const string TickerColumnName = "Ticker";
        private const string QuantityColumnName = "Quantity";
        private const string PriceColumnName = "Price";
        private const string BrokerageColumnName = "Brokerage";

        public List<ImportPreviewRow> ParsePreviewFromFile(string path)
        {
            var results = new List<ImportPreviewRow>();
            using var sr = new StreamReader(path);
            string? headerLine = sr.ReadLine();
            if (headerLine == null) return results;
            
            var headers = ParseCsvLine(headerLine);
            int dateIdx = Array.IndexOf(headers, DateColumnName);
            int sideIdx = Array.IndexOf(headers, SideColumnName);
            int tickerIdx = Array.IndexOf(headers, TickerColumnName);
            int quantityIdx = Array.IndexOf(headers, QuantityColumnName);
            int priceIdx = Array.IndexOf(headers, PriceColumnName);
            int brokerageIdx = Array.IndexOf(headers, BrokerageColumnName);

            if (dateIdx < 0 || sideIdx < 0 || tickerIdx < 0 || quantityIdx < 0 || priceIdx < 0)
            {
                results.Add(new ImportPreviewRow(1, null, null, null, null, null, 
                    $"Missing required columns. Expected: {DateColumnName}, {SideColumnName}, {TickerColumnName}, {QuantityColumnName}, {PriceColumnName}"));
                return results;
            }

            string? line;
            int row = 1;
            while ((line = sr.ReadLine()) != null)
            {
                row++;
                try
                {
                    var cols = ParseCsvLine(line);
                    
                    // Validate required column existence
                    if (dateIdx >= cols.Length || sideIdx >= cols.Length || tickerIdx >= cols.Length || 
                        quantityIdx >= cols.Length || priceIdx >= cols.Length)
                    {
                        results.Add(new ImportPreviewRow(row, null, null, null, null, null, "Missing required columns on row"));
                        continue;
                    }

                    // Parse date
                    var dateText = cols[dateIdx];
                    if (!DateTime.TryParse(dateText, out var date))
                    {
                        results.Add(new ImportPreviewRow(row, null, null, null, null, null, $"Invalid date: {dateText}"));
                        continue;
                    }

                    // Parse side
                    var sideText = cols[sideIdx].Trim().ToUpperInvariant();
                    if (sideText != "B" && sideText != "S" && sideText != "BUY" && sideText != "SELL")
                    {
                        results.Add(new ImportPreviewRow(row, date, null, null, null, null, $"Invalid side: {sideText}. Expected B/S or BUY/SELL"));
                        continue;
                    }
                    char side = sideText[0]; // B or S

                    // Parse ticker
                    var ticker = cols[tickerIdx].Trim().ToUpperInvariant();
                    if (string.IsNullOrWhiteSpace(ticker))
                    {
                        results.Add(new ImportPreviewRow(row, date, side, null, null, null, "Ticker is required"));
                        continue;
                    }

                    // Parse quantity
                    var quantityText = cols[quantityIdx].Trim();
                    if (!int.TryParse(quantityText, out var quantity) || quantity <= 0)
                    {
                        results.Add(new ImportPreviewRow(row, date, side, ticker, null, null, $"Invalid quantity: {quantityText}"));
                        continue;
                    }

                    // Parse price
                    var priceText = cols[priceIdx].Trim().Replace(",", "");
                    if (!decimal.TryParse(priceText, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var price) || price <= 0)
                    {
                        results.Add(new ImportPreviewRow(row, date, side, ticker, quantity, null, $"Invalid price: {priceText}"));
                        continue;
                    }

                    // Success
                    results.Add(new ImportPreviewRow(row, date, side, ticker, quantity, price, null));
                }
                catch (Exception ex)
                {
                    results.Add(new ImportPreviewRow(row, null, null, null, null, null, ex.Message));
                }
            }
            return results;
        }

        public async Task<List<ImportResult>> ImportFromFileAsync(string path, ShareService service, decimal defaultBrokerage = 29.95m)
        {
            if (service == null) throw new ArgumentNullException(nameof(service));
            
            var results = new List<ImportResult>();
            using var sr = new StreamReader(path);
            string? headerLine = sr.ReadLine();
            if (headerLine == null) throw new InvalidDataException("CSV file is empty");
            
            var headers = ParseCsvLine(headerLine);
            int dateIdx = Array.IndexOf(headers, DateColumnName);
            int sideIdx = Array.IndexOf(headers, SideColumnName);
            int tickerIdx = Array.IndexOf(headers, TickerColumnName);
            int quantityIdx = Array.IndexOf(headers, QuantityColumnName);
            int priceIdx = Array.IndexOf(headers, PriceColumnName);
            int brokerageIdx = Array.IndexOf(headers, BrokerageColumnName);

            if (dateIdx < 0 || sideIdx < 0 || tickerIdx < 0 || quantityIdx < 0 || priceIdx < 0)
            {
                throw new InvalidDataException($"CSV must contain required columns: {DateColumnName}, {SideColumnName}, {TickerColumnName}, {QuantityColumnName}, {PriceColumnName}");
            }

            string? line;
            int row = 1;
            while ((line = sr.ReadLine()) != null)
            {
                row++;
                try
                {
                    var cols = ParseCsvLine(line);
                    
                    // Validate required column existence
                    if (dateIdx >= cols.Length || sideIdx >= cols.Length || tickerIdx >= cols.Length || 
                        quantityIdx >= cols.Length || priceIdx >= cols.Length)
                    {
                        results.Add(new ImportResult(row, false, null, "Missing required columns on row"));
                        continue;
                    }

                    // Parse date
                    var dateText = cols[dateIdx];
                    if (!DateTime.TryParse(dateText, out var date))
                    {
                        results.Add(new ImportResult(row, false, null, $"Invalid date: {dateText}"));
                        continue;
                    }

                    // Parse side
                    var sideText = cols[sideIdx].Trim().ToUpperInvariant();
                    if (sideText != "B" && sideText != "S" && sideText != "BUY" && sideText != "SELL")
                    {
                        results.Add(new ImportResult(row, false, null, $"Invalid side: {sideText}. Expected B/S or BUY/SELL"));
                        continue;
                    }
                    char side = sideText[0]; // B or S

                    // Parse ticker
                    var ticker = cols[tickerIdx].Trim().ToUpperInvariant();
                    if (string.IsNullOrWhiteSpace(ticker))
                    {
                        results.Add(new ImportResult(row, false, null, "Ticker is required"));
                        continue;
                    }

                    // Parse quantity
                    var quantityText = cols[quantityIdx].Trim();
                    if (!int.TryParse(quantityText, out var quantity) || quantity <= 0)
                    {
                        results.Add(new ImportResult(row, false, null, $"Invalid quantity: {quantityText}"));
                        continue;
                    }

                    // Parse price
                    var priceText = cols[priceIdx].Trim().Replace(",", "");
                    if (!decimal.TryParse(priceText, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var price) || price <= 0)
                    {
                        results.Add(new ImportResult(row, false, null, $"Invalid price: {priceText}"));
                        continue;
                    }

                    // Parse brokerage (optional - use default if not present or invalid)
                    decimal brokerage = defaultBrokerage;
                    if (brokerageIdx >= 0 && brokerageIdx < cols.Length)
                    {
                        var brokerageText = cols[brokerageIdx].Trim().Replace(",", "");
                        if (decimal.TryParse(brokerageText, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var parsedBrokerage) && parsedBrokerage >= 0)
                        {
                            brokerage = parsedBrokerage;
                        }
                    }

                    // Execute trade
                    int tradeId;
                    if (side == 'B')
                    {
                        tradeId = await service.BuyAsync(ticker, date, quantity, price, brokerage);
                    }
                    else
                    {
                        tradeId = await service.SellAsync(ticker, date, quantity, price, brokerage);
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
