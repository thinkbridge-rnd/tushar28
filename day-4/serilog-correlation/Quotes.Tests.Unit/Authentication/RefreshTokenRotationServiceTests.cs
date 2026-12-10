using FluentAssertions;
using NSubstitute;
using QuotesApi.Models;
using QuotesApi.Services;
using QuotesApi.Services.Auth;

namespace Quotes.Tests.Unit.Authentication;

public class RefreshTokenRotationServiceTests
{
    [Fact]
    public void Evaluate_WhenTokenIsUnusedAndNotExpired_ReturnsActive()
    {
        // Arrange
        var now = new DateTime(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc);
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(now);
        var service = new RefreshTokenRotationService(clock);
        var token = new RefreshToken { ExpiresAt = now.AddDays(1) };

        // Act
        var state = service.Evaluate(token);

        // Assert
        state.Should().Be(RefreshTokenState.Active);
    }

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

    [Fact]
    public void Evaluate_WhenReplacedTokenIsAlsoExpired_ReturnsReused()
    {
        // Arrange
        var now = new DateTime(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc);
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(now);
        var service = new RefreshTokenRotationService(clock);
        var token = new RefreshToken
        {
            ExpiresAt = now.AddDays(-1),
            RevokedAt = now.AddDays(-2),
            ReplacedByToken = "hash-of-replacement"
        };

        // Act
        var state = service.Evaluate(token);

        // Assert
        state.Should().Be(RefreshTokenState.Reused);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-60)]
    public void Evaluate_WhenExpiryIsAtOrBeforeNow_ReturnsExpired(int expiryOffsetMinutes)
    {
        // Arrange
        var now = new DateTime(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc);
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(now);
        var service = new RefreshTokenRotationService(clock);
        var token = new RefreshToken { ExpiresAt = now.AddMinutes(expiryOffsetMinutes) };

        // Act
        var state = service.Evaluate(token);

        // Assert
        state.Should().Be(RefreshTokenState.Expired);
    }

    [Fact]
    public void Evaluate_WhenTokenIsRevokedButNotReplaced_ReturnsRevoked()
    {
        // Arrange
        var now = new DateTime(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc);
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(now);
        var service = new RefreshTokenRotationService(clock);
        var token = new RefreshToken
        {
            ExpiresAt = now.AddDays(1),
            RevokedAt = now.AddMinutes(-5)
        };

        // Act
        var state = service.Evaluate(token);

        // Assert
        state.Should().Be(RefreshTokenState.Revoked);
    }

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

    [Fact]
    public void RevokeFamily_WhenTokensAreActive_RevokesAllAtCurrentTime()
    {
        // Arrange
        var now = new DateTime(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc);
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(now);
        var service = new RefreshTokenRotationService(clock);
        var family = new List<RefreshToken>
        {
            new() { ExpiresAt = now.AddDays(1) },
            new() { ExpiresAt = now.AddDays(2) }
        };

        // Act
        service.RevokeFamily(family);

        // Assert
        family.Should().AllSatisfy(token => token.RevokedAt.Should().Be(now));
    }

    [Fact]
    public void RevokeFamily_WhenTokenWasAlreadyRevoked_KeepsOriginalRevocationTime()
    {
        // Arrange
        var now = new DateTime(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc);
        var earlierRevocation = now.AddHours(-3);
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(now);
        var service = new RefreshTokenRotationService(clock);
        var alreadyRevoked = new RefreshToken { RevokedAt = earlierRevocation };

        // Act
        service.RevokeFamily([alreadyRevoked]);

        // Assert
        alreadyRevoked.RevokedAt.Should().Be(earlierRevocation);
    }

    [Fact]
    public void Rotate_WhenCalled_RevokesCurrentTokenAndLinksReplacement()
    {
        // Arrange
        var now = new DateTime(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc);
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(now);
        var service = new RefreshTokenRotationService(clock);
        var current = new RefreshToken { ExpiresAt = now.AddDays(1) };

        // Act
        service.Rotate(current, "hash-of-replacement");

        // Assert
        current.RevokedAt.Should().Be(now);
        current.ReplacedByToken.Should().Be("hash-of-replacement");
    }

    [Fact]
    public void Rotate_WhenCalled_ReturnsReplacementInSameFamilyForSameUser()
    {
        // Arrange
        var now = new DateTime(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc);
        var familyId = Guid.NewGuid();
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(now);
        var service = new RefreshTokenRotationService(clock);
        var current = new RefreshToken
        {
            UserId = 42,
            FamilyId = familyId,
            ExpiresAt = now.AddDays(1)
        };

        // Act
        var replacement = service.Rotate(current, "hash-of-replacement");

        // Assert
        replacement.Token.Should().Be("hash-of-replacement");
        replacement.UserId.Should().Be(42);
        replacement.FamilyId.Should().Be(familyId);
        replacement.RevokedAt.Should().BeNull();
        replacement.ReplacedByToken.Should().BeNull();
    }

    [Fact]
    public void Rotate_WhenCalled_SetsReplacementExpiryToSevenDaysFromNow()
    {
        // Arrange
        var now = new DateTime(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc);
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(now);
        var service = new RefreshTokenRotationService(clock);
        var current = new RefreshToken { ExpiresAt = now.AddDays(1) };

        // Act
        var replacement = service.Rotate(current, "hash-of-replacement");

        // Assert
        replacement.ExpiresAt.Should().Be(now.AddDays(7));
    }
}
