# ShareTracker

A desktop application for tracking share trading activities, built with .NET 8 and Avalonia UI.

> **Project Purpose**: This application was developed as a practical assessment of modern AI agentic coding tools, particularly GitHub Copilot. The project serves as both a functional share portfolio tracker and a real-world evaluation of AI-assisted software development capabilities, including code generation, refactoring, testing, and architectural decision-making.

## Features

- **Portfolio Management**: Track your current holdings with real-time cost basis calculations
- **Trade Recording**: Record BUY and SELL transactions with automatic FIFO allocation
- **P&L Tracking**: View realized and unrealized profit/loss for your positions
- **Allocation Audit**: Detailed view of how shares are allocated during sales
- **CSV Import/Export**: Import trades from CSV files and export portfolio/trade data
- **Fiscal Year Filtering**: Filter and analyze trades by Australian fiscal year

## Technology Stack

- **.NET 8**: Modern cross-platform framework
- **Avalonia UI**: Cross-platform XAML-based UI framework
- **SQLite**: Local database for data persistence
- **MVVM Pattern**: Clean separation of concerns using CommunityToolkit.Mvvm

## Project Structure

- **ShareTracker.UI**: Avalonia-based user interface
- **ShareTracker.Logic**: Business logic and services
- **ShareTracker.Data**: Data access layer with SQLite repository
- **ShareTracker.Tests**: Unit tests

## Getting Started

### Prerequisites

- .NET 8 SDK
- Visual Studio 2022 or JetBrains Rider (recommended) or VS Code

### Building the Project

```bash
dotnet build
```

### Running the Application

```bash
dotnet run --project ShareTracker.UI
```

## Key Concepts

### FIFO Allocation
The application uses First-In-First-Out (FIFO) allocation for share sales, which is required for Australian Tax Office (ATO) reporting.

### Cost Basis Calculation
The cost per share includes both the purchase price and proportional brokerage fees from the buy transaction.

### Realized P&L
Calculated when shares are sold, taking into account:
- Buy price + proportional buy brokerage
- Sell price - proportional sell brokerage
- Holding period for CGT discount eligibility (50% discount for holdings > 365 days)

## Database

The application uses a local SQLite database (`sharetracker.db`) to store:
- Assets (tickers)
- Trades (BUY/SELL transactions)
- Lots (inventory tracking)
- Allocations (FIFO mapping between sells and buys)

## Logging

ShareTracker includes comprehensive logging to help with diagnostics, troubleshooting, and audit trails.

### Logging Framework

The application uses **Serilog** with the following components:
- **Serilog**: Core structured logging framework
- **Serilog.Sinks.File**: File-based logging output
- **Microsoft.Extensions.Logging**: .NET standard logging abstractions

### Log File Location

Log files are stored in your local application data folder:

**Windows:**
```
C:\Users\{YourUsername}\AppData\Local\ShareTracker\Logs\
```

**macOS:**
```
~/Library/Application Support/ShareTracker/Logs/
```

**Linux:**
```
~/.local/share/ShareTracker/Logs/
```

### Log File Naming

Logs use a rolling daily file pattern:
- Format: `sharetracker-YYYYMMDD.log`
- Example: `sharetracker-20250108.log`
- Retention: 30 days (older logs are automatically deleted)

### Log Levels

The application logs at different levels based on the type of information:

| Level | Usage | Examples |
|-------|-------|----------|
| **Information** | Normal operations and user actions | Application start, trade added, import completed |
| **Debug** | Detailed diagnostic information | Query results, filter operations, FIFO allocation details |
| **Warning** | Unexpected but handled situations | Insufficient quantity for sale, unknown asset |
| **Error** | Exceptions and failures | Database errors, import failures, transaction rollbacks |

### What Gets Logged

#### Application Lifecycle
- Application startup and initialization
- Database connection and schema initialization
- Application shutdown

#### User Operations
- **Trade Operations**: All BUY/SELL transactions with full details (ticker, quantity, price, brokerage)
- **Import Operations**: CSV file selection, parsing results, import completion
- **Export Operations**: File exports with destination paths
- **Portfolio Queries**: Data retrieval operations
- **FIFO Allocations**: Detailed share allocation during sales

#### Error Conditions
- Database connection failures
- Transaction rollback scenarios
- Data validation errors
- Import/export failures
- All exceptions with full stack traces and context

### Log Format

Each log entry includes:
```
{Timestamp} [{LogLevel}] {SourceContext} - {Message}
{Exception}
```

Example:
```
2025-01-08 14:23:15.456 [INF] ShareTracker.Logic.ShareService - Processing BUY: Ticker=BHP, Date=2025-01-08, Quantity=100, Price=45.50, Brokerage=29.95
2025-01-08 14:23:15.789 [INF] ShareTracker.Logic.ShareService - BUY completed successfully: TradeId=42, LotId=18, Ticker=BHP
```

### Configuration

Logging is configured in `ShareTracker.UI/App.axaml.cs`:

```csharp
Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .WriteTo.File(
        path: Path.Combine(logDirectory, "sharetracker-.log"),
        rollingInterval: RollingInterval.Day,
        retainedFileCountLimit: 30,
        outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {SourceContext} - {Message:lj}{NewLine}{Exception}")
    .CreateLogger();
```

### Customizing Logging

To change the log level (e.g., to enable Debug logs):

1. Open `ShareTracker.UI/App.axaml.cs`
2. Locate the `ConfigureLogging()` method
3. Change `.MinimumLevel.Information()` to `.MinimumLevel.Debug()`
4. Rebuild and run the application

### Troubleshooting with Logs

When experiencing issues:

1. **Locate the current log file** in the Logs directory
2. **Open with any text editor** (notepad, VS Code, etc.)
3. **Search for `[ERR]`** to find error entries
4. **Search for `[WRN]`** to find warnings
5. **Look at the timestamp** to correlate with when the issue occurred
6. **Check the context** - each error includes the operation being performed

### Privacy Note

Log files may contain:
- Stock ticker symbols
- Trade quantities and prices
- File paths on your system

Logs do **NOT** contain:
- Personal financial account information
- Passwords or credentials
- Network communication

Logs are stored locally only and are never transmitted.

## License

Private - Not for distribution

## Author

Built for personal share portfolio tracking and tax reporting.
