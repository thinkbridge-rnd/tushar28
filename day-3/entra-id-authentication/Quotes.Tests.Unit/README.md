# Day 3 — Unit Tests

[![Unit Tests](https://github.com/thinkbridge-rnd/tushar28/actions/workflows/day-3-unit-tests.yml/badge.svg?branch=main)](https://github.com/thinkbridge-rnd/tushar28/actions/workflows/day-3-unit-tests.yml)

## Overview

Fast, isolated unit tests for the Day 3 `QuotesApi`. No database, no HTTP host:
each test calls one production class directly.

**Stack:** xUnit · FluentAssertions · NSubstitute (fake `IClock`)

## Test Classes

One test class per production class:

| Test class | Production class | Covers |
|---|---|---|
| `Validators/CreateQuoteRequestValidatorTests` | `Validators/CreateQuoteRequestValidator` | Required and length rules for author and text, boundaries, multiple errors |
| `Domain/QuoteTests` | `Models/Quote` (`Quote.Create`) | Success, trimming, `CreatedAt` from the clock, every failure mode |
| `Authentication/RefreshTokenRotationServiceTests` | `Services/Auth/RefreshTokenRotationService` | Reuse detection, expiry, revocation, family revocation, rotation |

**Total:** 30 test methods, 48 test cases (including `[InlineData]` rows).

## Conventions

- **Naming:** `Method_StateUnderTest_ExpectedBehavior`
- **AAA:** every test has explicit Arrange / Act / Assert sections.
- **No shared setup:** no constructors or fields hide arrangement.
- **Parameterized cases:** `[Theory]` with `[InlineData]`.
- **Fake clock:** `Substitute.For<IClock>()` with a fixed `UtcNow`.

```csharp
[Fact]
public void Evaluate_WhenTokenWasAlreadyReplaced_ReturnsReused()
{
    // Arrange
    var now = new DateTime(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc);
    var clock = Substitute.For<IClock>();
    clock.UtcNow.Returns(now);
    var service = new RefreshTokenRotationService(clock);
    var token = new RefreshToken
    {
        ExpiresAt = now.AddDays(1),
        RevokedAt = now.AddMinutes(-5),
        ReplacedByToken = "hash-of-replacement"
    };

    // Act
    var state = service.Evaluate(token);

    // Assert
    state.Should().Be(RefreshTokenState.Reused);
}
```

## Running the Tests

```powershell
dotnet test Quotes.Tests.Unit/Quotes.Tests.Unit.csproj --configuration Release
```

```text
Passed!  - Failed: 0, Passed: 48, Skipped: 0, Total: 48 - Quotes.Tests.Unit.dll (net10.0)
```

## GitHub Actions

Workflow: `.github/workflows/day-3-unit-tests.yml`

Runs separately from the authorization integration tests, so each suite has its own badge.
