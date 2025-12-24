using System;
using System.Collections.Generic;

namespace ShareTracker.Logic
{
    /// <summary>
    /// Interface for importing trades from broker CSV files
    /// </summary>
    public interface IBrokerImporter
    {
        /// <summary>
        /// Parse and preview trades from a CSV file without importing
        /// </summary>
        /// <param name="path">Path to the CSV file</param>
        /// <returns>List of preview rows with parsed trade data or errors</returns>
        List<ImportPreviewRow> ParsePreviewFromFile(string path);

        /// <summary>
        /// Import trades from a CSV file into the system (synchronous compatibility wrapper)
        /// </summary>
        /// <param name="path">Path to the CSV file</param>
        /// <param name="service">ShareService to create trades</param>
        /// <param name="defaultBrokerage">Default brokerage fee if not specified in CSV</param>
        /// <returns>List of import results indicating success or failure for each row</returns>
        // Backwards-compatible synchronous import
        //List<ImportResult> ImportFromFile(string path, ShareService service, decimal defaultBrokerage = 29.95m);

        /// <summary>
        /// Async version of import for callers that can await
        /// </summary>
        System.Threading.Tasks.Task<List<ImportResult>> ImportFromFileAsync(string path, ShareService service, decimal defaultBrokerage = 29.95m);

        /// <summary>
        /// Get a human-readable name for this importer
        /// </summary>
        string ImporterName { get; }

        /// <summary>
        /// Get a description of the expected CSV format
        /// </summary>
        string FormatDescription { get; }
    }

    /// <summary>
    /// Represents a preview of a single trade row from CSV import
    /// </summary>
    public record ImportPreviewRow(int Row, DateTime? Date, char? Side, string? Ticker, int? Quantity, decimal? Price, string? Error);

    /// <summary>
    /// Represents the result of importing a single trade row
    /// </summary>
    public record ImportResult(int Row, bool Success, int? TradeId, string? Error);
}
