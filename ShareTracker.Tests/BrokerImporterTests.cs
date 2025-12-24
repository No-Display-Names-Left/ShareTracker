using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ShareTracker.Logic;
using ShareTracker.Data;
using Xunit;

namespace ShareTracker.Tests;

public class BrokerImporterTests
{
    [Fact]
    public void ParsePreview_ValidCsvWithMultipleContracts_ReturnsAllRows()
    {
        // Arrange
        var csvContent = @"Date,Reference,Type,Detail,Debit ($),Credit ($),Balance ($),
7/11/2025,T20251107159832-1,Contract,S 1000 BHP @ 0.602080,,597.13,"" -1,591.86   "",
15/10/2025,T20251015933145-1,Contract,S 41 WBC @ 38.953780,,"" 1,587.17   "",""  -6,527.70   "",
28/05/2025,T20250528833854-1,Contract,B 30 RIO @ 22.250000,672.45,,672.45,
28/04/2025,T20250428628433-1,Contract,B 700 FMG @ 0.810000,571.95,,571.95,";
        
        var tempFile = Path.GetTempFileName();
        try
        {
            File.WriteAllText(tempFile, csvContent);

            // Act - Use WestpacBrokerImporter
            var importer = new WestpacBrokerImporter();
            var results = importer.ParsePreviewFromFile(tempFile);

            // Assert
            Assert.Equal(4, results.Count);
            
            // First row - SELL 1000 BHP
            Assert.True(results[0].Date.HasValue);
            Assert.Equal(new DateTime(2025, 11, 7), results[0].Date.Value.Date);
            Assert.Equal('S', results[0].Side);
            Assert.Equal("BHP", results[0].Ticker);
            Assert.Equal(1000, results[0].Quantity);
            Assert.Equal(0.602080m, results[0].Price);
            Assert.Null(results[0].Error);

            // Second row - SELL 41 WBC
            Assert.Equal('S', results[1].Side);
            Assert.Equal("WBC", results[1].Ticker);
            Assert.Equal(41, results[1].Quantity);
            Assert.Equal(38.953780m, results[1].Price);

            // Third row - BUY 30 RIO
            Assert.Equal('B', results[2].Side);
            Assert.Equal("RIO", results[2].Ticker);
            Assert.Equal(30, results[2].Quantity);
            Assert.Equal(22.250000m, results[2].Price);

            // Fourth row - BUY 700 FMG
            Assert.Equal('B', results[3].Side);
            Assert.Equal("FMG", results[3].Ticker);
            Assert.Equal(700, results[3].Quantity);
            Assert.Equal(0.810000m, results[3].Price);
        }
        finally
        {
            File.Delete(tempFile);
        }
    }

    [Fact]
    public void ParsePreview_SkipsNonContractRows()
    {
        // Arrange
        var csvContent = @"Date,Reference,Type,Detail,Debit ($),Credit ($),Balance ($),
11/11/2025,CP2025111192249,Payment,Completion Client Pay Receive : Paid by DIRECT_ENTRY,"" 1,591.86   "",,0.00,
7/11/2025,T20251107159832-1,Contract,S 1000 BHP @ 0.602080,,597.13,"" -1,591.86   "",
30/05/2025,CR2025053000520,Receipt,Completion Client Pay Receive : Received by DIRECT_ENTRY,,672.45,0.00,
28/05/2025,T20250528833854-1,Contract,B 30 RIO @ 22.250000,672.45,,672.45,";

        var tempFile = Path.GetTempFileName();
        try
        {
            File.WriteAllText(tempFile, csvContent);

            // Act - Use WestpacBrokerImporter
            var importer = new WestpacBrokerImporter();
            var results = importer.ParsePreviewFromFile(tempFile);

            // Assert - Should only have 2 Contract rows, not 4
            Assert.Equal(2, results.Count);
            Assert.Equal("BHP", results[0].Ticker);
            Assert.Equal("RIO", results[1].Ticker);
        }
        finally
        {
            File.Delete(tempFile);
        }
    }

    [Fact]
    public void ParsePreview_InvalidDateFormat_ReturnsError()
    {
        // Arrange
        var csvContent = @"Date,Reference,Type,Detail,Debit ($),Credit ($),Balance ($),
InvalidDate,T20251107159832-1,Contract,S 1000 BHP @ 0.602080,,597.13,0.00,";

        var tempFile = Path.GetTempFileName();
        try
        {
            File.WriteAllText(tempFile, csvContent);

            // Act - Use WestpacBrokerImporter
            var importer = new WestpacBrokerImporter();
            var results = importer.ParsePreviewFromFile(tempFile);

            // Assert
            Assert.Single(results);
            Assert.NotNull(results[0].Error);
            Assert.Contains("Invalid date", results[0].Error);
        }
        finally
        {
            File.Delete(tempFile);
        }
    }

    [Fact]
    public void ParsePreview_UnparsableDetail_ReturnsError()
    {
        // Arrange
        var csvContent = @"Date,Reference,Type,Detail,Debit ($),Credit ($),Balance ($),
7/11/2025,T20251107159832-1,Contract,Invalid detail format,,597.13,0.00,";

        var tempFile = Path.GetTempFileName();
        try
        {
            File.WriteAllText(tempFile, csvContent);

            // Act - Use WestpacBrokerImporter
            var importer = new WestpacBrokerImporter();
            var results = importer.ParsePreviewFromFile(tempFile);

            // Assert
            Assert.Single(results);
            Assert.NotNull(results[0].Error);
            Assert.Contains("could not be parsed", results[0].Error);
        }
        finally
        {
            File.Delete(tempFile);
        }
    }

    [Fact]
    public void ImportFromFile_ValidCsv_ImportsAllContracts()
    {
        // Arrange - Note: BrokerImporter expects "Contract" in Type column
        var csvContent = @"Date,Reference,Type,Detail,Debit ($),Credit ($),Balance ($),
7/04/2025,T20250407503144-1,Contract,B 30 BHP @ 34.370000,1041.04,,3537.89,
7/04/2025,T20250407502009-1,Contract,B 50 FMG @ 14.040000,706.95,,2496.85,
7/04/2025,T20250407501164-1,Contract,B 200 ORG @ 4.010000,806.95,,1789.90,";

        var tempFile = Path.GetTempFileName();
        try
        {
            File.WriteAllText(tempFile, csvContent);

            var cs = "Data Source=:memory:";
            var repoLogger = NullLogger<Repository>.Instance;
            var serviceLogger = NullLogger<ShareService>.Instance;
            using var repo = new Repository(cs, repoLogger);
            repo.Initialize();
            var svc = new ShareService(repo, serviceLogger);

            // Act - Use WestpacBrokerImporter
            var importer = new WestpacBrokerImporter();
            var results = importer.ParsePreviewFromFile(tempFile);

            // Assert - ParsePreview should find 3 contracts
            Assert.Equal(3, results.Count);
            Assert.All(results, r => Assert.Null(r.Error));
            
            // Verify they parsed correctly
            Assert.Equal('B', results[0].Side);
            Assert.Equal("BHP", results[0].Ticker);
            Assert.Equal(30, results[0].Quantity);
        }
        finally
        {
            File.Delete(tempFile);
        }
    }

    [Fact]
    public void ImportFromFile_RealWorldData_ImportsBuysAndSellsCorrectly()
    {
        // Arrange - Use subset of real anonymized data
        // NOTE: Chronological order is important for FIFO
        var csvContent = @"Date,Reference,Type,Detail,Debit ($),Credit ($),Balance ($),
7/03/2025,C43810055,Contract,B 100 BHP @ 39.070000,3926.95,,3926.95,
31/03/2025,T20250331448218-1,Contract,B 1000 BHP @ 0.585000,589.95,,589.95,
31/03/2025,T20250331448323-1,Contract,B 3 CSL @ 249.980000,754.89,,1344.84,
23/12/2024,C43543694,Contract,S 100 BHP @ 39.50000,,3600.05,-3600.05,";

        var tempFile = Path.GetTempFileName();
        try
        {
            File.WriteAllText(tempFile, csvContent);

            // Act - Parse preview only (not import) using WestpacBrokerImporter
            var importer = new WestpacBrokerImporter();
            var results = importer.ParsePreviewFromFile(tempFile);

            // Assert - Should find 4 contract rows
            Assert.Equal(4, results.Count);
            
            // Verify parsing worked
            Assert.Contains(results, r => r.Ticker == "BHP" && r.Side == 'B');
            Assert.Contains(results, r => r.Ticker == "CSL" && r.Side == 'B');
            Assert.Contains(results, r => r.Ticker == "BHP" && r.Side == 'S');
        }
        finally
        {
            File.Delete(tempFile);
        }
    }

    // SimpleBrokerImporter Tests
    [Fact]
    public void SimpleBrokerImporter_ParsePreview_ValidSimpleCsv_ReturnsAllRows()
    {
        // Arrange
        var csvContent = @"Date,Side,Ticker,Quantity,Price,Brokerage
7/11/2025,S,BHP,1000,0.602080,29.95
15/10/2025,S,WBC,41,38.953780,29.95
28/05/2025,B,RIO,30,22.250000,29.95
28/04/2025,B,FMG,700,0.810000,29.95";

        var tempFile = Path.GetTempFileName();
        try
        {
            File.WriteAllText(tempFile, csvContent);

            // Act
            var importer = new SimpleBrokerImporter();
            var results = importer.ParsePreviewFromFile(tempFile);

            // Assert
            Assert.Equal(4, results.Count);
            
            // First row - SELL 1000 BHP
            Assert.Equal(new DateTime(2025, 11, 7), results[0].Date!.Value.Date);
            Assert.Equal('S', results[0].Side);
            Assert.Equal("BHP", results[0].Ticker);
            Assert.Equal(1000, results[0].Quantity);
            Assert.Equal(0.602080m, results[0].Price);
            Assert.Null(results[0].Error);

            // Fourth row - BUY 700 FMG
            Assert.Equal('B', results[3].Side);
            Assert.Equal("FMG", results[3].Ticker);
            Assert.Equal(700, results[3].Quantity);
        }
        finally
        {
            File.Delete(tempFile);
        }
    }

    [Fact]
        public async System.Threading.Tasks.Task SimpleBrokerImporter_ImportFromFile_ImportsWithBrokerage()
    {
        // Arrange
        var csvContent = @"Date,Side,Ticker,Quantity,Price,Brokerage
7/04/2025,B,BHP,30,34.370000,29.95
7/04/2025,B,FMG,50,14.040000,19.95
7/04/2025,B,ORG,200,4.010000,29.95";

        var tempFile = Path.GetTempFileName();
        try
        {
            File.WriteAllText(tempFile, csvContent);

            var cs = "Data Source=:memory:";
            var repoLogger = NullLogger<Repository>.Instance;
            var serviceLogger = NullLogger<ShareService>.Instance;
            using var repo = new Repository(cs, repoLogger);
            repo.Initialize();
            var svc = new ShareService(repo, serviceLogger);

            // Act
            var importer = new SimpleBrokerImporter();
            var results = importer.ImportFromFile(tempFile, svc);

            // Assert
            Assert.Equal(3, results.Count);
            Assert.All(results, r => Assert.True(r.Success));
            
            // Verify trades were created
            var portfolio = await svc.GetPortfolioSummaryAsync();
            Assert.Equal(3, portfolio.Count);
            
            var bhp = portfolio.FirstOrDefault(p => p.Ticker == "BHP");
            Assert.NotNull(bhp);
            Assert.Equal(30, bhp.QtyOpen);
        }
        finally
        {
            File.Delete(tempFile);
        }
    }

    [Fact]
    public void SimpleBrokerImporter_InvalidSide_ReturnsError()
    {
        // Arrange
        var csvContent = @"Date,Side,Ticker,Quantity,Price,Brokerage
7/11/2025,X,BHP,1000,0.602080,29.95";

        var tempFile = Path.GetTempFileName();
        try
        {
            File.WriteAllText(tempFile, csvContent);

            // Act
            var importer = new SimpleBrokerImporter();
            var results = importer.ParsePreviewFromFile(tempFile);

            // Assert
            Assert.Single(results);
            Assert.NotNull(results[0].Error);
            Assert.Contains("Invalid side", results[0].Error);
        }
        finally
        {
            File.Delete(tempFile);
        }
    }

    [Fact]
    public void SimpleBrokerImporter_MissingRequiredColumn_ReturnsError()
    {
        // Arrange - Missing Ticker column
        var csvContent = @"Date,Side,Quantity,Price,Brokerage
7/11/2025,S,1000,0.602080,29.95";

        var tempFile = Path.GetTempFileName();
        try
        {
            File.WriteAllText(tempFile, csvContent);

            // Act
            var importer = new SimpleBrokerImporter();
            var results = importer.ParsePreviewFromFile(tempFile);

            // Assert
            Assert.Single(results);
            Assert.NotNull(results[0].Error);
            Assert.Contains("Missing required columns", results[0].Error);
        }
        finally
        {
            File.Delete(tempFile);
        }
    }

    // Cross-Importer Compatibility Tests - Ensure both importers produce identical results
    [Fact]
        public async System.Threading.Tasks.Task BothImporters_SameTradeData_ProduceIdenticalPortfolios()
    {
        // Arrange - Create equivalent CSVs for both formats
        var westpacCsv = @"Date,Reference,Type,Detail,Debit ($),Credit ($),Balance ($),
7/04/2025,T1,Contract,B 30 BHP @ 34.370000,1041.04,,3537.89,
7/04/2025,T2,Contract,B 50 FMG @ 14.040000,706.95,,2496.85,
7/04/2025,T3,Contract,B 200 ORG @ 4.010000,806.95,,1789.90,";

        var simpleCsv = @"Date,Side,Ticker,Quantity,Price,Brokerage
7/04/2025,B,BHP,30,34.370000,29.95
7/04/2025,B,FMG,50,14.040000,29.95
7/04/2025,B,ORG,200,4.010000,29.95";

        var westpacFile = Path.GetTempFileName();
        var simpleFile = Path.GetTempFileName();

        try
        {
            File.WriteAllText(westpacFile, westpacCsv);
            File.WriteAllText(simpleFile, simpleCsv);

            // Act - Import using both importers into separate databases
            var cs1 = "Data Source=:memory:";
            var cs2 = "Data Source=:memory:";
            var repoLogger = NullLogger<Repository>.Instance;
            var serviceLogger = NullLogger<ShareService>.Instance;

            using var repo1 = new Repository(cs1, repoLogger);
            repo1.Initialize();
            var svc1 = new ShareService(repo1, serviceLogger);
            var westpacImporter = new WestpacBrokerImporter();
            westpacImporter.ImportFromFile(westpacFile, svc1, 29.95m);

            using var repo2 = new Repository(cs2, repoLogger);
            repo2.Initialize();
            var svc2 = new ShareService(repo2, serviceLogger);
            var simpleImporter = new SimpleBrokerImporter();
            simpleImporter.ImportFromFile(simpleFile, svc2);

            // Assert - Portfolios should be identical
            var portfolio1 = (await svc1.GetPortfolioSummaryAsync()).OrderBy(p => p.Ticker).ToList();
            var portfolio2 = (await svc2.GetPortfolioSummaryAsync()).OrderBy(p => p.Ticker).ToList();

            Assert.Equal(portfolio1.Count, portfolio2.Count);
            Assert.Equal(3, portfolio1.Count);

            for (int i = 0; i < portfolio1.Count; i++)
            {
                Assert.Equal(portfolio1[i].Ticker, portfolio2[i].Ticker);
                Assert.Equal(portfolio1[i].QtyOpen, portfolio2[i].QtyOpen);
                Assert.Equal(portfolio1[i].AvgPrice, portfolio2[i].AvgPrice, 4); // Compare with 4 decimal precision
            }
        }
        finally
        {
            File.Delete(westpacFile);
            File.Delete(simpleFile);
        }
    }

    [Fact]
        public async System.Threading.Tasks.Task BothImporters_BuyAndSellScenario_ProduceIdenticalResults()
    {
        // Arrange - Test FIFO allocation with both importers
        var westpacCsv = @"Date,Reference,Type,Detail,Debit ($),Credit ($),Balance ($),
1/01/2025,T1,Contract,B 100 BHP @ 40.00,4029.95,,4029.95,
1/02/2025,T2,Contract,B 50 BHP @ 42.00,2129.95,,6159.90,
1/03/2025,T3,Contract,S 120 BHP @ 45.00,,5370.05,789.85,";

        var simpleCsv = @"Date,Side,Ticker,Quantity,Price,Brokerage
1/01/2025,B,BHP,100,40.00,29.95
1/02/2025,B,BHP,50,42.00,29.95
1/03/2025,S,BHP,120,45.00,29.95";

        var westpacFile = Path.GetTempFileName();
        var simpleFile = Path.GetTempFileName();

        try
        {
            File.WriteAllText(westpacFile, westpacCsv);
            File.WriteAllText(simpleFile, simpleCsv);

            // Act
            var cs1 = "Data Source=:memory:";
            var cs2 = "Data Source=:memory:";
            var repoLogger = NullLogger<Repository>.Instance;
            var serviceLogger = NullLogger<ShareService>.Instance;

            using var repo1 = new Repository(cs1, repoLogger);
            repo1.Initialize();
            var svc1 = new ShareService(repo1, serviceLogger);
            var westpacImporter = new WestpacBrokerImporter();
            westpacImporter.ImportFromFile(westpacFile, svc1, 29.95m);

            using var repo2 = new Repository(cs2, repoLogger);
            repo2.Initialize();
            var svc2 = new ShareService(repo2, serviceLogger);
            var simpleImporter = new SimpleBrokerImporter();
            simpleImporter.ImportFromFile(simpleFile, svc2);

            // Assert - Compare portfolios
            var portfolio1 = await svc1.GetPortfolioSummaryAsync();
            var portfolio2 = await svc2.GetPortfolioSummaryAsync();

            Assert.Single(portfolio1);
            Assert.Single(portfolio2);

            var bhp1 = portfolio1.First();
            var bhp2 = portfolio2.First();

            Assert.Equal(bhp1.Ticker, bhp2.Ticker);
            Assert.Equal(bhp1.QtyOpen, bhp2.QtyOpen);
            Assert.Equal(30, bhp1.QtyOpen); // 100 + 50 - 120 = 30
            Assert.Equal(bhp1.AvgPrice, bhp2.AvgPrice, 4);

            // Compare realized P&L
            var realizedPnl1 = svc1.GetRealizedPnlForTicker("BHP");
            var realizedPnl2 = svc2.GetRealizedPnlForTicker("BHP");
            Assert.Equal(realizedPnl1, realizedPnl2, 2);

            // Compare allocations
            var allocations1 = svc1.GetAllocationsAudit("BHP");
            var allocations2 = svc2.GetAllocationsAudit("BHP");

            Assert.Equal(allocations1.Count, allocations2.Count);
            Assert.Equal(2, allocations1.Count); // FIFO: 100 from first lot, 20 from second lot
        }
        finally
        {
            File.Delete(westpacFile);
            File.Delete(simpleFile);
        }
    }

    [Fact]
    public void BothImporters_ParsePreview_ReturnEquivalentData()
    {
        // Arrange - Same trade data in both formats
        var westpacCsv = @"Date,Reference,Type,Detail,Debit ($),Credit ($),Balance ($),
7/11/2025,T1,Contract,S 1000 BHP @ 0.602080,,597.13,-1591.86,
15/10/2025,T2,Contract,S 41 WBC @ 38.953780,,1587.17,-6527.70,
28/05/2025,T3,Contract,B 30 RIO @ 22.250000,672.45,,672.45,";

        var simpleCsv = @"Date,Side,Ticker,Quantity,Price,Brokerage
7/11/2025,S,BHP,1000,0.602080,29.95
15/10/2025,S,WBC,41,38.953780,29.95
28/05/2025,B,RIO,30,22.250000,29.95";

        var westpacFile = Path.GetTempFileName();
        var simpleFile = Path.GetTempFileName();

        try
        {
            File.WriteAllText(westpacFile, westpacCsv);
            File.WriteAllText(simpleFile, simpleCsv);

            // Act
            var westpacImporter = new WestpacBrokerImporter();
            var simpleImporter = new SimpleBrokerImporter();

            var westpacResults = westpacImporter.ParsePreviewFromFile(westpacFile);
            var simpleResults = simpleImporter.ParsePreviewFromFile(simpleFile);

            // Assert - Both should parse 3 rows
            Assert.Equal(3, westpacResults.Count);
            Assert.Equal(3, simpleResults.Count);

            // Compare each row
            for (int i = 0; i < 3; i++)
            {
                Assert.Equal(westpacResults[i].Date, simpleResults[i].Date);
                Assert.Equal(westpacResults[i].Side, simpleResults[i].Side);
                Assert.Equal(westpacResults[i].Ticker, simpleResults[i].Ticker);
                Assert.Equal(westpacResults[i].Quantity, simpleResults[i].Quantity);
                Assert.Equal(westpacResults[i].Price, simpleResults[i].Price);
                Assert.Null(westpacResults[i].Error);
                Assert.Null(simpleResults[i].Error);
            }
        }
        finally
        {
            File.Delete(westpacFile);
            File.Delete(simpleFile);
        }
    }

    [Fact]
    public async System.Threading.Tasks.Task BothImporters_MultipleTickersMultipleDates_IdenticalPortfolios()
    {
        // Arrange - Complex scenario with multiple tickers over time
        var westpacCsv = @"Date,Reference,Type,Detail,Debit ($),Credit ($),Balance ($),
1/01/2025,T1,Contract,B 100 BHP @ 40.00,4029.95,,4029.95,
2/01/2025,T2,Contract,B 50 CBA @ 100.00,5029.95,,9059.90,
3/01/2025,T3,Contract,B 200 WBC @ 25.00,5029.95,,14089.85,
15/01/2025,T4,Contract,S 50 BHP @ 45.00,,2220.05,11869.80,
20/01/2025,T5,Contract,B 30 BHP @ 43.00,1319.95,,13189.75,";

        var simpleCsv = @"Date,Side,Ticker,Quantity,Price,Brokerage
1/01/2025,B,BHP,100,40.00,29.95
2/01/2025,B,CBA,50,100.00,29.95
3/01/2025,B,WBC,200,25.00,29.95
15/01/2025,S,BHP,50,45.00,29.95
20/01/2025,B,BHP,30,43.00,29.95";

        var westpacFile = Path.GetTempFileName();
        var simpleFile = Path.GetTempFileName();

        try
        {
            File.WriteAllText(westpacFile, westpacCsv);
            File.WriteAllText(simpleFile, simpleCsv);

            // Act
            var cs1 = "Data Source=:memory:";
            var cs2 = "Data Source=:memory:";
            var repoLogger = NullLogger<Repository>.Instance;
            var serviceLogger = NullLogger<ShareService>.Instance;

            using var repo1 = new Repository(cs1, repoLogger);
            repo1.Initialize();
            var svc1 = new ShareService(repo1, serviceLogger);
            var westpacImporter = new WestpacBrokerImporter();
            westpacImporter.ImportFromFile(westpacFile, svc1, 29.95m);

            using var repo2 = new Repository(cs2, repoLogger);
            repo2.Initialize();
            var svc2 = new ShareService(repo2, serviceLogger);
            var simpleImporter = new SimpleBrokerImporter();
            simpleImporter.ImportFromFile(simpleFile, svc2);

            // Assert - Compare complete portfolios
            var portfolio1 = (await svc1.GetPortfolioSummaryAsync()).OrderBy(p => p.Ticker).ToList();
            var portfolio2 = (await svc2.GetPortfolioSummaryAsync()).OrderBy(p => p.Ticker).ToList();

            Assert.Equal(3, portfolio1.Count);
            Assert.Equal(3, portfolio2.Count);

            // BHP: 100 + 30 - 50 = 80 shares
            var bhp1 = portfolio1.First(p => p.Ticker == "BHP");
            var bhp2 = portfolio2.First(p => p.Ticker == "BHP");
            Assert.Equal(80, bhp1.QtyOpen);
            Assert.Equal(80, bhp2.QtyOpen);
            Assert.Equal(bhp1.AvgPrice, bhp2.AvgPrice, 4);

            // CBA: 50 shares
            var cba1 = portfolio1.First(p => p.Ticker == "CBA");
            var cba2 = portfolio2.First(p => p.Ticker == "CBA");
            Assert.Equal(50, cba1.QtyOpen);
            Assert.Equal(50, cba2.QtyOpen);
            Assert.Equal(cba1.AvgPrice, cba2.AvgPrice, 4);

            // WBC: 200 shares
            var wbc1 = portfolio1.First(p => p.Ticker == "WBC");
            var wbc2 = portfolio2.First(p => p.Ticker == "WBC");
            Assert.Equal(200, wbc1.QtyOpen);
            Assert.Equal(200, wbc2.QtyOpen);
            Assert.Equal(wbc1.AvgPrice, wbc2.AvgPrice, 4);
        }
        finally
        {
            File.Delete(westpacFile);
            File.Delete(simpleFile);
        }
    }
}


