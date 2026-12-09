# Day 3 — Unit Tests

[![Unit Tests](https://github.com/thinkbridge-rnd/tushar28/actions/workflows/day-3-unit-tests.yml/badge.svg?branch=main)](https://github.com/thinkbridge-rnd/tushar28/actions/workflows/day-3-unit-tests.yml)

## Exercise

> Paste 3 sample tests showing the pattern + the test run output showing all green + the total time.

**Stack:** xUnit · FluentAssertions · NSubstitute (fake `IClock`)

| Test class | Production class | Tests |
|---|---|---|
| `Validators/CreateQuoteRequestValidatorTests` | `CreateQuoteRequestValidator` | 8 methods / 16 cases |
| `Domain/QuoteTests` | `Quote.Create` | 11 methods / 20 cases |
| `Authentication/RefreshTokenRotationServiceTests` | `RefreshTokenRotationService` | 11 methods / 12 cases |

**Pattern:** `Method_StateUnderTest_ExpectedBehavior` naming · explicit Arrange / Act / Assert in every test · no shared setup · `[Theory]` + `[InlineData]` for parameterized cases.

## 1. Sample Tests

### Sample 1 — Validator (`[Theory]`, every "missing" branch)

```csharp
[Theory]
[InlineData(null)]
[InlineData("")]
[InlineData("   ")]
public void Validate_WhenAuthorIsMissing_ReturnsAuthorRequiredError(string? author)
{
    // Arrange
    var request = new CreateQuoteRequest
    {
        Author = author!,
        Text = "A perfectly valid quote."
    };

    // Act
    var errors = CreateQuoteRequestValidator.Validate(request);

    // Assert
    errors.Should().ContainKey("Author")
        .WhoseValue.Should().Equal("Author is required.");
    errors.Should().NotContainKey("Text");
}
```

### Sample 2 — `Quote.Create` factory (failure mode)

```csharp
[Theory]
[InlineData(4)]
[InlineData(1001)]
public void Create_WhenTextLengthIsOutOfRange_ReturnsTextError(int textLength)
{
    // Arrange
    var clock = Substitute.For<IClock>();

    // Act
    var (quote, error) = Quote.Create(
        "Seneca", new string('t', textLength), "owner-123", clock);

    // Assert
    quote.Should().BeNull();
    error.Should().Be(new DomainError(
        "Text", "Text must be between 5 and 1000 characters."));
}
```

### Sample 3 — Refresh-token reuse detection (fake clock)

```csharp
[Fact]
public void Evaluate_WhenRotatedTokenIsPresentedAgain_ReturnsReused()
{
    // Arrange
    var now = new DateTime(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc);
    var clock = Substitute.For<IClock>();
    clock.UtcNow.Returns(now);
    var service = new RefreshTokenRotationService(clock);
    var original = new RefreshToken { ExpiresAt = now.AddDays(1) };
    service.Rotate(original, "hash-of-replacement");

    // Act
    var state = service.Evaluate(original);

    // Assert
    state.Should().Be(RefreshTokenState.Reused);
}
```

## 2. Test Run Output — All Green

Command:

```powershell
dotnet test Quotes.Tests.Unit/Quotes.Tests.Unit.csproj --configuration Release --logger "console;verbosity=normal"
```

Output (Fluent Assertions license notice omitted):

```text
[xUnit.net 00:00:00.00] xUnit.net VSTest Adapter v3.1.5+1b188a7b0a (64-bit .NET 10.0.15)
[xUnit.net 00:00:00.22]   Discovering: Quotes.Tests.Unit
[xUnit.net 00:00:00.37]   Discovered:  Quotes.Tests.Unit
[xUnit.net 00:00:00.43]   Starting:    Quotes.Tests.Unit
  Passed CreateQuoteRequestValidatorTests.Validate_WhenAuthorIsMissing_ReturnsAuthorRequiredError(author: null) [302 ms]
  Passed CreateQuoteRequestValidatorTests.Validate_WhenAuthorIsMissing_ReturnsAuthorRequiredError(author: "   ") [< 1 ms]
  Passed CreateQuoteRequestValidatorTests.Validate_WhenAuthorIsMissing_ReturnsAuthorRequiredError(author: "") [< 1 ms]
  Passed CreateQuoteRequestValidatorTests.Validate_WhenTextLengthIsAtBoundary_ReturnsNoErrors(textLength: 1000) [6 ms]
  Passed CreateQuoteRequestValidatorTests.Validate_WhenTextLengthIsAtBoundary_ReturnsNoErrors(textLength: 5) [< 1 ms]
  Passed QuoteTests.Create_WhenTextLengthIsOutOfRange_ReturnsTextError(textLength: 1001) [399 ms]
  Passed QuoteTests.Create_WhenTextLengthIsOutOfRange_ReturnsTextError(textLength: 4) [< 1 ms]
  Passed QuoteTests.Create_WhenOwnerIdIsMissing_ReturnsOwnerError(ownerId: "") [< 1 ms]
  Passed QuoteTests.Create_WhenOwnerIdIsMissing_ReturnsOwnerError(ownerId: "   ") [< 1 ms]
  Passed QuoteTests.Create_WhenOwnerIdIsMissing_ReturnsOwnerError(ownerId: null) [< 1 ms]
  Passed CreateQuoteRequestValidatorTests.Validate_WhenAuthorAndTextAreBothInvalid_ReturnsErrorsForBothFields [97 ms]
  Passed CreateQuoteRequestValidatorTests.Validate_WhenTextLengthIsOutOfRange_ReturnsTextLengthError(textLength: 4) [4 ms]
  Passed CreateQuoteRequestValidatorTests.Validate_WhenTextLengthIsOutOfRange_ReturnsTextLengthError(textLength: 1001) [< 1 ms]
  Passed CreateQuoteRequestValidatorTests.Validate_WhenAuthorLengthIsAtBoundary_ReturnsNoErrors(authorLength: 2) [< 1 ms]
  Passed CreateQuoteRequestValidatorTests.Validate_WhenAuthorLengthIsAtBoundary_ReturnsNoErrors(authorLength: 100) [< 1 ms]
  Passed CreateQuoteRequestValidatorTests.Validate_WhenTextIsMissing_ReturnsTextRequiredError(text: "   ") [< 1 ms]
  Passed CreateQuoteRequestValidatorTests.Validate_WhenTextIsMissing_ReturnsTextRequiredError(text: null) [< 1 ms]
  Passed CreateQuoteRequestValidatorTests.Validate_WhenTextIsMissing_ReturnsTextRequiredError(text: "") [< 1 ms]
  Passed CreateQuoteRequestValidatorTests.Validate_WhenRequestIsValid_ReturnsNoErrors [< 1 ms]
  Passed CreateQuoteRequestValidatorTests.Validate_WhenAuthorLengthIsOutOfRange_ReturnsAuthorLengthError(authorLength: 1) [< 1 ms]
  Passed CreateQuoteRequestValidatorTests.Validate_WhenAuthorLengthIsOutOfRange_ReturnsAuthorLengthError(authorLength: 101) [< 1 ms]
  Passed QuoteTests.Create_WhenInputIsValid_SetsCreatedAtFromClock [33 ms]
  Passed RefreshTokenRotationServiceTests.Evaluate_WhenExpiryIsAtOrBeforeNow_ReturnsExpired(expiryOffsetMinutes: -60) [435 ms]
  Passed QuoteTests.Create_WhenAuthorIsTooShortAfterTrimming_ReturnsAuthorError [< 1 ms]
  Passed RefreshTokenRotationServiceTests.Evaluate_WhenExpiryIsAtOrBeforeNow_ReturnsExpired(expiryOffsetMinutes: 0) [< 1 ms]
  Passed QuoteTests.Create_WhenLengthsAreAtBoundaries_ReturnsQuote(authorLength: 100, textLength: 1000) [< 1 ms]
  Passed QuoteTests.Create_WhenLengthsAreAtBoundaries_ReturnsQuote(authorLength: 2, textLength: 5) [< 1 ms]
  Passed RefreshTokenRotationServiceTests.Evaluate_WhenTokenIsRevokedButNotReplaced_ReturnsRevoked [< 1 ms]
  Passed RefreshTokenRotationServiceTests.Evaluate_WhenTokenIsUnusedAndNotExpired_ReturnsActive [< 1 ms]
  Passed QuoteTests.Create_WhenInputHasSurroundingWhitespace_TrimsAuthorAndText [1 ms]
  Passed QuoteTests.Create_WhenAuthorLengthIsOutOfRange_ReturnsAuthorError(authorLength: 1) [< 1 ms]
  Passed RefreshTokenRotationServiceTests.Rotate_WhenCalled_SetsReplacementExpiryToSevenDaysFromNow [8 ms]
  Passed QuoteTests.Create_WhenAuthorLengthIsOutOfRange_ReturnsAuthorError(authorLength: 101) [< 1 ms]
  Passed QuoteTests.Create_WhenInputIsValid_ReturnsQuoteWithGivenValues [< 1 ms]
  Passed QuoteTests.Create_WhenTextIsMissing_ReturnsTextError(text: null) [< 1 ms]
  Passed QuoteTests.Create_WhenTextIsMissing_ReturnsTextError(text: "   ") [< 1 ms]
  Passed QuoteTests.Create_WhenTextIsMissing_ReturnsTextError(text: "") [< 1 ms]
  Passed QuoteTests.Create_WhenAuthorIsMissing_ReturnsAuthorError(author: "   ") [< 1 ms]
  Passed QuoteTests.Create_WhenAuthorIsMissing_ReturnsAuthorError(author: null) [< 1 ms]
[xUnit.net 00:00:01.01]   Finished:    Quotes.Tests.Unit
  Passed QuoteTests.Create_WhenAuthorIsMissing_ReturnsAuthorError(author: "") [< 1 ms]
  Passed QuoteTests.Create_WhenAuthorAndTextAreBothInvalid_ReturnsAuthorErrorFirst [< 1 ms]
  Passed RefreshTokenRotationServiceTests.RevokeFamily_WhenTokenWasAlreadyRevoked_KeepsOriginalRevocationTime [4 ms]
  Passed RefreshTokenRotationServiceTests.Rotate_WhenCalled_ReturnsReplacementInSameFamilyForSameUser [6 ms]
  Passed RefreshTokenRotationServiceTests.RevokeFamily_WhenTokensAreActive_RevokesAllAtCurrentTime [12 ms]
  Passed RefreshTokenRotationServiceTests.Evaluate_WhenRotatedTokenIsPresentedAgain_ReturnsReused [< 1 ms]
  Passed RefreshTokenRotationServiceTests.Evaluate_WhenReplacedTokenIsAlsoExpired_ReturnsReused [< 1 ms]
  Passed RefreshTokenRotationServiceTests.Rotate_WhenCalled_RevokesCurrentTokenAndLinksReplacement [< 1 ms]
  Passed RefreshTokenRotationServiceTests.Evaluate_WhenTokenWasAlreadyReplaced_ReturnsReused [< 1 ms]
Test Run Successful.
Total tests: 48
     Passed: 48
 Total time: 2.1833 Seconds
```

## 3. Total Time

| Metric | Value |
|---|---|
| Total tests | 48 (30 test methods) |
| Passed | **48** ✅ |
| Failed | 0 |
| Total time | **2.18 seconds** |

## GitHub Actions

Workflow: `.github/workflows/day-3-unit-tests.yml` — restores, builds and runs these unit tests on every change under `day-3/entra-id-authentication/`, separately from the authorization integration tests.
