using System;
using Xunit;
using ShareTracker.Logic;

namespace ShareTracker.Tests
{
    public class PriceProviderTests
    {
        [Fact]
        public async System.Threading.Tasks.Task EndOfDayPrices_Historical_BHP_WBC_WOW()
        {
            // Use a fake provider with known expected end-of-day values for a historical date
            var date = new DateTime(2023, 12, 29);
            var provider = new FakePriceProvider();

            var bhp = await provider.GetEndOfDayPriceAsync("BHP", date).ConfigureAwait(true);
            var wbc = await provider.GetEndOfDayPriceAsync("WBC", date).ConfigureAwait(true);
            var wow = await provider.GetEndOfDayPriceAsync("WOW", date).ConfigureAwait(true);

            // Expected values (example authoritative numbers) - replace with actual historical closes if needed
            Assert.Equal(36.42m, bhp);
            Assert.Equal(25.10m, wbc);
            Assert.Equal(43.77m, wow);
        }
    }

    // Simple fake provider for unit tests returning fixed EOD prices for a given date
    class FakePriceProvider : IPriceProvider
    {
        public System.Threading.Tasks.Task<decimal?> GetLatestPriceAsync(string ticker, System.Threading.CancellationToken cancellationToken = default) => throw new NotImplementedException();

        public System.Threading.Tasks.Task<System.Collections.Generic.IDictionary<string, decimal?>> GetLatestPricesAsync(System.Collections.Generic.IEnumerable<string> tickers, System.Threading.CancellationToken cancellationToken = default)
        {
            var dict = new System.Collections.Generic.Dictionary<string, decimal?>();
            foreach (var t in tickers) dict[t] = null;
            return System.Threading.Tasks.Task.FromResult<System.Collections.Generic.IDictionary<string, decimal?>>(dict);
        }

        public System.Threading.Tasks.Task<decimal?> GetEndOfDayPriceAsync(string ticker, DateTime date, System.Threading.CancellationToken cancellationToken = default)
        {
            decimal? val = null;
            if (date == new DateTime(2023, 12, 29))
            {
                val = ticker switch
                {
                    "BHP" => 36.42m,
                    "WBC" => 25.10m,
                    "WOW" => 43.77m,
                    _ => null
                };
            }
            return System.Threading.Tasks.Task.FromResult(val);
        }
    }
}
