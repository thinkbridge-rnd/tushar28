## Day 2 — Dependency Injection: IClock Implementation

**GitHub Repository:** https://github.com/iamtushar28/thinkbridge-thinkschool/tree/main/day-2/piece1

### 1. IClock Interface

File: `QuotesApi/Services/IClock.cs`

```csharp
namespace QuotesApi.Services;

public interface IClock
{
    DateTimeOffset UtcNow { get; }
}
```

### 2. Production Implementation

File: `QuotesApi/Services/SystemClock.cs`

```csharp
namespace QuotesApi.Services;

public class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
```

### 3. Dependency Injection Registration

File: `QuotesApi/Program.cs`

```csharp
builder.Services.AddSingleton<IClock, SystemClock>();
```

The clock is registered as Singleton because it is stateless and safe to share across application requests.

### 4. Unit Test Using FakeClock

Fake implementation: `QuotesApi.Tests/Fakes/FakeClock.cs`

```csharp
using QuotesApi.Services;

namespace QuotesApi.Tests.Fakes;

public class FakeClock : IClock
{
    public DateTimeOffset UtcNow { get; set; }

    public FakeClock(DateTimeOffset fixedTime)
    {
        UtcNow = fixedTime;
    }
}
```

Unit test: `QuotesApi.Tests/QuoteFactoryTests.cs`

```csharp
using QuotesApi.Services;
using QuotesApi.Tests.Fakes;

namespace QuotesApi.Tests;

public class QuoteFactoryTests
{
    [Fact]
    public void Create_ShouldUseTimeFromInjectedClock()
    {
        // Arrange
        var fixedTime = new DateTimeOffset(
            2026, 1, 1, 10, 0, 0, TimeSpan.Zero
        );

        var fakeClock = new FakeClock(fixedTime);
        var factory = new QuoteFactory(fakeClock);

        // Act
        var quote = factory.Create(
            "Practice makes progress.",
            "Tushar"
        );

        // Assert
        Assert.Equal(fixedTime, quote.CreatedAt);
    }
}
```

### Test Result

```text
Test summary:
Total: 1
Passed: 1
Failed: 0
Skipped: 0
```

**Outcome:** Implemented a testable clock abstraction using Dependency Injection. The unit test verifies that quote creation uses the injected clock rather than the actual system time.