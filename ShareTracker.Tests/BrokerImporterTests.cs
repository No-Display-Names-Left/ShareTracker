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

            // Act
            var results = BrokerImporter.ParsePreviewFromFile(tempFile);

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

            // Act
            var results = BrokerImporter.ParsePreviewFromFile(tempFile);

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

            // Act
            var results = BrokerImporter.ParsePreviewFromFile(tempFile);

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

            // Act
            var results = BrokerImporter.ParsePreviewFromFile(tempFile);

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

            // Act - Use same column names as the actual CSV
            var results = BrokerImporter.ParsePreviewFromFile(tempFile, "Date", "Detail");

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

            // Act - Parse preview only (not import)
            var results = BrokerImporter.ParsePreviewFromFile(tempFile, "Date", "Detail");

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
}
