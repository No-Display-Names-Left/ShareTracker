using System;

namespace ShareTracker.Logic
{
    public interface IPriceProvider
    {
        /// <summary>
        /// Asynchronously return latest price for given ticker or null if unavailable.
        /// </summary>
        System.Threading.Tasks.Task<decimal?> GetLatestPriceAsync(string ticker, System.Threading.CancellationToken cancellationToken = default);

        /// <summary>
        /// Asynchronously return latest prices for the provided tickers in a single operation where possible.
        /// Implementations should attempt a single network call when supported.
        /// </summary>
        System.Threading.Tasks.Task<System.Collections.Generic.IDictionary<string, decimal?>> GetLatestPricesAsync(System.Collections.Generic.IEnumerable<string> tickers, System.Threading.CancellationToken cancellationToken = default);

        /// <summary>
        /// Asynchronously return the end-of-day close price for the given ticker on the specified date (local date).
        /// Return null if unavailable.
        /// </summary>
        System.Threading.Tasks.Task<decimal?> GetEndOfDayPriceAsync(string ticker, DateTime date, System.Threading.CancellationToken cancellationToken = default);
    }
}
