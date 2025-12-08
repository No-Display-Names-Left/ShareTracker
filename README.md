# ShareTracker

A desktop application for tracking share trading activities, built with .NET 8 and Avalonia UI.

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

## License

Private - Not for distribution

## Author

Built for personal share portfolio tracking and tax reporting.
